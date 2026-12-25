using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SanctumBridge
{
	/// <summary>
	/// A pawn's log as a lorebook in Sanctum, an entry for each event. The order of an entry is the
	/// tick it happened on, and Sanctum sorts the entries of all books in a chat together. So when
	/// two pawns talk, what happened to either is told as one story. The book is in Sanctum's
	/// library, and a pawn's card and personas link to it. Knows nothing of the game.
	///
	/// - The last few events are always in the chat. The others come up when the chat has the name
	///   of someone who was part of them, the newest first, for as long as the book has room.
	/// - An event that is in the books of both pawns goes in once: they share an inclusion group.
	/// - What was edited or deleted in Sanctum stays that way.
	/// </summary>
	internal static class LogBook
	{
		/// <summary>Where the book and its entries have what the bridge needs to know about them.</summary>
		private const string Extension = "sanctum_bridge";

		/// <summary>The entry that says what day it is. It comes before all others, and always fits.</summary>
		private const string Today = "today";

		private const int AlwaysThere = 12, MaxEntries = 1500, Shown = 5, TicksPerDay = 60000;
		/// <summary>The share of the context the book may use, in percent.</summary>
		private const int Budget = 10;
		/// <summary>How many messages are searched for names.</summary>
		private const int Messages = 4;

		public static JsonObject New(LogEvents log) => new JsonObject
		{
			["name"] = CardText.Label(log.Title),
			["description"] = CardText.Plain(log.About),
			["recursive_scanning"] = false,
			["extensions"] = new JsonObject { ["budget_percent"] = Budget },
			["entries"] = new JsonArray()
		};

		/// <summary>What an update did with a book.</summary>
		public struct Changes
		{
			public bool Any;
			public int Added;
		}

		/// <param name="log">Null when there is no news.</param>
		/// <param name="minor">Takes everything for adults out, even what was edited in Sanctum.</param>
		public static Changes Update(JsonObject book, LogEvents log, bool minor)
		{
			Changes changes = new Changes();
			if (!(book["entries"] is JsonArray entries))
				book["entries"] = entries = new JsonArray();
			if (minor)
				foreach (JsonObject entry in entries.OfType<JsonObject>().Where(e => IsSet(About(e), "adults")).ToList())
					changes.Any |= entries.Remove(entry);
			if (log == null)
				return changes;

			JsonObject ours = Inner(Inner(book, "extensions"), Extension);
			HashSet<string> sent = new HashSet<string>((CardParts.TextOf(ours["sent"]) ?? "").Split(' '));
			List<LogEvent> events = log.All.Where(e => !(minor && e.Adults)).ToList();
			HashSet<string> always = events.Where(e => !e.Everyday).TakeLast(AlwaysThere).Select(e => e.Id).ToHashSet();
			Dictionary<string, JsonObject> news = events.ToDictionary(e => e.Id, e => Entry(e, always.Contains(e.Id)));
			if (events.Count > 0)
				news[Today] = TodayEntry(log.Today, log.Now);

			HashSet<string> there = new HashSet<string>();
			foreach (JsonObject entry in entries.OfType<JsonObject>().ToList())
			{
				JsonObject about = About(entry);
				string id = CardParts.TextOf(about?["event"]);
				// Someone's own entry, or their copy of one of these.
				if (id == null || !there.Add(id))
					continue;
				if (CardParts.TextOf(about["mark"]) != Mark(entry))
					continue;
				if (news.TryGetValue(id, out JsonObject now))
					changes.Any |= Renew(entry, now);
				else if (id != Today && log.NeverHappened(Number(about["tick"]), IsSet(about, "everyday")))
					changes.Any |= entries.Remove(entry);
				else if (IsSet(entry, "constant"))
				{
					entry["constant"] = false;
					about["mark"] = Mark(entry);
					changes.Any = true;
				}
			}

			int next = entries.OfType<JsonObject>().Select(e => Number(e["id"])).DefaultIfEmpty(-1).Max() + 1;
			foreach (KeyValuePair<string, JsonObject> entry in news.OrderBy(n => Number(n.Value["insertion_order"])))
			{
				if (there.Contains(entry.Key) || sent.Contains(entry.Key))
					continue;
				entry.Value["id"] = next;
				entry.Value["extensions"]["display_index"] = next++;
				entries.Add(entry.Value);
				changes.Any = true;
				if (entry.Key != Today)
					changes.Added++;
			}
			changes.Any |= MakeRoom(entries);
			// What isn't in the log any more can't come back, so only this has to be remembered.
			string known = string.Join(' ', news.Keys);
			if (known != CardParts.TextOf(ours["sent"]))
			{
				ours["sent"] = known;
				changes.Any = true;
			}
			return changes;
		}

		/// <summary>What the plugin's page shows of a book: how many events it has, and the last few.</summary>
		public static JsonObject Summary(JsonObject book)
		{
			List<JsonObject> events = Events(book["entries"] as JsonArray ?? new JsonArray());
			return new JsonObject
			{
				["count"] = events.Count,
				["latest"] = new JsonArray(events.OrderByDescending(e => Number(About(e)["tick"])).Take(Shown)
					.Select(e => (JsonNode)(CardParts.TextOf(e["comment"]) ?? "")).ToArray())
			};
		}

		/// <summary>The entries that are something that happened.</summary>
		private static List<JsonObject> Events(JsonArray entries) => entries.OfType<JsonObject>()
			.Where(e => CardParts.TextOf(About(e)?["event"]) is string id && id != Today).ToList();

		// ---------- entries ----------

		private static JsonObject Entry(LogEvent happened, bool always)
		{
			JsonObject about = new JsonObject { ["event"] = happened.Id, ["tick"] = happened.Tick };
			if (happened.Everyday)
				about["everyday"] = true;
			if (happened.Adults)
				about["adults"] = true;
			string date = CardText.Label(happened.Date);
			return Entry(about, date + ": " + CardText.Label(happened.Label), date + ": " + CardText.Label(happened.Text),
				happened.Keys, always, happened.Tick);
		}

		/// <summary>
		/// Two pawns have one each, from when they were last sent. The order is the day, which is
		/// always lower than a tick on it: so this comes first, and the newer one counts.
		/// </summary>
		private static JsonObject TodayEntry(string text, int now)
		{
			JsonObject entry = Entry(new JsonObject { ["event"] = Today }, CardText.Label(text), CardText.Label(text),
				Array.Empty<string>(), true, now / TicksPerDay);
			entry["extensions"]["ignore_budget"] = true;
			return entry;
		}

		private static JsonObject Entry(JsonObject about, string title, string text, IEnumerable<string> keys, bool always,
			int order)
		{
			JsonObject entry = new JsonObject
			{
				["keys"] = new JsonArray(keys.Select(CardText.Label).Where(IsKey).Distinct()
					.Select(k => (JsonNode)k).ToArray()),
				["secondary_keys"] = new JsonArray(),
				["comment"] = title,
				["content"] = text,
				["constant"] = always,
				["selective"] = true,
				["insertion_order"] = order,
				["enabled"] = true,
				["position"] = "after_char",
				["use_regex"] = false,
				["extensions"] = new JsonObject
				{
					["position"] = 1,
					["depth"] = 4,
					["role"] = 0,
					["selectiveLogic"] = 0,
					["probability"] = 100,
					["useProbability"] = true,
					["scan_depth"] = Messages,
					["match_whole_words"] = true,
					["group"] = "rimworld " + CardParts.TextOf(about["event"]),
					["group_override"] = true,
					[Extension] = about
				}
			};
			about["mark"] = Mark(entry);
			return entry;
		}

		/// <summary>One letter is in every other sentence, and /this/ is a search pattern in Sanctum.</summary>
		private static bool IsKey(string key) => key.Length > 1 && key[0] != '/';

		/// <summary>Brings an entry up to date. False when nothing changed.</summary>
		private static bool Renew(JsonObject entry, JsonObject now)
		{
			JsonObject about = About(entry), news = About(now);
			if (CardParts.TextOf(about["mark"]) == CardParts.TextOf(news["mark"]))
				return false;
			foreach (string part in Marked)
				entry[part] = now[part]?.DeepClone();
			entry["extensions"][Extension] = news.DeepClone();
			return true;
		}

		/// <summary>Takes out the oldest when there are too many, small talk first. What was edited stays.</summary>
		private static bool MakeRoom(JsonArray entries)
		{
			List<JsonObject> ours = Events(entries);
			List<JsonObject> out_ = ours.Where(e => CardParts.TextOf(About(e)["mark"]) == Mark(e))
				.OrderBy(e => !IsSet(About(e), "everyday")).ThenBy(e => Number(About(e)["tick"]))
				.Take(Math.Max(0, ours.Count - MaxEntries)).ToList();
			foreach (JsonObject entry in out_)
				entries.Remove(entry);
			return out_.Count > 0;
		}

		private static readonly string[] Marked =
			{ "keys", "secondary_keys", "comment", "content", "constant", "insertion_order", "enabled" };

		/// <summary>The same for as long as nobody edits the entry. Sanctum adds settings of its own, which don't count.</summary>
		private static string Mark(JsonObject entry)
		{
			JsonObject marked = new JsonObject { ["position"] = (entry["extensions"] as JsonObject)?["position"]?.DeepClone() };
			foreach (string part in Marked)
				marked[part] = entry[part]?.DeepClone();
			return CardParts.Mark(marked).Substring(0, 12);
		}

		// ---------- reading ----------

		private static JsonObject About(JsonObject entry) =>
			(entry["extensions"] as JsonObject)?[Extension] as JsonObject;

		private static bool IsSet(JsonObject of, string name) =>
			of?[name] is JsonValue value && value.TryGetValue(out bool set) && set;

		private static int Number(JsonNode node) => !(node is JsonValue value) ? 0 : value.TryGetValue(out int whole) ? whole
			: value.TryGetValue(out double number) && Math.Abs(number) < int.MaxValue ? (int)number : 0;

		private static JsonObject Inner(JsonObject outer, string name)
		{
			if (!(outer[name] is JsonObject inner))
				outer[name] = inner = new JsonObject();
			return inner;
		}
	}
}
