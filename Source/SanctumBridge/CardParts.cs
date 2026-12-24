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
	/// A Sanctum card taken apart: "name", "description", "field.age", "custom.shooting_skill"
	/// and so on. That way an update can change it part by part, and leave alone what was edited
	/// in Sanctum. Everything that goes in is made safe here. Knows nothing of the game.
	/// </summary>
	internal class CardParts
	{
		/// <summary>The portrait counts as a part too, but it isn't in the card's data.</summary>
		public const string PicturePart = "picture";

		/// <summary>Where a card has the number of its last update: data.extensions.sanctum_bridge.</summary>
		private const string Extension = "sanctum_bridge", Revision = "revision";

		private const string Field = "field.";
		private const string Custom = "custom.";
		/// <summary>Fields that version 0.2 sent. An update takes them off the card.</summary>
		private const string Retired = Custom + "stats_";
		private const int MaxItems = 200;
		private static readonly Regex FirstNumber = new Regex("[0-9]+", RegexOptions.CultureInvariant);

		private readonly Dictionary<string, JsonNode> parts = new Dictionary<string, JsonNode>();
		private readonly List<string> order = new List<string>();
		private readonly Dictionary<string, string> titles = new Dictionary<string, string>();
		/// <summary>What a text of the card may point at.</summary>
		private readonly HashSet<string> fields = new HashSet<string>();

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
			if (part.StartsWith(Field))
				fields.Add(part.Substring(Field.Length));
			else if (part.StartsWith(Custom))
				fields.Add(part.Substring(Custom.Length));
		}

		/// <summary>The name or the nickname.</summary>
		public void AddLabel(string part, string value) => Add(part, CardText.Label(value));

		/// <summary>One of the card's texts. Add it after the fields it points at.</summary>
		public void AddText(string part, string value) => Add(part, CardText.WithMacros(value, fields));

		public void AddTags(params string[] tags) => Add("tags", ListOf(tags, CardText.Label));

		/// <summary>One of Sanctum's own fields. False when there is nothing to add.</summary>
		public bool AddField(string key, string value) => AddIfAny(Field + key, CardText.Plain(value));

		public bool AddField(string key, IEnumerable<string> values) =>
			AddIfAny(Field + key, ListOf(values, CardText.Plain));

		public void AddPronouns(string subjective, string objective, string possessive) =>
			Add(Field + "pronouns", new JsonObject
			{
				["subjective"] = CardText.Label(subjective),
				["objective"] = CardText.Label(objective),
				["possessive"] = CardText.Label(possessive)
			});

		public bool AddCustom(string key, string title, string value) =>
			AddCustom(key, title, "string", CardText.Plain(value));

		public bool AddCustom(string key, string title, IEnumerable<string> values) =>
			AddCustom(key, title, "array", ListOf(values, CardText.Plain));

		public bool AddCustom(string key, string title, double value) =>
			AddCustom(key, title, "float", double.IsFinite(value) ? JsonValue.Create(value) : null);

		public bool AddCustom(string key, string title, bool value) =>
			AddCustom(key, title, "boolean", JsonValue.Create(value));

		/// <summary>
		/// Names with values. Sanctum prints these as JSON, where a brace with a backslash would
		/// show the backslash, so braces go.
		/// </summary>
		public bool AddCustom(string key, string title, IEnumerable<KeyValuePair<string, string>> values)
		{
			JsonObject safe = new JsonObject();
			foreach (KeyValuePair<string, string> entry in values)
			{
				string name = CardText.Label(entry.Key);
				string value = CardText.NoBraces(entry.Value);
				if (name.Length > 0 && name != "__proto__" && value.Length > 0 && safe.Count < MaxItems)
					safe.TryAdd(name, JsonValue.Create(value));
			}
			return AddCustom(key, title, "object", safe);
		}

		private bool AddCustom(string key, string title, string type, JsonNode value)
		{
			if (IsEmpty(value))
				return false;
			title = CardText.Label(title);
			titles[key] = title.Length > 0 ? title : key;
			return AddIfAny(Custom + key, new JsonObject { ["type"] = type, ["value"] = value });
		}

		private bool AddIfAny(string part, JsonNode value)
		{
			Add(part, value);
			return !IsEmpty(value);
		}

		private static JsonArray ListOf(IEnumerable<string> values, Func<string, string> safe)
		{
			JsonArray list = new JsonArray();
			foreach (string value in values.Select(safe).Where(v => v.Length > 0).Distinct().Take(MaxItems))
				list.Add(JsonValue.Create(value));
			return list;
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
		public Changes Update(JsonObject card, CardHistory history)
		{
			Changes changes = new Changes();
			JsonObject extensions = Inner(Inner(card, "data"), "extensions");
			int revision = CardHistory.RevisionOf((extensions[Extension] as JsonObject)?[Revision], history.Revision)
				?? history.Revision;
			Dictionary<string, string> marks = new Dictionary<string, string>();
			bool minor = Minor || SaysMinor(card, history, revision);
			List<string> removed = minor ? RemoveAdultsOnly(card) : new List<string>();
			changes.Any = removed.Count > 0;
			foreach (string part in order.Union(history.Parts))
			{
				if (minor && part.StartsWith(Custom + AdultsOnly))
				{
					// What was deleted by hand before stays deleted later on, too.
					marks[part] = removed.Contains(part) ? CardHistory.Nothing : history.At(part, revision);
					continue;
				}
				JsonNode value = this[part];
				string news = Mark(value), now = Mark(Read(card, part)), sent = history.At(part, revision);
				bool edited = now != sent;
				marks[part] = edited || !CanTell(part) ? sent : news;
				if (edited && value != null && news != now && news != sent)
					changes.Kept.Add(part);
				if (value == null && !edited && part.StartsWith(Retired) && RemoveUnused(card, part))
				{
					changes.Any = true;
					continue;
				}
				if (marks[part] == now || edited)
					continue;
				Write(card, part, value);
				changes.Any = true;
			}
			if (changes.Any)
			{
				history.Add(marks);
				extensions[Extension] = new JsonObject { [Revision] = history.Revision };
			}
			return changes;
		}

		/// <summary>
		/// False for what may be missing or wrong only because something couldn't be read. The
		/// description would lack lines then.
		/// </summary>
		private bool CanTell(string part) => part == "name" ? !StandInName
			: !Incomplete || (this[part] != null && part != "description") || part.StartsWith(Retired);

		private static JsonNode Read(JsonObject card, string part)
		{
			JsonObject data = card["data"] as JsonObject;
			if (!part.StartsWith(Field) && !part.StartsWith(Custom))
				return data?[part];
			JsonObject sanctum = (data?["extensions"] as JsonObject)?["sanctum"] as JsonObject;
			if (part.StartsWith(Field))
				return (sanctum?["fields"] as JsonObject)?[part.Substring(Field.Length)];
			JsonObject field = CustomField(CustomFields(card), part.Substring(Custom.Length));
			return field == null || IsEmpty(field["value"]) ? null
				: new JsonObject { ["type"] = field["type"]?.DeepClone(), ["value"] = field["value"]?.DeepClone() };
		}

		/// <summary>
		/// Writes one part, or empties it. A custom field stays then, with its title and its place
		/// in the list. Macros that point at it would show up as they are written without it.
		/// </summary>
		private void Write(JsonObject card, string part, JsonNode value)
		{
			JsonObject data = Inner(card, "data");
			if (!part.StartsWith(Field) && !part.StartsWith(Custom))
			{
				data[part] = value?.DeepClone() ?? Emptied(data[part]);
				return;
			}
			JsonObject sanctum = Inner(Inner(data, "extensions"), "sanctum");
			if (part.StartsWith(Field))
			{
				JsonObject own = Inner(sanctum, "fields");
				string name = part.Substring(Field.Length);
				own[name] = value?.DeepClone() ?? Emptied(own[name]);
				return;
			}
			string key = part.Substring(Custom.Length);
			if (!(sanctum["custom_fields"] is JsonArray list))
				sanctum["custom_fields"] = list = new JsonArray();
			JsonObject field = CustomField(list, key);
			if (value == null)
			{
				if (field != null)
					field["value"] = TextOf(field["type"]) == "boolean" ? JsonValue.Create(false) : Emptied(field["value"]);
				return;
			}
			if (field == null)
				list.Add(field = new JsonObject { ["title"] = titles[key], ["key"] = key });
			// Its title and place in the list are the reader's to change.
			field["type"] = value["type"].DeepClone();
			field["value"] = value["value"].DeepClone();
		}

		/// <summary>
		/// Takes a custom field off the card. False when it isn't there, or when the rest of the card
		/// has its key in it, as a macro would.
		/// </summary>
		private static bool RemoveUnused(JsonObject card, string part)
		{
			JsonArray list = CustomFields(card);
			string key = part.Substring(Custom.Length);
			JsonObject field = CustomField(list, key);
			if (field == null)
				return false;
			int at = list.IndexOf(field);
			list.RemoveAt(at);
			if (!card.ToJsonString().Contains(key, StringComparison.OrdinalIgnoreCase))
				return true;
			list.Insert(at, field);
			return false;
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
		private bool SaysMinor(JsonObject card, CardHistory history, int revision) =>
			new[] { Field + "age", Custom + "chronological_age" }.Any(part =>
			{
				JsonNode now = Read(card, part);
				bool stays = Mark(now) != history.At(part, revision) || !CanTell(part);
				JsonNode age = stays ? now : this[part];
				Match number = FirstNumber.Match(((age as JsonObject)?["value"] ?? age)?.ToString().Replace(",", "") ?? "");
				return number.Success && double.Parse(number.Value, CultureInfo.InvariantCulture) < 18;
			});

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
		private static string Mark(JsonNode value)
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
