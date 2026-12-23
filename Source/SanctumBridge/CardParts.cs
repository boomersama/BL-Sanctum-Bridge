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

		private const string Field = "field.";
		private const string Custom = "custom.";
		private const int MaxItems = 200;

		private readonly Dictionary<string, JsonNode> parts = new Dictionary<string, JsonNode>();
		private readonly List<string> order = new List<string>();
		private readonly Dictionary<string, string> titles = new Dictionary<string, string>();
		/// <summary>What a text of the card may point at.</summary>
		private readonly HashSet<string> fields = new HashSet<string>();

		/// <summary>The portrait as a PNG, or null.</summary>
		public byte[] Picture { get; set; }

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

		public bool HasCustom(string key) => parts.ContainsKey(Custom + key);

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
					["extensions"] = new JsonObject { ["sanctum"] = new JsonObject { ["version"] = 1 } }
				}
			};
			foreach (string part in order)
				Write(card, part, parts[part]);
			return card;
		}

		/// <summary>
		/// A hash of every part: what was sent, to tell later what was edited in Sanctum. After
		/// updates a mark is a few of them, the newest first (see <see cref="Newer"/>).
		/// </summary>
		public Dictionary<string, string> Marks() => order.ToDictionary(part => part, part => Mark(parts[part]));

		/// <summary>What an update did with a card.</summary>
		public class Changes
		{
			public bool Any;
			public readonly Dictionary<string, string> Marks = new Dictionary<string, string>();
			/// <summary>Parts the game had news for, but which were edited in Sanctum.</summary>
			public readonly List<string> Kept = new List<string>();
		}

		/// <summary>
		/// Brings a card up to date. A part that was edited in Sanctum since it was last sent stays
		/// as it is, and so does one that was deleted there.
		/// </summary>
		public Changes Update(JsonObject card, IReadOnlyDictionary<string, string> before)
		{
			Changes changes = new Changes();
			foreach (string part in order.Concat(before.Keys).Distinct().Where(p => p != PicturePart).ToList())
			{
				JsonNode value = this[part];
				JsonNode now = Read(card, part);
				string news = Mark(value), current = Mark(now);
				bool sent = before.TryGetValue(part, out string was);
				bool untouched = sent ? WasSent(was, current) : IsEmpty(now);
				if (sent && !untouched && IsEmpty(now) && value == null)
				{
					// Deleted in Sanctum, and the game has nothing for it right now. Remember that.
					changes.Marks[part] = was;
				}
				else if (untouched || current == news)
				{
					if (current != news)
					{
						Write(card, part, value);
						changes.Any = true;
					}
					if (value != null)
						changes.Marks[part] = Newer(news, was);
				}
				else
				{
					if (sent)
						changes.Marks[part] = was;
					if (value != null && !IsNewest(was, news))
						changes.Kept.Add(part);
				}
			}
			return changes;
		}

		private static JsonNode Read(JsonObject card, string part)
		{
			JsonObject data = card["data"] as JsonObject;
			if (!part.StartsWith(Field) && !part.StartsWith(Custom))
				return data?[part];
			JsonObject sanctum = (data?["extensions"] as JsonObject)?["sanctum"] as JsonObject;
			if (part.StartsWith(Field))
				return (sanctum?["fields"] as JsonObject)?[part.Substring(Field.Length)];
			JsonObject field = CustomField(sanctum?["custom_fields"] as JsonArray, part.Substring(Custom.Length));
			return field == null ? null
				: new JsonObject { ["type"] = field["type"]?.DeepClone(), ["value"] = field["value"]?.DeepClone() };
		}

		/// <summary>Writes one part. Without a value, a field is emptied and a custom field taken out.</summary>
		private void Write(JsonObject card, string part, JsonNode value)
		{
			JsonObject data = Inner(card, "data");
			if (!part.StartsWith(Field) && !part.StartsWith(Custom))
			{
				data[part] = value?.DeepClone() ?? "";
				return;
			}
			JsonObject sanctum = Inner(Inner(data, "extensions"), "sanctum");
			if (part.StartsWith(Field))
			{
				Inner(sanctum, "fields")[part.Substring(Field.Length)] = value?.DeepClone() ?? "";
				return;
			}
			string key = part.Substring(Custom.Length);
			if (!(sanctum["custom_fields"] is JsonArray list))
				sanctum["custom_fields"] = list = new JsonArray();
			JsonObject field = CustomField(list, key);
			if (value == null)
			{
				list.Remove(field);
				return;
			}
			if (field == null)
				list.Add(field = new JsonObject { ["title"] = titles[key], ["key"] = key });
			// Its title and place in the list are the reader's to change.
			field["type"] = value["type"].DeepClone();
			field["value"] = value["value"].DeepClone();
		}

		private static JsonObject Inner(JsonObject outer, string name)
		{
			if (!(outer[name] is JsonObject inner))
				outer[name] = inner = new JsonObject();
			return inner;
		}

		private static JsonObject CustomField(JsonArray list, string key) =>
			list?.OfType<JsonObject>().FirstOrDefault(f => TextOf(f["key"]) == key);

		public static string TextOf(JsonNode node) =>
			node is JsonValue value && value.TryGetValue(out string text) ? text : null;

		private static bool IsEmpty(JsonNode value) => value switch
		{
			null => true,
			JsonArray list => list.Count == 0,
			JsonObject entries => entries.All(e => TextOf(e.Value) == ""),
			_ => TextOf(value) == ""
		};

		// ---------- marks ----------

		private const int Remembered = 4;

		/// <summary>
		/// Puts a new mark before the older ones. Those tell old news from edits: saving a card in
		/// Sanctum that was already open there before an update brings the old values back, and the
		/// next update may still replace them.
		/// </summary>
		public static string Newer(string mark, string older) => older == null ? mark
			: string.Join(' ', older.Split(' ').Where(m => m != mark).Prepend(mark).Take(Remembered));

		public static bool WasSent(string marks, string mark) => marks != null && marks.Split(' ').Contains(mark);

		public static bool IsNewest(string marks, string mark) => marks != null && marks.Split(' ')[0] == mark;

		/// <summary>The same for the same value, however it is written down.</summary>
		private static string Mark(JsonNode value)
		{
			StringBuilder text = new StringBuilder();
			if (value != null)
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
