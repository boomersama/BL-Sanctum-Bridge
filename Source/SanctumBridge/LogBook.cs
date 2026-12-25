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
	/// - The last few events are always in the chat. The others come up when the last messages have
	///   the name of someone who was part of them, the newest first, for as long as the book has room.
	/// - An event that is in the books of both pawns goes in once: they share an inclusion group.
	/// - What was edited or deleted in Sanctum stays that way.
	/// - No romance or sex is in the book when someone who was part of it is under 18, and what is
	///   about sex is only told in a chat between two adults.
	/// </summary>
	internal static class LogBook
	{
		/// <summary>Where the book and its entries have what the bridge needs to know about them.</summary>
		private const string Extension = "sanctum_bridge";

		/// <summary>The entry that says what day it is. It comes before all others, and always fits.</summary>
		private const string Today = "today";

		private const int MaxEntries = 1500, MaxDeleted = 1000, Shown = 5, TicksPerDay = 60000;
		/// <summary>
		/// How many of the last events are always in the chat, and how long they may be together. They
		/// don't count for the budget: it would go to newer small talk first.
		/// </summary>
		private const int AlwaysThere = 12, AlwaysLength = 2500;
		/// <summary>
		/// How much small talk can come up. The rest is switched off: there is so much of it that
		/// nothing else would fit.
		/// </summary>
		private const int SmallTalk = 10;
		/// <summary>The share of the context the book may use, in percent.</summary>
		private const int Budget = 10;
		/// <summary>How many messages are searched for names.</summary>
		private const int Messages = 4;

		/// <summary>
		/// Around what is about sex. Sanctum looks at the ages on the cards for every reply. It
		/// stays out of a chat without a persona, and of group chats, also when a member's card is gone.
		/// And it does when one of the two has no age, or one that isn't a number: calc then says
		/// nothing, and that is never 18 or more.
		/// </summary>
		private const string BetweenAdults = "{{if::!{{user}} || {{char2}}"
			+ " || {{participants}}!={{char}}, {{user}} && {{participants}}!={{user}}, {{char}}"
			+ " || !{{calc::min({{char::age}},{{user::age}})}}>=18"
			+ " || {{char::chronological_age}}!= && !{{calc::{{char::chronological_age}}}}>=18"
			+ " || {{user::chronological_age}}!= && !{{calc::{{user::chronological_age}}}}>=18::::", EndOfIt = "}}";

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
		/// <param name="minors">
		/// Everyone under 18, by <see cref="PawnCard.Source"/>. What they have in the book that is for
		/// adults goes, even when it was edited in Sanctum.
		/// </param>
		public static Changes Update(JsonObject book, LogEvents log, ISet<string> minors)
		{
			Changes changes = new Changes();
			if (!(book["entries"] is JsonArray entries))
			{
				if (log == null)
					return changes;
				book["entries"] = entries = new JsonArray();
			}
			List<string> sent = SentOf(book);
			HashSet<string> before = entries.OfType<JsonObject>().Select(EventOf).Where(id => id != null).ToHashSet();
			List<JsonObject> forAdults = entries.OfType<JsonObject>()
				.Where(e => IsSet(About(e), "adults") && People(e).Any(minors.Contains)).ToList();
			if (forAdults.Count > 0)
			{
				foreach (JsonObject entry in forAdults)
				{
					entries.Remove(entry);
					// Nobody deleted it, so it may come back when they are older.
					sent.Remove(EventOf(entry));
				}
				SetSent(book, string.Join(' ', sent));
				changes.Any = true;
			}
			if (log == null)
				return changes;

			JsonObject ours = Inner(Inner(book, "extensions"), Extension);
			List<LogEvent> events = log.All.Where(e => !(e.Adults && e.People.Any(minors.Contains))).ToList();
			HashSet<string> always = Latest(events);
			HashSet<string> off = events.Where(e => e.Everyday).SkipLast(SmallTalk).Select(e => e.Id).ToHashSet();
			Dictionary<string, JsonObject> news = events.ToDictionary(e => e.Id,
				e => Entry(e, always.Contains(e.Id), !off.Contains(e.Id)));
			if (events.Count > 0)
				news[Today] = TodayEntry(log.Today, log.Now);

			// What the player went back in time from. An export can still have it.
			List<string> undone = Ids(ours["undone"]).Where(id => !news.ContainsKey(id)).ToList();
			HashSet<string> there = new HashSet<string>();
			foreach (JsonObject entry in entries.OfType<JsonObject>().ToList())
			{
				JsonObject about = About(entry);
				string id = EventOf(entry);
				// Someone's own entry, or their copy of one of these.
				if (id == null || !there.Add(id))
					continue;
				if (!IsAsSent(entry))
				{
					// Theirs now. In a chat with the other one's book, this is the one that is told. It is
					// only always in the chat for as long as it would have been.
					if (!IsSet(Extensions(entry), "group_override"))
					{
						Extensions(entry)["group_override"] = true;
						changes.Any = true;
					}
					if (IsSet(about, "always") && IsSet(entry, "constant") && id != Today && !always.Contains(id))
					{
						SetAlways(entry, false);
						changes.Any = true;
					}
					continue;
				}
				if (news.TryGetValue(id, out JsonObject now))
					changes.Any |= Renew(entry, now);
				else if (id != Today && log.NeverHappened(Number(about["tick"]), IsSet(about, "everyday")))
				{
					changes.Any |= entries.Remove(entry);
					undone.Add(id);
				}
				else if (IsSet(entry, "constant") || IsSet(about, "everyday") && IsSet(entry, "enabled"))
				{
					SetAlways(entry, false);
					entry["enabled"] = !IsSet(about, "everyday");
					about["mark"] = Mark(entry);
					changes.Any = true;
				}
			}

			HashSet<string> known = sent.ToHashSet();
			int next = entries.OfType<JsonObject>().Select(e => Number(e["id"])).DefaultIfEmpty(-1).Max() + 1;
			List<JsonObject> added = new List<JsonObject>();
			foreach (KeyValuePair<string, JsonObject> entry in news.OrderBy(n => Number(n.Value["insertion_order"])))
			{
				if (there.Contains(entry.Key) || known.Contains(entry.Key))
					continue;
				entry.Value["id"] = next;
				entry.Value["extensions"]["display_index"] = next++;
				entries.Add(entry.Value);
				changes.Any = true;
				if (entry.Key != Today)
					added.Add(entry.Value);
			}
			changes.Any |= MakeRoom(entries);
			changes.Added = added.Count(entries.Contains);
			// What was sent and wasn't in the book any more was deleted in Sanctum. That goes for good:
			// the player can go back to an earlier save, and forward again. What is still there can be
			// deleted later on, also when the game has forgotten it by then.
			string remember = string.Join(' ', sent.Where(id => !before.Contains(id) && !news.ContainsKey(id))
				.TakeLast(MaxDeleted).Concat(news.Keys.Union(entries.OfType<JsonObject>().Select(EventOf).Where(id => id != null))));
			ours["sent"] ??= "";
			changes.Any |= SetSent(book, remember);
			string never = string.Join(' ', undone.Distinct().TakeLast(MaxDeleted));
			if (never != string.Join(' ', Ids(ours["undone"])))
			{
				ours["undone"] = never;
				changes.Any = true;
			}
			return changes;
		}

		/// <summary>
		/// Whether a card's own book has something from a pawn's log, as it was sent: the card was
		/// exported. Without the log in the library, any log will do.
		/// </summary>
		public static bool HasCopy(JsonObject own, JsonObject library)
		{
			HashSet<string> known = library == null ? null : KnownIn(library);
			return SentOf(own).Concat(EntriesOf(own).Where(e => EventOf(e) != null && IsAsSent(e)).Select(EventOf))
				.Any(id => id != Today && known?.Contains(id) != false);
		}

		/// <summary>
		/// Takes a pawn's log out of a card's own book, for a card that uses the one in the library
		/// again. What was edited in the card stays there, and is what is told. What was deleted or
		/// switched off in the card, is in the library from now on. False when there was nothing to take.
		/// </summary>
		/// <param name="changed">Whether that changed the library's book.</param>
		public static bool TakeOut(JsonObject own, JsonObject library, out bool changed)
		{
			changed = false;
			if (!HasCopy(own, library))
				return false;
			JsonArray entries = own["entries"] as JsonArray, all = library["entries"] as JsonArray;
			HashSet<string> known = KnownIn(library), still = EntriesOf(own).Select(EventOf).ToHashSet();
			Dictionary<string, JsonObject> there = EntriesOf(library).Where(e => EventOf(e) != null).GroupBy(EventOf)
				.ToDictionary(e => e.Key, e => e.First());
			foreach (string id in SentOf(own).Where(id => !still.Contains(id)))
				if (there.TryGetValue(id, out JsonObject deleted) && IsAsSent(deleted))
					changed |= all.Remove(deleted);
			// Only this once: what is taken out here isn't deleted.
			SetSent(own, null);
			foreach (JsonObject entry in EntriesOf(own).Where(e => EventOf(e) is string id && known.Contains(id)).ToList())
			{
				there.TryGetValue(EventOf(entry), out JsonObject same);
				bool on = IsSet(entry, "enabled"), asSent = IsAsSent(entry), switched = !asSent && IsAsSent(Switched(entry, !on));
				// An edit that is in both was made in the library, before the export. What is on in the card
				// and off in the library can have been switched off there since.
				if (same != null && !asSent && IsSet(same, "enabled") != on
					&& (IsAsSent(same) ? !on || switched : !on && Mark(Switched(same, on)) == Mark(entry)))
				{
					same["enabled"] = on;
					changed = true;
				}
				if (asSent || switched || same != null && Mark(same) == Mark(entry))
					entries.Remove(entry);
				else
					Extensions(entry)["group_override"] = true;
			}
			return true;
		}

		private static JsonObject Switched(JsonObject entry, bool on)
		{
			JsonObject other = entry.DeepClone().AsObject();
			other["enabled"] = on;
			return other;
		}

		/// <summary>
		/// The events that were sent to a book, also those that were deleted in Sanctum. When a card is
		/// exported, all its books become one, which can have the reader's own first. Then only what is
		/// in the entries is left, so the first entry has the list, too.
		/// </summary>
		private static List<string> SentOf(JsonObject book) => Ids(About(book)?["sent"])
			.Union(EntriesOf(book).Where(e => EventOf(e) == Today).SelectMany(e => Ids(About(e)["sent"]))).ToList();

		/// <param name="sent">Null when it isn't the pawn's book any more.</param>
		private static bool SetSent(JsonObject book, string sent)
		{
			bool changed = false;
			foreach (JsonObject about in EntriesOf(book).Where(e => EventOf(e) == Today).Append(book).Select(About))
			{
				// The reader's own book has no list, and isn't given one.
				if (about == null || CardParts.TextOf(about["sent"]) == sent || about["event"] == null && about["sent"] == null)
					continue;
				if (sent == null)
					about.Remove("sent");
				else
					about["sent"] = sent;
				changed = true;
			}
			return changed;
		}

		private static string[] Ids(JsonNode list) =>
			(CardParts.TextOf(list) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

		private static HashSet<string> KnownIn(JsonObject book) => EntriesOf(book).Select(EventOf).Where(id => id != null)
			.Concat(SentOf(book)).Concat(Ids(About(book)?["undone"])).ToHashSet();

		private static IEnumerable<JsonObject> EntriesOf(JsonObject book) =>
			(book?["entries"] as JsonArray ?? new JsonArray()).OfType<JsonObject>();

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

		/// <summary>Who was part of what a book has for adults.</summary>
		public static IEnumerable<string> PeopleIn(JsonObject book) => EntriesOf(book).SelectMany(People);

		/// <summary>The entries that are something that happened.</summary>
		private static List<JsonObject> Events(JsonArray entries) => entries.OfType<JsonObject>()
			.Where(e => EventOf(e) is string id && id != Today).ToList();

		/// <summary>The last events that are worth telling whatever the chat is about, as long as they aren't too long.</summary>
		private static HashSet<string> Latest(List<LogEvent> events)
		{
			HashSet<string> latest = new HashSet<string>();
			int length = 0;
			foreach (LogEvent happened in Enumerable.Reverse(events).Where(e => !e.Everyday && !e.Explicit).Take(AlwaysThere))
			{
				length += happened.Text.Length;
				if (latest.Count > 0 && length > AlwaysLength)
					break;
				latest.Add(happened.Id);
			}
			return latest;
		}

		// ---------- entries ----------

		private static JsonObject Entry(LogEvent happened, bool always, bool enabled)
		{
			JsonObject about = new JsonObject { ["event"] = happened.Id, ["tick"] = happened.Tick };
			if (happened.Everyday)
				about["everyday"] = true;
			if (happened.Adults)
			{
				about["adults"] = true;
				about["people"] = string.Join(' ', happened.People);
			}
			string date = CardText.Label(happened.Date), text = date + ": " + CardText.Label(happened.Text);
			// Only braces and what escapes them could end the condition too soon.
			if (happened.Explicit)
				text = BetweenAdults + text.Replace('\\', '/') + EndOfIt;
			return Entry(about, date + ": " + CardText.Label(happened.Label), text, happened.Keys, always, happened.Tick,
				enabled);
		}

		/// <summary>
		/// Two pawns have one each, from when they were last sent. The order is the day, which is
		/// always lower than a tick on it: so this comes first, and the newer one counts.
		/// </summary>
		private static JsonObject TodayEntry(string text, int now)
		{
			JsonObject entry = Entry(new JsonObject { ["event"] = Today }, CardText.Label(text), CardText.Label(text),
				Array.Empty<string>(), true, now / TicksPerDay);
			// Of a group, Sanctum then takes the one with the highest order.
			Extensions(entry)["group_override"] = true;
			return entry;
		}

		private static JsonObject Entry(JsonObject about, string title, string text, IEnumerable<string> keys, bool always,
			int order, bool enabled = true)
		{
			JsonObject entry = new JsonObject
			{
				["keys"] = new JsonArray(keys.Select(CardText.Label).Where(IsKey).Distinct()
					.Select(k => (JsonNode)k).ToArray()),
				["secondary_keys"] = new JsonArray(),
				["comment"] = title,
				["content"] = text,
				["constant"] = false,
				["selective"] = true,
				["insertion_order"] = order,
				["enabled"] = enabled,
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
					[Extension] = about
				}
			};
			SetAlways(entry, always);
			about["mark"] = Mark(entry);
			return entry;
		}

		/// <summary>
		/// Whether an entry is always in the chat, and always fits. If only one of two books has it
		/// that way, that one is told: the other could still find no room.
		/// </summary>
		private static void SetAlways(JsonObject entry, bool always)
		{
			entry["constant"] = always;
			JsonObject extensions = Extensions(entry);
			extensions["ignore_budget"] = always;
			extensions["group_weight"] = always ? 100 : 0;
			About(entry)["always"] = always;
		}

		/// <summary>One letter is in every other sentence, and /this/ is a search pattern in Sanctum.</summary>
		private static bool IsKey(string key) => key.Length > 1 && key[0] != '/';

		/// <summary>Brings an entry up to date. False when nothing changed.</summary>
		private static bool Renew(JsonObject entry, JsonObject now)
		{
			JsonObject about = About(entry), news = About(now);
			if (CardParts.TextOf(about["mark"]) == CardParts.TextOf(news["mark"]))
				return false;
			if (IsSet(entry, "constant") != IsSet(now, "constant"))
				SetAlways(entry, IsSet(now, "constant"));
			foreach (string part in Marked)
				entry[part] = now[part]?.DeepClone();
			entry["extensions"][Extension] = news.DeepClone();
			return true;
		}

		/// <summary>
		/// Takes out the oldest when there are too many, but small talk that is switched off first.
		/// What was edited stays.
		/// </summary>
		private static bool MakeRoom(JsonArray entries)
		{
			List<JsonObject> ours = Events(entries);
			List<JsonObject> out_ = ours.Where(IsAsSent)
				.OrderBy(e => IsSet(e, "enabled")).ThenBy(e => Number(About(e)["tick"]))
				.Take(Math.Max(0, ours.Count - MaxEntries)).ToList();
			foreach (JsonObject entry in out_)
				entries.Remove(entry);
			return out_.Count > 0;
		}

		private static bool IsAsSent(JsonObject entry) => CardParts.TextOf(About(entry)["mark"]) == Mark(entry);

		private static readonly string[] Marked =
			{ "keys", "secondary_keys", "comment", "content", "constant", "insertion_order", "enabled" };

		/// <summary>The same for as long as nobody edits the entry. Sanctum adds settings of its own, which don't count.</summary>
		private static string Mark(JsonObject entry)
		{
			JsonObject marked = new JsonObject { ["position"] = Extensions(entry)?["position"]?.DeepClone() };
			foreach (string part in Marked)
				marked[part] = entry[part]?.DeepClone();
			return CardParts.Mark(marked).Substring(0, 12);
		}

		// ---------- reading ----------

		private static JsonObject Extensions(JsonObject entry) => entry["extensions"] as JsonObject;

		private static JsonObject About(JsonObject entry) => Extensions(entry)?[Extension] as JsonObject;

		private static string EventOf(JsonObject entry) => CardParts.TextOf(About(entry)?["event"]);

		private static string[] People(JsonObject entry) => (CardParts.TextOf(About(entry)?["people"]) ?? "")
			.Split(' ', StringSplitOptions.RemoveEmptyEntries);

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
