using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SanctumBridge
{
	/// <summary>
	/// A Sanctum card taken apart: "name", "creator_notes", "field.age", "custom.shooting_skill"
	/// and so on. That way an update can change it part by part, and leave alone what was edited
	/// in Sanctum. Everything that goes in is made safe here. Knows nothing of the game.
	/// </summary>
	internal class CardParts
	{
		/// <summary>The portrait counts as a part too, but it isn't in the card's data.</summary>
		public const string PicturePart = "picture";

		/// <summary>The card's own context template, which Sanctum keeps next to its fields.</summary>
		private const string StoryPart = "story_template";

		/// <summary>
		/// Where a card has the number of its last update: data.extensions.sanctum_bridge. It also
		/// has the id that the card shares with its copies, the kind of card it was then, the lorebook
		/// it was given, and whether it was given the image.
		/// </summary>
		private const string Extension = "sanctum_bridge", Revision = "revision", Family = "id", Kind = "kind",
			Book = "book", Image = "image";

		/// <summary>The set of images a portrait goes in when the card has a picture chosen in Sanctum.</summary>
		private const string ImageSet = "RimWorld", ImageType = "x_alt", Embedded = "embeded://";

		/// <summary>The file of that image, among the card's assets.</summary>
		public const string ImagePath = "assets/x_alt/images/sanctum-bridge.png";

		private const string Field = "field.";
		private const string Custom = "custom.";

		/// <summary>Each tag from the game is a part of its own, so the reader's tags stay beside them.</summary>
		private const string Tag = "tag.", Tags = "tags";
		private const string Born = Custom + "born";
		private static readonly Regex WholeNumber = new Regex(@"^(?<years>\d+|\d{1,3}(,\d{3})+)(\.\d+)?$",
			RegexOptions.CultureInvariant);
		private static readonly Regex NotInKeys = new Regex("[^a-z0-9]+", RegexOptions.CultureInvariant);

		/// <summary>What versions before 0.4 put on a card and this one doesn't, as other fields say the same.</summary>
		private static readonly Regex Retired = new Regex(
			"^(description|personality|field\\.(temperament|likes)|custom\\.(lovin_romantic_traits|stats_.*))$",
			RegexOptions.CultureInvariant);

		/// <summary>Custom fields that had another key or title before 0.4.</summary>
		private static readonly (string Key, string OldKey, string OldTitle)[] Renamed =
		{
			("colony_title", "colony_title", "Title"),
			("lovin_penis", "lovin_penis_length", "Penis length"),
			("lovin_vagina", "lovin_vaginal_depth", "Comfortable vaginal depth"),
			("lovin_lovers", "lovin_lovers", "Different lovers"),
			("lovin_times", "lovin_times", "Times had lovin'")
		};

		private readonly Dictionary<string, JsonNode> parts = new Dictionary<string, JsonNode>();
		private readonly List<string> order = new List<string>();
		private readonly Dictionary<string, string> titles = new Dictionary<string, string>();

		/// <summary>The portrait as a PNG, or null.</summary>
		public byte[] Picture { get; set; }

		/// <summary>Some of it couldn't be read, so what is missing here may still be there in the game.</summary>
		public bool Incomplete { get; set; }

		/// <summary>The name is only there because Sanctum wants one. It never replaces another.</summary>
		public bool StandInName { get; set; }

		/// <summary>How the keys of fields start that only the card of an adult may have.</summary>
		public const string AdultsOnly = "lovin_";

		/// <summary>
		/// Under 18. An update takes the fields for adults off, even when they were edited in Sanctum.
		/// </summary>
		public bool Minor { get; set; }

		/// <summary>
		/// Everyone in the game who is under 18, by <see cref="PawnCard.Source"/>. What the log has for
		/// adults isn't sent when one of them was part of it, however old they were at the time.
		/// </summary>
		public ISet<string> Minors { get; set; } = new HashSet<string>();

		public string Name => TextOf(this["name"]) ?? "";

		public JsonNode this[string part] => parts.TryGetValue(part, out JsonNode value) ? value : null;

		// ---------- putting it together ----------

		private void Add(string part, JsonNode value)
		{
			if (IsEmpty(value))
				return;
			if (!parts.ContainsKey(part))
				order.Add(part);
			parts[part] = value;
		}

		/// <summary>The name or the nickname.</summary>
		public void AddLabel(string part, string value) => Add(part, CardText.Label(value));

		/// <summary>One of the card's texts.</summary>
		public void AddText(string part, string value) => Add(part, CardText.Plain(value));

		/// <summary>The only thing here that runs in Sanctum, so nothing from the game goes in it.</summary>
		public void AddStory(string template) => Add(StoryPart, CardText.Tidy(template));

		/// <param name="about">What the tag is about, such as "gender". There is one tag for each.</param>
		public void AddTag(string about, string tag)
		{
			tag = CardText.Label(tag);
			if (tag.Length > 0 && !order.Any(part => part.StartsWith(Tag) && IsTag(parts[part][0], tag)))
				Add(Tag + about, new JsonArray(tag));
		}

		/// <summary>One of Sanctum's own fields.</summary>
		public void AddField(string key, string value) => Add(Field + key, CardText.Plain(value));

		public void AddPronouns(string subjective, string objective, string possessive) =>
			Add(Field + "pronouns", new JsonObject
			{
				["subjective"] = CardText.Label(subjective),
				["objective"] = CardText.Label(objective),
				["possessive"] = CardText.Label(possessive)
			});

		public void AddCustom(string key, string title, string value) =>
			AddCustom(key, title, "string", CardText.Plain(value));

		public void AddCustom(string key, string title, double value) =>
			AddCustom(key, title, "float", double.IsFinite(value) ? JsonValue.Create(value) : null);

		private void AddCustom(string key, string title, string type, JsonNode value)
		{
			if (IsEmpty(value))
				return;
			title = CardText.Label(title);
			titles[key] = title.Length > 0 ? title : key;
			Add(Custom + key, new JsonObject { ["type"] = type, ["value"] = value });
		}

		// ---------- to and from a card ----------

		/// <summary>The whole card, as Sanctum (and any app that reads Character Card V3) takes it.</summary>
		public JsonObject ToCard()
		{
			JsonObject card = new JsonObject
			{
				["spec"] = "chara_card_v3",
				["spec_version"] = "3.0",
				["data"] = new JsonObject
				{
					["group_only_greetings"] = new JsonArray(),
					["extensions"] = new JsonObject
					{
						["sanctum"] = new JsonObject { ["version"] = 1 },
						[Extension] = new JsonObject { [Revision] = 1 }
					}
				}
			};
			foreach (string part in order)
				Write(card, part, parts[part]);
			return card;
		}

		/// <summary>What was sent with a new card.</summary>
		public CardHistory History()
		{
			CardHistory history = new CardHistory();
			history.Add(order.Select(part => KeyValuePair.Create(part, Mark(parts[part]))));
			return history;
		}

		/// <summary>What an update did with a card.</summary>
		public class Changes
		{
			public bool Any;
			/// <summary>Parts the game had news for, but which were edited in Sanctum.</summary>
			public readonly List<string> Kept = new List<string>();
		}

		/// <summary>
		/// Brings a card up to date, and the history with it. A part that was edited or deleted in
		/// Sanctum stays as it is, even while the game happens to say the same. Writing back what
		/// was last sent makes it the game's again.
		/// </summary>
		/// <param name="kind">Whether it is a character or a persona.</param>
		/// <param name="family">The id that the card shares with its copies.</param>
		/// <param name="book">The lorebook with the pawn's log, or null.</param>
		public Changes Update(JsonObject card, CardHistory history, string kind = null, string family = null,
			string book = null)
		{
			int revision = RevisionOf(card, history);
			bool minor = SaysMinor(card, history);
			Changes changes = new Changes { Any = Rename(card, history, revision) };
			Dictionary<string, string> marks = new Dictionary<string, string>();
			List<string> removed = minor ? RemoveAdultsOnly(card) : new List<string>();
			changes.Any |= removed.Count > 0;
			// Old texts go before the fields that they use.
			foreach (string part in order.Union(history.Parts).OrderBy(p => p.StartsWith(Field) || p.StartsWith(Custom)))
			{
				if (minor && part.StartsWith(Custom + AdultsOnly))
				{
					// What was deleted by hand before stays deleted later on, too.
					marks[part] = removed.Contains(part) ? CardHistory.Nothing : history.At(part, revision);
					continue;
				}
				JsonNode value = this[part];
				string sent = history.At(part, revision), news = Mark(value);
				string now = Mark(part.StartsWith(Tag) ? TagOf(card, sent) : Read(card, part));
				bool edited = now != sent, stays = edited || !CanWrite(card, part);
				marks[part] = stays ? sent : news;
				if (edited && value != null && news != now && news != sent)
					changes.Kept.Add(part);
				if (stays || news == now)
					continue;
				Write(card, part, value, sent);
				changes.Any = true;
			}
			changes.Any |= Connect(card, kind, family, book);
			if (changes.Any)
			{
				history.Add(marks);
				Inner(Inner(Inner(card, "data"), "extensions"), Extension)[Revision] = history.Revision;
			}
			return changes;
		}

		/// <summary>The number of the update that a card has.</summary>
		private static int RevisionOf(JsonObject card, CardHistory history) =>
			CardHistory.RevisionOf(Ours(card)?[Revision], history.Revision) ?? history.Revision;

		private static JsonObject Ours(JsonObject card) =>
			((card["data"] as JsonObject)?["extensions"] as JsonObject)?[Extension] as JsonObject;

		// ---------- copies, the lorebook and the image ----------

		/// <summary>
		/// Gives the card its id and its lorebook. A book that was taken off the card in Sanctum
		/// doesn't come back.
		/// </summary>
		private static bool Connect(JsonObject card, string kind, string family, string book)
		{
			JsonObject extensions = Inner(Inner(card, "data"), "extensions"), ours = Inner(extensions, Extension);
			bool any = false;
			foreach ((string name, string value) in new[] { (Family, family), (Kind, kind) })
				if (value != null && TextOf(ours[name]) != value)
				{
					ours[name] = value;
					any = true;
				}
			if (book != null && TextOf(ours[Book]) != book)
			{
				ours[Book] = book;
				AddBook(card, book);
				any = true;
			}
			return any;
		}

		/// <summary>Whether a card was made from another in Sanctum, in any way.</summary>
		public static bool IsCopy(JsonObject card, string family) =>
			family != null && TextOf(Ours(card)?[Family]) == family;

		/// <summary>
		/// Whether that was a character made into a persona, or the other way around. "Duplicate"
		/// makes the same kind of card, for the player to do something else with.
		/// </summary>
		public static bool IsOtherKind(JsonObject card, string kind) =>
			TextOf(Ours(card)?[Kind]) is string was && was != kind;

		/// <summary>What Sanctum calls a duplicate, until the player does. The game's names have no brackets.</summary>
		public static bool IsDuplicate(JsonObject card) => NameOf(card).EndsWith(" (copy)");

		public static string NameOf(JsonObject card) => TextOf(Read(card, "name")) ?? "";

		/// <summary>
		/// The same for cards from before 0.5, which have no id: the name and the birthday have to do.
		/// </summary>
		/// <param name="names">What the pawn is called, and was called when it was last sent.</param>
		public bool IsOldCopy(JsonObject card, IEnumerable<string> names) => Ours(card) is { } ours
			&& ours[Family] == null && this[Born] != null && Mark(Read(card, Born)) == Mark(this[Born])
			&& names.Contains(NameOf(card));

		/// <summary>The lorebook in the card itself, or null.</summary>
		public static JsonObject BookIn(JsonObject card) => (card["data"] as JsonObject)?["character_book"] as JsonObject;

		/// <summary>
		/// Sanctum puts the lorebooks of a card in the card itself when it is exported, and takes the
		/// links off. When that card is back, it has the log as it was then. This gives it the log in
		/// the library again. False when it isn't such a card.
		/// </summary>
		/// <param name="changed">Whether the library's book has to be saved.</param>
		public static bool TakeBack(JsonObject card, string book, JsonObject library, out bool changed)
		{
			changed = false;
			if (!(BookIn(card) is { } own) || !LogBook.TakeOut(own, library, out changed))
				return false;
			if ((own["entries"] as JsonArray).Count == 0)
				(card["data"] as JsonObject).Remove("character_book");
			AddBook(card, book);
			return true;
		}

		/// <summary>Whether that is a card that is back, with something from the pawn's log in it.</summary>
		public static bool IsBack(JsonObject card, JsonObject library) =>
			BookIn(card) is { } own && LogBook.HasCopy(own, library);

		private static void AddBook(JsonObject card, string book)
		{
			JsonObject sanctum = Inner(Inner(Inner(card, "data"), "extensions"), "sanctum");
			if (!(sanctum["lorebooks"] is JsonArray books))
				sanctum["lorebooks"] = books = new JsonArray();
			if (books.All(b => TextOf(b) != book))
				books.Add(book);
		}

		/// <summary>Whether a card uses a lorebook.</summary>
		public static bool Uses(JsonObject card, string book) =>
			((((card["data"] as JsonObject)?["extensions"] as JsonObject)?["sanctum"] as JsonObject)?["lorebooks"]
				as JsonArray ?? new JsonArray()).Any(b => TextOf(b) == book);

		/// <summary>Whether the card has the portrait in its set of images.</summary>
		public static bool HasImage(JsonObject card) => Images(card).Any(IsOurs);

		/// <summary>The same, also after it was taken off, or the card was exported without it.</summary>
		public static bool HadImage(JsonObject card) => HasImage(card) || Ours(card)?[Image] != null;

		/// <summary>
		/// Puts the portrait in the card's set of images. False when there is another picture in its
		/// place, which stays, and when it was there before and was taken off in Sanctum.
		/// </summary>
		public static bool AddImage(JsonObject card)
		{
			if (HasImage(card))
				return true;
			JsonObject ours = Inner(Inner(Inner(card, "data"), "extensions"), Extension);
			if (ours[Image] != null || Images(card).Any(a => string.Equals(TextOf(a["name"])?.Trim(), ImageSet, StringComparison.OrdinalIgnoreCase)))
				return false;
			JsonObject data = Inner(card, "data");
			if (!(data["assets"] is JsonArray assets))
				data["assets"] = assets = new JsonArray();
			assets.Add(new JsonObject
			{
				["type"] = ImageType,
				["uri"] = Embedded + ImagePath,
				["name"] = ImageSet,
				["ext"] = "png"
			});
			ours[Image] = true;
			return true;
		}

		private static IEnumerable<JsonObject> Images(JsonObject card) =>
			((card["data"] as JsonObject)?["assets"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
				.Where(a => TextOf(a["type"]) == ImageType);

		private static bool IsOurs(JsonObject asset) => TextOf(asset["uri"]) == Embedded + ImagePath;

		/// <summary>
		/// Gives the fields of older cards their new keys and short titles, unless the title was
		/// changed in Sanctum. True when the card had any. Those cards never got a template.
		/// </summary>
		private bool Rename(JsonObject card, CardHistory history, int revision)
		{
			bool any = false, old = history.At(StoryPart, revision) == CardHistory.Nothing;
			// Before 0.6, the only tag was "RimWorld".
			history.Rename(Tags, Tag + "game");
			foreach ((string key, string oldKey, string oldTitle) in Renamed)
			{
				if (oldKey != key)
				{
					history.Rename(Custom + oldKey, Custom + key);
					if (CustomField(CustomFields(card), oldKey) is { } custom && CustomField(CustomFields(card), key) == null)
					{
						custom["key"] = key;
						card["data"] = JsonNode.Parse(MacrosWith(oldKey).Replace(card["data"].ToJsonString(), "$1" + key),
							null, new JsonDocumentOptions { MaxDepth = 256 });
						any = true;
					}
				}
				if (old && titles.TryGetValue(key, out string title) && CustomField(CustomFields(card), key) is { } field
					&& TextOf(field["title"]) == oldTitle)
				{
					field["title"] = title;
					any = true;
				}
			}
			return any;
		}

		/// <summary>
		/// False for what has to stay on the card as it is: what may be missing or wrong only because
		/// something couldn't be read, and what the reader's own texts or template still need.
		/// </summary>
		private bool CanWrite(JsonObject card, string part)
		{
			if (part == "name")
				return !StandInName;
			if (this[part] != null)
				return true;
			if (!Retired.IsMatch(part))
				return !Incomplete;
			// With another template, only the old texts tell the model about the pawn.
			return !IsUsed(card, part) && (part.Contains('.') || Mark(Read(card, StoryPart)) == Mark(this[StoryPart]));
		}

		/// <summary>
		/// Whether a macro anywhere on the card points at a part. Outside of its data, a card has old
		/// copies of its texts.
		/// </summary>
		private static bool IsUsed(JsonObject card, string part) =>
			MacrosWith(part.Substring(part.IndexOf('.') + 1)).IsMatch(card["data"].ToJsonString());

		/// <summary>Finds {{char::key}} and {{key}}, up to the end of the key.</summary>
		private static Regex MacrosWith(string key) => new Regex(@"((?:::|\{\{)\s*)" + Regex.Escape(key) + @"(?=\s*[}|])",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		private static JsonNode Read(JsonObject card, string part)
		{
			JsonObject data = card["data"] as JsonObject;
			JsonObject sanctum = (data?["extensions"] as JsonObject)?["sanctum"] as JsonObject;
			if (part == StoryPart)
				return sanctum?[part];
			if (!part.StartsWith(Field) && !part.StartsWith(Custom))
				return data?[part];
			if (part.StartsWith(Field))
				return (sanctum?["fields"] as JsonObject)?[part.Substring(Field.Length)];
			JsonObject field = CustomField(CustomFields(card), part.Substring(Custom.Length));
			return field == null || IsEmpty(field["value"]) ? null
				: new JsonObject { ["type"] = field["type"]?.DeepClone(), ["value"] = field["value"]?.DeepClone() };
		}

		/// <summary>
		/// Writes one part, or empties it. A custom field that is empty goes, unless the reader gave
		/// it another title or uses it: without the field, a macro shows up as it is written.
		/// </summary>
		/// <param name="sent">The mark of what is there now, which is how a tag is found.</param>
		private void Write(JsonObject card, string part, JsonNode value, string sent = CardHistory.Nothing)
		{
			JsonObject data = Inner(card, "data");
			if (part.StartsWith(Tag))
			{
				WriteTag(data, TagOf(card, sent), value?[0]);
				return;
			}
			JsonObject sanctum = Inner(Inner(data, "extensions"), "sanctum");
			if (!part.StartsWith(Custom))
			{
				bool field = part.StartsWith(Field);
				JsonObject place = field ? Inner(sanctum, "fields") : part == StoryPart ? sanctum : data;
				string name = field ? part.Substring(Field.Length) : part;
				place[name] = value?.DeepClone() ?? Emptied(place[name]);
				return;
			}
			string key = part.Substring(Custom.Length);
			if (!(sanctum["custom_fields"] is JsonArray list))
				sanctum["custom_fields"] = list = new JsonArray();
			JsonObject custom = CustomField(list, key);
			if (value == null)
			{
				if (custom != null && HasOwnTitle(custom, key) && !IsUsed(card, part))
					list.Remove(custom);
				else if (custom != null && TextOf(custom["type"]) == "float")
					custom["value"] = null;
				else if (custom != null)
					(custom["type"], custom["value"]) = ("string", "");
				return;
			}
			if (custom == null)
				list.Add(custom = new JsonObject { ["title"] = titles[key], ["key"] = key });
			// Its title and place in the list are the reader's to change.
			custom["type"] = value["type"].DeepClone();
			custom["value"] = value["value"].DeepClone();
		}

		// ---------- tags ----------

		private static bool IsTag(JsonNode node, string tag) =>
			string.Equals(TextOf(node)?.Trim(), tag, StringComparison.OrdinalIgnoreCase);

		/// <summary>The tag that has this mark, in a list of its own, or null when it isn't on the card.</summary>
		private static JsonNode TagOf(JsonObject card, string mark) =>
			((card["data"] as JsonObject)?[Tags] as JsonArray ?? new JsonArray()).Where(t => TextOf(t) != null)
				.Select(t => new JsonArray(t.DeepClone())).FirstOrDefault(t => Mark(t) == mark);

		/// <summary>Puts one tag in the place of another. The rest of the tags are the reader's.</summary>
		private static void WriteTag(JsonObject data, JsonNode old, JsonNode tag)
		{
			if (!(data[Tags] is JsonArray tags))
				data[Tags] = tags = new JsonArray();
			int at = old == null ? -1 : tags.ToList().FindIndex(t => TextOf(t) == TextOf(old[0]));
			if (at >= 0)
				tags.RemoveAt(at);
			if (tag != null && !tags.Any(t => IsTag(t, TextOf(tag))))
				tags.Insert(at >= 0 ? at : tags.Count, tag.DeepClone());
		}

		/// <summary>The title a field came with is the same words as its key.</summary>
		private static bool HasOwnTitle(JsonObject field, string key)
		{
			string words = NotInKeys.Replace((TextOf(field["title"]) ?? "").ToLowerInvariant(), "_").Trim('_');
			return words == key || AdultsOnly + words == key;
		}

		/// <summary>Takes the fields for adults off the card, and says which there were.</summary>
		private static List<string> RemoveAdultsOnly(JsonObject card)
		{
			JsonArray list = CustomFields(card);
			List<JsonObject> found = (list ?? new JsonArray()).OfType<JsonObject>()
				.Where(f => TextOf(f["key"])?.StartsWith(AdultsOnly) == true).ToList();
			foreach (JsonObject field in found)
				list.Remove(field);
			return found.Select(f => Custom + TextOf(f["key"])).ToList();
		}

		/// <summary>
		/// Whether the card will say someone is under 18. An age that was written in Sanctum stays,
		/// so it can differ from the one in the game.
		/// </summary>
		public bool SaysMinor(JsonObject card, CardHistory history) =>
			Minor || Ages.Any(part =>
			{
				JsonNode now = Read(card, part);
				bool stays = Mark(now) != history.At(part, RevisionOf(card, history)) || !CanWrite(card, part);
				return IsUnder18(stays ? now : this[part]);
			});

		/// <summary>The same for a card that stays as it is.</summary>
		public static bool SaysMinor(JsonObject card) => Ages.Any(part => IsUnder18(Read(card, part)));

		private static readonly string[] Ages = { Field + "age", Custom + "chronological_age" };

		/// <summary>
		/// Anything but a number could be any age ("18 months"), so that counts too. No age at all
		/// doesn't.
		/// </summary>
		private static bool IsUnder18(JsonNode age)
		{
			string text = ((age as JsonObject)?["value"] ?? age)?.ToString().Trim() ?? "";
			// Any digits, in any script.
			string years = string.Concat(WholeNumber.Match(text).Groups["years"].Value.Where(char.IsDigit)
				.Select(d => CharUnicodeInfo.GetDecimalDigitValue(d)));
			return text.Length > 0 && !(double.TryParse(years, NumberStyles.None, CultureInfo.InvariantCulture,
				out double number) && number >= 18);
		}

		private static JsonNode Emptied(JsonNode value) => value switch
		{
			JsonArray _ => new JsonArray(),
			JsonValue text when TextOf(text) != null => "",
			_ => null
		};

		private static JsonObject Inner(JsonObject outer, string name)
		{
			if (!(outer[name] is JsonObject inner))
				outer[name] = inner = new JsonObject();
			return inner;
		}

		private static JsonArray CustomFields(JsonObject card) => (((card["data"] as JsonObject)
			?["extensions"] as JsonObject)?["sanctum"] as JsonObject)?["custom_fields"] as JsonArray;

		private static JsonObject CustomField(JsonArray list, string key) =>
			list?.OfType<JsonObject>().FirstOrDefault(f => TextOf(f["key"]) == key);

		public static string TextOf(JsonNode node) =>
			node is JsonValue value && value.TryGetValue(out string text) ? text : null;

		private static bool IsEmpty(JsonNode value) => value switch
		{
			null => true,
			JsonArray list => list.Count == 0,
			JsonObject entries => entries.All(e => TextOf(e.Value) == ""),
			_ => TextOf(value) == "" || value.GetValueKind() == JsonValueKind.False
		};

		// ---------- marks ----------

		/// <summary>The same for the same value, however it is written down.</summary>
		public static string Mark(JsonNode value)
		{
			if (IsEmpty(value))
				return CardHistory.Nothing;
			StringBuilder text = new StringBuilder();
			using (JsonDocument json = JsonDocument.Parse(value.ToJsonString()))
				Spell(json.RootElement, text);
			return Hash(Encoding.UTF8.GetBytes(text.ToString()));
		}

		private static void Spell(JsonElement value, StringBuilder text)
		{
			switch (value.ValueKind)
			{
				case JsonValueKind.Object:
					text.Append('{');
					foreach (JsonProperty entry in value.EnumerateObject().OrderBy(e => e.Name, StringComparer.Ordinal))
					{
						text.Append(JsonEncodedText.Encode(entry.Name)).Append(':');
						Spell(entry.Value, text);
						text.Append(',');
					}
					text.Append('}');
					break;
				case JsonValueKind.Array:
					text.Append('[');
					foreach (JsonElement item in value.EnumerateArray())
					{
						Spell(item, text);
						text.Append(',');
					}
					text.Append(']');
					break;
				case JsonValueKind.String:
					text.Append('"').Append(JsonEncodedText.Encode(value.GetString())).Append('"');
					break;
				case JsonValueKind.Number:
					text.Append(value.GetDouble().ToString("R", CultureInfo.InvariantCulture));
					break;
				default:
					text.Append(value.ValueKind);
					break;
			}
		}

		/// <summary>
		/// The mark of a PNG's pixels. Sanctum keeps the card in the same file, so what isn't the
		/// picture itself doesn't count.
		/// </summary>
		public static string PictureMark(byte[] png)
		{
			const int start = 8, around = 12;
			if (png.Length < start || BinaryPrimitives.ReadUInt64BigEndian(png) != 0x89504e470d0a1a0a)
				throw new InvalidDataException("Not a PNG");
			using (MemoryStream pixels = new MemoryStream())
			{
				for (int at = start; at + around <= png.Length;)
				{
					uint length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
					if (length > png.Length - at - around)
						throw new InvalidDataException("A PNG that ends too soon");
					string type = Encoding.Latin1.GetString(png, at + 4, 4);
					if (type == "IHDR" || type == "PLTE" || type == "tRNS" || type == "IDAT")
						pixels.Write(png, at + 4, 4 + (int)length);
					at += around + (int)length;
				}
				return Hash(pixels.ToArray());
			}
		}

		private static string Hash(byte[] data) =>
			Convert.ToBase64String(SHA256.HashData(data), 0, 15).Replace('+', '-').Replace('/', '_');
	}
}
