using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace SanctumBridge.Tests
{
	/// <summary>What the mod remembers of the game's log.</summary>
	public class LogEventsTests
	{
		internal static LogEvent Event(string id, int tick, bool everyday = false, bool adults = false, string text = null,
			params string[] keys) => new LogEvent
			{
				Id = id,
				Tick = tick,
				Date = "day " + tick / 60000,
				Label = "Insult",
				Text = text ?? "Kit insulted Vera (" + id + ").",
				Keys = keys.Length > 0 ? keys.ToList() : new List<string> { "Kit" },
				Everyday = everyday,
				Adults = adults,
				People = adults ? new List<string> { "rw-0123456789abcdef", "rw-kit" } : new List<string>()
			};

		internal static LogEvents Log(int now, params LogEvent[] events)
		{
			LogEvents log = new LogEvents { Now = now, Today = "Today is day " + now / 60000, Title = "Vera: RimWorld log", About = "What happened." };
			foreach (LogEvent happened in events)
				log.Add(happened);
			return log;
		}

		[Fact]
		public void KeepsThemInOrderAndOnce()
		{
			LogEvents log = Log(100, Event("b", 20), Event("a", 10), Event("c", 30), Event("d", 20));
			Assert.Equal("a b d c", string.Join(' ', log.All.Select(e => e.Id)));
			log.Add(Event("b", 40, text: "More"));
			Assert.Equal("a d c b", string.Join(' ', log.All.Select(e => e.Id)));
			Assert.Equal("More", log.All.Last().Text);
		}

		[Fact]
		public void ComesBackFromASave()
		{
			LogEvents log = Log(100, Event("a", 10, true, false, "One\nand \"two\" | three", "Kit", "Old Bo"),
				Event("b", -5, false, true, "", "Ann"));
			log.All[0].Explicit = true;
			LogEvents back = new LogEvents();
			back.Unpack(log.Pack());
			Assert.Equal(2, back.All.Count);
			LogEvent a = back.All[1];
			Assert.Equal(("a", 10, true, false, "day 0", "Insult", "One\nand \"two\" | three", "Kit,Old Bo"),
				(a.Id, a.Tick, a.Everyday, a.Adults, a.Date, a.Label, a.Text, string.Join(',', a.Keys)));
			Assert.Equal((true, true, "rw-0123456789abcdef,rw-kit"),
				(back.All[0].Adults, back.All[0].Explicit, string.Join(',', back.All[0].People)));
			Assert.Equal((false, 0), (a.Explicit, a.People.Count));
			back.Unpack("");
			Assert.Empty(back.All);
			back.Unpack("nonsense\u001e\u001f\u001f\u001f\u001f\u001f\u001f");
			Assert.Empty(back.All);
		}

		[Fact]
		public void SmallTalkGoesFirstWhenThereIsTooMuch()
		{
			LogEvents log = Log(10000, Event("first", 1));
			for (int i = 0; i < LogEvents.MaxEveryday + 5; i++)
				log.Add(Event("e" + i, 10 + i, true));
			Assert.Equal(LogEvents.MaxEveryday, log.All.Count(e => e.Everyday));
			Assert.Equal(14, log.LostEveryday);
			Assert.Equal(-1, log.LostOther);
			Assert.Contains(log.All, e => e.Id == "first");
			Assert.False(log.NeverHappened(12, true));
			Assert.True(log.NeverHappened(12, false));
			for (int i = 0; i < LogEvents.MaxOther; i++)
				log.Add(Event("o" + i, 1000 + i));
			Assert.DoesNotContain(log.All, e => e.Id == "first");
			Assert.Equal(1, log.LostOther);
		}
	}

	/// <summary>The lorebook made of it.</summary>
	public class LogBookTests
	{
		private static LogEvent Event(string id, int tick, bool everyday = false, bool adults = false, string text = null,
			params string[] keys) => LogEventsTests.Event(id, tick, everyday, adults, text, keys);

		private static LogEvents Log(int now, params LogEvent[] events) => LogEventsTests.Log(now, events);

		private static readonly HashSet<string> Nobody = new HashSet<string>(), Kit = new HashSet<string> { "rw-kit" };

		private static JsonObject Book(LogEvents log, HashSet<string> minors = null)
		{
			JsonObject book = LogBook.New(log);
			LogBook.Update(book, log, minors ?? Nobody);
			return book;
		}

		private static IEnumerable<JsonObject> Entries(JsonObject book) => book["entries"].AsArray().Cast<JsonObject>();

		private static JsonObject Entry(JsonObject book, string id) =>
			Entries(book).SingleOrDefault(e => (string)e["extensions"]["sanctum_bridge"]?["event"] == id);

		private static string Ids(JsonObject book) =>
			string.Join(' ', Entries(book).Select(e => (string)e["extensions"]["sanctum_bridge"]["event"]));

		[Fact]
		public void AnEntryForEachEventWithItsTickAsTheOrder()
		{
			JsonObject book = Book(Log(600000, Event("b", 340000), Event("a", 220000, keys: new[] { "Kit", "Kit", " Old  Bo", "X", "/a/", "" })));
			Assert.Equal("Vera: RimWorld log", (string)book["name"]);
			Assert.Equal("today a b", Ids(book));
			JsonObject a = Entry(book, "a");
			Assert.Equal(220000, (int)a["insertion_order"]);
			Assert.Equal("day 3: Insult", (string)a["comment"]);
			Assert.Equal("day 3: Kit insulted Vera (a).", (string)a["content"]);
			Assert.Equal(new[] { "Kit", "Old Bo" }, a["keys"].AsArray().Select(k => (string)k));
			Assert.Equal(new[] { 0, 1, 2 }, Entries(book).Select(e => (int)e["id"]));
			JsonObject today = Entry(book, "today");
			Assert.Equal((10, true, true), ((int)today["insertion_order"], (bool)today["constant"],
				(bool)today["extensions"]["ignore_budget"]));
			Assert.Equal("Today is day 10", (string)today["content"]);
			// The same event is in the other's book too, and Sanctum takes one of a group.
			Assert.Equal("rimworld a", (string)a["extensions"]["group"]);
		}

		[Fact]
		public void NothingFromTheGameRunsInSanctum()
		{
			LogEvent odd = Event("a", 1, text: "{{user}} {% if %} \u0001 x\ny", keys: new[] { "{{char}}" });
			(odd.Label, odd.Date) = ("{{a}}", "{{b}}");
			LogEvents log = Log(2, odd);
			(log.Title, log.Today) = ("{{c}}", "{{d}}");
			string all = Book(log).ToJsonString();
			Assert.DoesNotContain("{{", all);
			Assert.DoesNotContain("{%", all);
			Assert.Equal("b: user % if % x y", (string)Entry(Book(log), "a")["content"]);
		}

		[Fact]
		public void OnlyTheLastFewAreAlwaysThere()
		{
			List<LogEvent> events = Enumerable.Range(0, 20).Select(i => Event("e" + i, 100 + i)).ToList();
			events.Add(Event("talk", 500, true));
			JsonObject book = Book(Log(1000, events.ToArray()));
			string Always() => string.Join(' ', Entries(book).Where(e => (bool)e["constant"])
				.Select(e => (string)e["extensions"]["sanctum_bridge"]["event"]));
			Assert.Equal("today " + string.Join(' ', Enumerable.Range(8, 12).Select(i => "e" + i)), Always());

			LogBook.Changes changes = LogBook.Update(book, Log(1100, events.Append(Event("new", 1050)).ToArray()), Nobody);
			Assert.Equal((true, 1), (changes.Any, changes.Added));
			Assert.EndsWith("e19 new", Always());
			Assert.DoesNotContain("e8 ", Always());
			Assert.False(LogBook.Update(book, Log(1100, events.Append(Event("new", 1050)).ToArray()), Nobody).Any);
		}

		[Fact]
		public void WhatWasEditedOrDeletedInSanctumStays()
		{
			LogEvent[] events = { Event("a", 10), Event("b", 20), Event("c", 30) };
			JsonObject book = Book(Log(40, events));
			Entry(book, "a")["content"] = "Mine";
			Entry(book, "b")["enabled"] = false;
			book["entries"].AsArray().Remove(Entry(book, "c"));
			book["entries"].AsArray().Add(new JsonObject { ["id"] = 77, ["keys"] = new JsonArray("x"), ["content"] = "Own", ["extensions"] = new JsonObject() });
			events[0].Text = events[1].Text = events[2].Text = "News";
			LogBook.Update(book, Log(50, events.Append(Event("d", 45)).ToArray()), Nobody);
			Assert.Equal("Mine", (string)Entry(book, "a")["content"]);
			Assert.False((bool)Entry(book, "b")["enabled"]);
			Assert.DoesNotContain("News", (string)Entry(book, "b")["content"]);
			Assert.Null(Entry(book, "c"));
			Assert.Contains(Entries(book), e => (string)e["content"] == "Own");
			Assert.Equal(78, (int)Entry(book, "d")["id"]);
		}

		/// <summary>Sanctum fills in settings when it saves a book, and that is no edit.</summary>
		[Fact]
		public void SettingsSanctumAddsAreNoEdits()
		{
			JsonObject book = Book(Log(40, Event("a", 10)));
			foreach (JsonObject entry in Entries(book))
			{
				entry["case_sensitive"] = false;
				entry["extensions"]["case_sensitive"] = false;
			}
			Assert.Equal(1, LogBook.Update(book, Log(50, Event("a", 10, text: "News"), Event("b", 20)), Nobody).Added);
			Assert.Equal("day 0: News", (string)Entry(book, "a")["content"]);
		}

		[Fact]
		public void AnEarlierSaveTakesBackWhatNeverHappened()
		{
			JsonObject book = Book(Log(400, Event("a", 100), Event("b", 200), Event("c", 300), Event("d", 350)));
			Entry(book, "c")["content"] = "Mine";
			LogBook.Update(book, Log(250, Event("a", 100), Event("e", 240)), Nobody);
			Assert.Equal("today a c e", Ids(book));

			// From before the mod kept a log, or so long ago that it isn't kept any more.
			LogEvents late = Log(1000, Event("f", 900));
			(late.Since, late.LostOther) = (100, 240);
			LogBook.Update(book, late, Nobody);
			Assert.Equal("today a c e f", Ids(book));
			Assert.False((bool)Entry(book, "a")["constant"]);
		}

		[Fact]
		public void NothingForAdultsWhenSomeoneIsAMinor()
		{
			LogEvent[] events = { Event("a", 10), Event("b", 20, adults: true) };
			Assert.Null(Entry(Book(Log(30, events), Kit), "b"));
			JsonObject book = Book(Log(30, events));
			Assert.NotNull(Entry(book, "b"));
			Entry(book, "b")["content"] = "Mine";
			Assert.True(LogBook.Update(book, null, Kit).Any);
			Assert.Equal("today a", Ids(book));
			LogBook.Update(book, Log(30, events), Kit);
			Assert.Null(Entry(book, "b"));
			// Older again: it was never deleted by hand.
			LogBook.Update(book, Log(30, events), Nobody);
			Assert.NotNull(Entry(book, "b"));
			book["entries"].AsArray().Remove(Entry(book, "b"));
			LogBook.Update(book, Log(30, events), Kit);
			LogBook.Update(book, Log(30, events), Nobody);
			Assert.Null(Entry(book, "b"));
			Assert.Equal("rw-0123456789abcdef rw-kit", string.Join(' ', LogBook.PeopleIn(Book(Log(30, events)))));
		}

		/// <summary>Sanctum looks at the ages for every reply, so this is how it has to be written.</summary>
		[Fact]
		public void WhatIsAboutSexIsForAChatOfTwoAdults()
		{
			LogEvent said = Event("a", 10, adults: true, text: "Kit\\ said }} {{yes::no");
			said.Explicit = true;
			JsonObject book = Book(Log(30, said, Event("b", 20, adults: true)));
			string content = (string)Entry(book, "a")["content"];
			Assert.StartsWith("{{if::!{{user}} || {{char2}} || {{participants}}!=", content);
			Assert.Contains(" || !{{calc::min({{char::age}},{{user::age}})}}>=18 ||", content);
			Assert.EndsWith("::::day 0: Kit/ said yes::no}}", content);
			Assert.Equal((false, true), ((bool)Entry(book, "a")["constant"], (bool)Entry(book, "b")["constant"]));
			Assert.False(LogBook.Update(book, Log(30, said, Event("b", 20, adults: true)), Nobody).Any);
		}

		[Fact]
		public void OnlyTheLastSmallTalkCanComeUp()
		{
			List<LogEvent> events = Enumerable.Range(0, 12).Select(i => Event("t" + i, i, true)).Prepend(Event("a", 0)).ToList();
			JsonObject book = Book(Log(100, events.ToArray()));
			string Off() => string.Join(' ', Entries(book).Where(e => !(bool)e["enabled"])
				.Select(e => (string)e["extensions"]["sanctum_bridge"]["event"]));
			Assert.Equal("t0 t1", Off());
			Entry(book, "t0")["enabled"] = true;
			events.Add(Event("t12", 50, true));
			LogBook.Update(book, Log(100, events.ToArray()), Nobody);
			Assert.Equal("t1 t2", Off());
			// So long ago that the game's side doesn't have it any more.
			LogEvents late = Log(200, Event("b", 190));
			late.LostEveryday = late.LostOther = late.Since = 150;
			LogBook.Update(book, late, Nobody);
			Assert.Equal(12, Off().Split(' ').Length);
			Assert.False(LogBook.Update(book, late, Nobody).Any);
		}

		[Fact]
		public void WhatIsAlwaysThereAlwaysFitsAndIsNotTooLong()
		{
			(bool, bool, int) How(JsonObject entry) => ((bool)entry["constant"], (bool)entry["extensions"]["ignore_budget"],
				(int)entry["extensions"]["group_weight"]);
			LogEvent[] events = Enumerable.Range(0, 5).Select(i => Event("e" + i, i, text: new string('x', 900))).ToArray();
			JsonObject book = Book(Log(100, events));
			Assert.Equal((false, false, 0), How(Entry(book, "e2")));
			Assert.Equal((true, true, 100), How(Entry(book, "e3")));
			Assert.Null(Entry(book, "e3")["extensions"]["group_override"]);

			// The reader's own words are told rather than the other book's, for as long as any would be.
			Entry(book, "e4")["content"] = "Mine";
			LogBook.Update(book, Log(100, events), Nobody);
			Assert.Equal((true, true, 100), How(Entry(book, "e4")));
			Assert.True((bool)Entry(book, "e4")["extensions"]["group_override"]);
			Assert.False(LogBook.Update(book, Log(100, events), Nobody).Any);
			events = events.Append(Event("e5", 50, text: new string('x', 5000))).ToArray();
			LogBook.Update(book, Log(100, events), Nobody);
			Assert.Equal((true, true, 100), How(Entry(book, "e5")));
			Assert.Equal((false, false, 0), How(Entry(book, "e4")));
			Assert.Equal((false, false, 0), How(Entry(book, "e3")));
			Assert.Equal("Mine", (string)Entry(book, "e4")["content"]);

			// Those who want something of theirs in every chat get it.
			Entry(book, "e0")["constant"] = true;
			LogBook.Update(book, Log(100, events), Nobody);
			Assert.True((bool)Entry(book, "e0")["constant"]);
		}

		[Fact]
		public void WhatWasDeletedStaysAwayWhicheverSaveIsPlayed()
		{
			LogEvent[] events = { Event("a", 10), Event("b", 20), Event("c", 30) };
			JsonObject book = Book(Log(40, events));
			book["entries"].AsArray().Remove(Entry(book, "c"));
			LogBook.Update(book, Log(25, events[0], events[1]), Nobody);
			LogBook.Update(book, Log(15, events[0]), Nobody);
			Assert.Equal("today a", Ids(book));
			LogBook.Update(book, Log(40, events), Nobody);
			Assert.Equal("today a b", Ids(book));
		}

		/// <summary>Also when the game had forgotten about it before it was deleted.</summary>
		[Fact]
		public void WhatIsDeletedLaterOnStaysAwayToo()
		{
			LogEvent[] all = { Event("a", 10), Event("b", 20), Event("c", 30) };
			JsonObject book = Book(Log(100, all));
			Entry(book, "c")["comment"] = "edited";
			LogBook.Update(book, Log(25, all[0], all[1]), Nobody);
			book["entries"].AsArray().Remove(Entry(book, "c"));
			LogBook.Update(book, Log(25, all[0], all[1]), Nobody);
			LogBook.Update(book, Log(100, all), Nobody);
			Assert.Null(Entry(book, "c"));
			Assert.False(LogBook.Update(book, Log(100, all), Nobody).Any);
		}

		[Fact]
		public void SmallTalkIsThereNextToALotOfOtherEvents()
		{
			JsonObject book = null;
			List<LogEvent> events = new List<LogEvent>();
			LogEvents Now()
			{
				LogEvents log = Log(2000, events.ToArray());
				log.LostOther = 900;
				return log;
			}
			for (int half = 0; half < 2; half++)
			{
				events = Enumerable.Range(half * 750, 750).Select(i => Event("a" + i, i)).ToList();
				book ??= LogBook.New(Now());
				LogBook.Update(book, Now(), Nobody);
			}
			for (int round = 0; round < 2; round++)
			{
				events.AddRange(Enumerable.Range(0, 12).Select(i => Event("t" + round + "x" + i, 1600 + 100 * round + i, true)));
				Assert.Equal(10, LogBook.Update(book, Now(), Nobody).Added);
				Assert.Equal(1501, Entries(book).Count());
				Assert.Equal(10, Entries(book).Count(e => (bool?)e["extensions"]["sanctum_bridge"]["everyday"] == true && (bool)e["enabled"]));
				Assert.False(LogBook.Update(book, Now(), Nobody).Any);
			}
		}

		/// <summary>Sanctum takes the one with the highest order out of a group, if it is asked to.</summary>
		[Fact]
		public void TheNewerDayCounts()
		{
			JsonNode early = Entry(Book(Log(100, Event("a", 1))), "today"), late = Entry(Book(Log(200000, Event("a", 1))), "today");
			Assert.True((bool)early["extensions"]["group_override"] && (bool)late["extensions"]["group_override"]);
			Assert.True((int)early["insertion_order"] < (int)late["insertion_order"]);
			Assert.Equal((string)early["extensions"]["group"], (string)late["extensions"]["group"]);
		}

		[Fact]
		public void ABookDoesNotGrowForever()
		{
			JsonObject book = null;
			for (int year = 0; year < 5; year++)
			{
				LogEvents log = Log((year + 1) * 1000);
				log.LostOther = log.LostEveryday = year * 1000;
				for (int i = 0; i < 500; i++)
					log.Add(Event(year + "-" + i, year * 1000 + i, i % 5 == 0));
				book ??= LogBook.New(log);
				LogBook.Update(book, log, Nobody);
			}
			Assert.Equal(1501, Entries(book).Count());
			Assert.NotNull(Entry(book, "today"));
			Assert.Null(Entry(book, "0-0"));
			Assert.Null(Entry(book, "0-1"));
			Assert.NotNull(Entry(book, "4-499"));
		}

		[Fact]
		public void SaysWhatIsInIt()
		{
			JsonObject book = Book(Log(400000, Enumerable.Range(1, 7).Select(i => Event("e" + i, i * 60000)).ToArray()));
			JsonObject summary = LogBook.Summary(book);
			Assert.Equal(7, (int)summary["count"]);
			Assert.Equal("day 7: Insult|day 6: Insult|day 5: Insult|day 4: Insult|day 3: Insult",
				string.Join('|', summary["latest"].AsArray().Select(l => (string)l)));
		}
	}

	public sealed partial class BridgeTests
	{
		private static LogEvents Log(int now, params LogEvent[] events) => LogEventsTests.Log(now, events);
		private static LogEvent Event(string id, int tick, bool adults = false) => LogEventsTests.Event(id, tick, adults: adults);

		private string Books(string id) => string.Join(' ',
			(sanctum.Cards[id]["data"]["extensions"]["sanctum"]["lorebooks"] as JsonArray ?? new JsonArray()).Select(b => (string)b));

		private JsonNode Link => sanctum.Storage["sent"][Pawn];

		/// <summary>"Copy to persona" in Sanctum: a copy with everything on it.</summary>
		private void Copy(string from, string to, bool persona = true)
		{
			sanctum.Cards[to] = sanctum.Cards[from].DeepClone().AsObject();
			sanctum.Pictures[to] = sanctum.Pictures[from];
			if (persona)
				sanctum.Personas.Add(to);
		}

		private void Delete(string id)
		{
			sanctum.Cards.Remove(id);
			sanctum.Pictures.Remove(id);
			sanctum.Personas.Remove(id);
		}

		[Fact]
		public async Task TheLogGoesInALorebookOfItsOwn()
		{
			Sent sent = await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal(2, sent.Events);
			Assert.Equal("book-0", Books("card-0"));
			Assert.Equal("book-0", (string)Link["book"]);
			Assert.Equal(2, (int)Link["log"]["count"]);
			Assert.Equal(3, sanctum.Books["book-0"]["entries"].AsArray().Count);

			sanctum.Asked.Clear();
			await Send(Vera(), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.DoesNotContain(sanctum.Asked, a => a.StartsWith("PUT"));
			Assert.Equal(1, (await Send(Vera(), Existing.Update, Log(100, Event("a", 10), Event("b", 20), Event("c", 30)))).Events);
			Assert.Single(sanctum.Books);

			// Without the log, the book is left as it is.
			sent = await Send(Vera("35"), Existing.Update);
			Assert.Equal((0, 3), (sent.Events, (int)Link["log"]["count"]));
		}

		[Fact]
		public async Task NoLorebookWhileNothingHappened()
		{
			await Send(Vera(), log: Log(100));
			CardParts minor = Vera("16");
			minor.Minor = true;
			await Send(minor, Existing.Update, Log(100, Event("b", 20, true)));
			Assert.Empty(sanctum.Books);
			Assert.Equal("", Books("card-0"));
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10)));
			Assert.Equal("book-0", Books("card-0"));
		}

		[Fact]
		public async Task ALorebookTakenOffTheCardOrDeletedDoesNotComeBack()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			sanctum.Cards["card-0"]["data"]["extensions"]["sanctum"]["lorebooks"] = new JsonArray("mine");
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal("mine", Books("card-0"));

			sanctum.Books.Clear();
			await Send(Vera("36"), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Empty(sanctum.Books);
			Assert.Equal("book-0", (string)Link["book"]);
			Assert.Null(Link["log"]);

			// The plugin's page: "Start a new log".
			Link.AsObject().Remove("book");
			sanctum.Books["other"] = new JsonObject();
			Assert.Equal(2, (await Send(Vera("36"), Existing.Update, Log(100, Event("a", 10), Event("b", 20)))).Events);
			Assert.Equal("mine book-1", Books("card-0"));
		}

		[Fact]
		public async Task APersonaMadeOfTheCardIsUpdatedToo()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			await Send(Vera("35", 2), Existing.Update);
			Copy("card-0", "vera-persona");
			Copy("card-0", "vera-copy", persona: false);
			sanctum.Cards["vera-copy"]["data"]["name"] = "Vera (copy)";
			sanctum.Cards["vera-persona"]["data"]["nickname"] = "Vee";
			sanctum.Cards["vera-persona"]["data"]["description"] = "Written in Sanctum";
			sanctum.Pictures["vera-persona"] = FakeSanctum.Png(9);

			CardParts news = Vera("36", 3);
			news.AddLabel("nickname", "Doc");
			Sent sent = await Send(news, Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal((2, 1, true), (sent.Cards, sent.Events, sent.Beside));
			Assert.Equal(new[] { "nickname" }, sent.Kept);
			Assert.Equal(("36", "36", "35"), (Age("card-0"), Age("vera-persona"), Age("vera-copy")));
			Assert.Equal("Written in Sanctum", (string)sanctum.Cards["vera-persona"]["data"]["description"]);
			Assert.Equal("Doc", (string)sanctum.Cards["card-0"]["data"]["nickname"]);
			Assert.Equal(("book-0", "book-0"), (Books("card-0"), Books("vera-persona")));
			Assert.Equal(FakeSanctum.Png(3), sanctum.Pictures["card-0"]);
			Assert.Equal(FakeSanctum.Png(9), sanctum.Pictures["vera-persona"]);
			Assert.Equal(FakeSanctum.Png(3), sanctum.Assets["vera-persona/assets/x_alt/images/sanctum-bridge.png"]);
			Assert.Equal("vera-persona", (string)Assert.Single(Link["copies"].AsArray()));

			// "Duplicate" on the persona: that one is the reader's.
			Copy("vera-persona", "vera-variant");
			sanctum.Cards["vera-variant"]["data"]["name"] = "Vera (copy)";
			await Send(Vera("36", 4), Existing.Update);
			Assert.Equal(FakeSanctum.Png(4), sanctum.Assets["vera-persona/assets/x_alt/images/sanctum-bridge.png"]);
			Assert.DoesNotContain("vera-variant/assets/x_alt/images/sanctum-bridge.png", sanctum.Assets.Keys);
			Delete("vera-variant");

			// Then only the persona is left, and later it is a character again.
			Delete("card-0");
			sent = await Send(Vera("37", 3));
			Assert.Equal(Outcome.Exists, sent.Outcome);
			sent = await Send(Vera("37", 3), Existing.Update);
			Assert.Equal((Outcome.Updated, "37", "35"), (sent.Outcome, Age("vera-persona"), Age("vera-copy")));
			Assert.Equal(("vera-persona", "personas"), ((string)Link["card"], (string)Link["kind"]));
			// It could come back from an export.
			Assert.Equal("card-0", (string)Link["was"]);
			Assert.NotNull(sanctum.Storage["marks:card-0"]);
			Delete("vera-copy");
			Copy("vera-persona", "vera-again", persona: false);
			Delete("vera-persona");
			await Send(Vera("38", 3), Existing.Update);
			Assert.Equal(("38", "characters"), (Age("vera-again"), (string)Link["kind"]));
			Assert.Single(sanctum.Cards);
			Assert.Equal("vera-persona", (string)Link["was"]);
			Assert.Null(sanctum.Storage["marks:card-0"]);
			await Send(Vera("38", 3), Existing.New);
			Assert.Null(Link["was"]);
			Assert.Null(sanctum.Storage["marks:vera-persona"]);
		}

		/// <summary>The game asks by the name of what is left, whatever was made of it.</summary>
		[Fact]
		public async Task ADuplicateTakesOverWhenNothingElseIsLeft()
		{
			await Send(Vera());
			Copy("card-0", "persona");
			sanctum.Cards["persona"]["data"]["name"] = "Vera (copy)";
			Assert.Equal(1, (await Send(Vera("35"), Existing.Update)).Cards);
			Delete("persona");
			Copy("card-0", "variant", persona: false);
			sanctum.Cards["variant"]["data"]["name"] = "Vera (copy)";
			Assert.Equal(1, (await Send(Vera("36"), Existing.Update)).Cards);
			Assert.Equal("35", Age("variant"));
			Delete("card-0");
			Sent sent = await Send(Vera("37"));
			Assert.Equal((Outcome.Exists, "Vera (copy)", "35"), (sent.Outcome, sent.Name, Age("variant")));
			await Send(Vera("37"), Existing.Update);
			Assert.Equal(("37", "variant"), (Age("variant"), (string)Link["card"]));
		}

		/// <summary>Before 0.5 a card had no id that its copies share.</summary>
		[Fact]
		public async Task APersonaFromBeforeIsFoundByItsBirthday()
		{
			CardParts With(string age, string born)
			{
				CardParts parts = Vera(age);
				parts.AddCustom("born", "Born", born);
				return parts;
			}
			void Old(string id) => sanctum.Cards[id]["data"]["extensions"]["sanctum_bridge"].AsObject().Remove("id");
			await Send(With("34", "1st of Aprimay, 5466"));
			Old("card-0");
			sanctum.Storage["sent"] = new JsonObject { [Pawn] = new JsonObject { ["card"] = "card-0", ["name"] = "Vera" } };
			Copy("card-0", "mine");
			Copy("card-0", "namesake");
			sanctum.Cards["namesake"]["data"]["extensions"]["sanctum"]["custom_fields"][0]["value"] = "2nd of Aprimay, 5466";
			Copy("card-0", "unrelated");
			sanctum.Cards["unrelated"]["data"]["extensions"].AsObject().Remove("sanctum_bridge");

			int steps = 0;
			JsonObject cards = new JsonObject(sanctum.Cards.Select(c => KeyValuePair.Create(c.Key, (JsonNode)c.Value.DeepClone())));
			JsonNode storage = sanctum.Storage.DeepClone();
			for (bool failed = true; failed; steps++)
			{
				foreach (string id in sanctum.Cards.Keys.ToList())
					sanctum.Cards[id] = cards[id].DeepClone().AsObject();
				sanctum.Storage.Clear();
				foreach (KeyValuePair<string, JsonNode> entry in storage.AsObject())
					sanctum.Storage[entry.Key] = entry.Value?.DeepClone();
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(With("35", "1st of Aprimay, 5466"), Existing.Update)) != null;
				sanctum.FailAt = -1;
				Sent sent = await Send(With("36", "1st of Aprimay, 5466"), Existing.Update);
				Assert.Equal(2, sent.Cards);
				Assert.Empty(sent.Kept);
				Assert.Equal(("36", "36", "34", "34"), (Age("card-0"), Age("mine"), Age("namesake"), Age("unrelated")));
			}
			Assert.InRange(steps, 10, 40);
		}

		/// <summary>Someone who married since then has another last name.</summary>
		[Fact]
		public async Task APersonaFromBeforeIsFoundByItsOldName()
		{
			CardParts With(string name)
			{
				CardParts parts = new CardParts();
				parts.AddLabel("name", name);
				parts.AddCustom("born", "Born", "1st of Aprimay, 5466");
				return parts;
			}
			await Send(With("Vera Holt"));
			sanctum.Cards["card-0"]["data"]["extensions"]["sanctum_bridge"] = new JsonObject { ["revision"] = 1 };
			sanctum.Storage["sent"] = new JsonObject { [Pawn] = new JsonObject { ["card"] = "card-0", ["name"] = "Vera Holt" } };
			Copy("card-0", "mine");
			Assert.Equal(2, (await Send(With("Vera Bo"), Existing.Update)).Cards);
			Assert.Equal("Vera Bo", (string)sanctum.Cards["mine"]["data"]["name"]);
		}

		[Fact]
		public async Task ANewCardLeavesTheOthersAlone()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			Copy("card-0", "vera-persona");
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10)));
			Assert.Equal(Outcome.Created, (await Send(Vera("36"), Existing.New, Log(100, Event("a", 10), Event("b", 20)))).Outcome);
			string id = (string)Link["card"];
			await Send(Vera("37"), Existing.Update);
			Assert.Equal(("37", "35", "35"), (Age(id), Age("card-0"), Age("vera-persona")));
			Assert.Null(sanctum.Storage["marks:card-0"]);
			Assert.Null(sanctum.Storage["marks:vera-persona"]);
			// The log is the pawn's, so there is still one.
			Assert.Equal("book-0", Books(id));
			Assert.Single(sanctum.Books);
		}

		[Fact]
		public async Task NoCardOfAMinorGetsWhatIsForAdults()
		{
			await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20, true)));
			Assert.Contains("(b)", sanctum.Books["book-0"].ToJsonString());
			Copy("card-0", "vera-persona");
			sanctum.Cards["vera-persona"]["data"]["extensions"]["sanctum"]["fields"]["age"] = "17";
			// Even with the log turned off in the game.
			await Send(Vera(), Existing.Update);
			Assert.DoesNotContain("(b)", sanctum.Books["book-0"].ToJsonString());

			CardParts minor = Vera("16");
			minor.Minor = true;
			sanctum.Storage.Clear();
			await Send(minor, log: Log(100, Event("a", 10), Event("b", 20, true)));
			Assert.DoesNotContain("(b)", sanctum.Books["book-1"].ToJsonString());
		}

		/// <summary>The log is in every chat with a card that uses it, also with one the bridge leaves alone.</summary>
		[Theory]
		[InlineData("17")]
		[InlineData("sixteen")]
		[InlineData("\uff11\uff17")]
		public async Task NoCardThatUsesTheLogIsOfAMinor(string age)
		{
			LogEvents Lately() => Log(100, Event("a", 10), Event("b", 20, true));
			bool HasIt() => sanctum.Books["book-0"].ToJsonString().Contains("(b)");
			void Set(string id, string to) => sanctum.Cards[id]["data"]["extensions"]["sanctum"]["fields"]["age"] = to;
			await Send(Vera(), log: Lately());
			Assert.True(HasIt());
			Copy("card-0", "variant", persona: false);
			Set("variant", age);
			await Send(Vera(), Existing.Update, Lately());
			Assert.False(HasIt());
			Assert.Equal(age, Age("variant"));
			// Not with a lorebook of its own.
			sanctum.Cards["variant"]["data"]["extensions"]["sanctum"]["lorebooks"] = new JsonArray();
			await Send(Vera(), Existing.Update, Lately());
			Assert.True(HasIt());

			// The new card goes on with the same log, and the old one still has it.
			Set("card-0", age);
			await Send(Vera(), Existing.Update, Lately());
			Assert.False(HasIt());
			await Send(Vera(), Existing.New, Lately());
			Assert.False(HasIt());
			Assert.Equal(age, Age("card-0"));
		}

		[Fact]
		public async Task NothingForAdultsAboutSomeoneElseWhoIsAMinor()
		{
			CardParts Kit(string age)
			{
				CardParts kit = new CardParts();
				kit.AddLabel("name", "Kit");
				kit.AddField("age", age);
				return kit;
			}
			Task<Sent> SendKit(string age, Existing existing = Existing.Update) => Bridge.Send(sanctum.Port, Kit(age),
				Log(100, Event("b", 20, true)), "rw-kit", "New Hope", existing);
			LogEvents Lately() => Log(100, Event("a", 10), Event("b", 20, true));
			bool HasIt(string book) => sanctum.Books[book].ToJsonString().Contains("(b)");

			await Send(Vera(), log: Lately());
			await SendKit("20", Existing.Ask);
			Assert.True(HasIt("book-0") && HasIt("book-1"));
			// Kit's update takes it out of the log of the other, too.
			sanctum.Cards["card-1"]["data"]["extensions"]["sanctum"]["fields"]["age"] = "17";
			await SendKit("20");
			Assert.False(HasIt("book-0") || HasIt("book-1"));
			Assert.Equal(1, (int)Link["log"]["count"]);
			await Send(Vera(), Existing.Update, Lately());
			Assert.False(HasIt("book-0"));
			sanctum.Cards["card-1"]["data"]["extensions"]["sanctum"]["fields"]["age"] = "20";
			await Send(Vera(), Existing.Update, Lately());
			Assert.True(HasIt("book-0"));

			// Younger in the game now, which has ways to do that.
			CardParts vera = Vera();
			vera.Minors.Add("rw-kit");
			await Send(vera, Existing.Update, Lately());
			Assert.False(HasIt("book-0"));
		}

		/// <summary>Kit's part in what a minor must not be part of can be in places that Kit's own log says nothing about.</summary>
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task NothingForAdultsStaysWithOthersWhereverItStopped(bool known)
		{
			CardParts kit = new CardParts(), young = new CardParts { Minor = true };
			foreach (CardParts parts in new[] { kit, young })
				parts.AddLabel("name", "Kit");
			young.Minors.Add("rw-kit");
			Task<Sent> SendKit(CardParts parts, LogEvents log, Existing existing = Existing.Update) =>
				Bridge.Send(sanctum.Port, parts, log, "rw-kit", "New Hope", existing);

			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				sanctum.Books.Clear();
				await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20, true)));
				await SendKit(kit, known ? Log(100, Event("b", 20, true)) : Log(100, Event("c", 30)), Existing.New);
				// An exported card that came back, and isn't linked to anyone.
				Copy("card-0", "back", persona: false);
				Export("back");
				Assert.Contains("(b)", sanctum.Cards["back"].ToJsonString());
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => SendKit(young, null)) != null;
				sanctum.FailAt = -1;
				if (failed)
					await SendKit(young, null);
				Assert.DoesNotContain("(b)", sanctum.Books.Values.Concat(sanctum.Cards.Values).Select(j => j.ToJsonString()).Aggregate(string.Concat));
				Assert.Contains("(a)", sanctum.Cards["back"].ToJsonString());
				Assert.Equal(1, (int)Link["log"]["count"]);
			}
			Assert.InRange(steps, 10, 40);
		}

		/// <summary>The log goes before the cards, so it can't have what only the next age allows.</summary>
		[Fact]
		public async Task TurningEighteenWaitsForTheCard()
		{
			CardParts young = Vera("17");
			young.Minor = true;
			await Send(young, log: Log(100, Event("a", 10)));
			await Send(Vera("18"), Existing.Update, Log(200, Event("a", 10), Event("b", 120, true)));
			Assert.Equal("18", Age("card-0"));
			Assert.DoesNotContain("(b)", sanctum.Books["book-0"].ToJsonString());
			Assert.Equal(1, (await Send(Vera("18"), Existing.Update, Log(200, Event("a", 10), Event("b", 120, true)))).Events);
		}

		/// <summary>What Sanctum does with the lorebooks of a card that is exported.</summary>
		private void Export(string id)
		{
			JsonObject data = sanctum.Cards[id]["data"].AsObject();
			// The first of them gives it all that isn't an entry.
			JsonObject all = data["character_book"] as JsonObject;
			foreach (string book in Books(id).Split(' ', StringSplitOptions.RemoveEmptyEntries))
				if (all == null)
					all = sanctum.Books[book].DeepClone().AsObject();
				else
					foreach (JsonNode entry in sanctum.Books[book]["entries"].AsArray())
						all["entries"].AsArray().Add(entry.DeepClone());
			data["character_book"] = all;
			data["extensions"]["sanctum"].AsObject().Remove("lorebooks");
		}

		private string Embedded(string id) => string.Join(' ', (sanctum.Cards[id]["data"]["character_book"]?["entries"] as JsonArray
			?? new JsonArray()).Select(e => (string)e["comment"]));

		/// <summary>Exporting a card puts the log in it, and that is what comes back.</summary>
		[Fact]
		public async Task AnImportedCardUsesTheLogInTheLibraryAgain()
		{
			await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20)));
			Copy("card-0", "back", persona: false);
			Export("back");
			Delete("card-0");
			JsonArray entries = sanctum.Cards["back"]["data"]["character_book"]["entries"].AsArray();
			entries.Add(new JsonObject { ["comment"] = "mine", ["content"] = "Written in Sanctum" });
			JsonNode a = entries.Single(e => ((string)e["comment"]).EndsWith("(a)") || ((string)e["content"]).Contains("(a)"));
			a["comment"] = "edited";
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10), Event("b", 20), Event("c", 30)));
			Assert.Equal(("back", "35", "book-0"), ((string)Link["card"], Age("back"), Books("back")));
			Assert.Equal("edited mine", Embedded("back"));
			Assert.True((bool)sanctum.Cards["back"]["data"]["character_book"]["entries"][0]["extensions"]["group_override"]);
			// Taken off by hand after that, it stays off.
			sanctum.Cards["back"]["data"]["extensions"]["sanctum"]["lorebooks"] = new JsonArray();
			await Send(Vera("36"), Existing.Update, Log(100, Event("a", 10), Event("b", 20), Event("c", 30)));
			Assert.Equal(("36", ""), (Age("back"), Books("back")));
		}

		/// <summary>A persona of it went on without it in the meantime.</summary>
		[Fact]
		public async Task AnImportedCardIsUpdatedNextToItsPersona()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			Copy("card-0", "persona");
			Copy("card-0", "variant", persona: false);
			sanctum.Cards["variant"]["data"]["name"] = "Vera (copy)";
			await Send(Vera("35"), Existing.Update);
			Copy("card-0", "back", persona: false);
			Export("back");
			Delete("card-0");
			Assert.Equal(2, (await Send(Vera("36"), Existing.Update)).Cards);
			Assert.Equal(("36", "36", "34"), (Age("persona"), Age("back"), Age("variant")));
			Assert.Equal(2, (await Send(Vera("37"), Existing.Update)).Cards);
			Assert.Equal(("37", "37", "34"), (Age("persona"), Age("back"), Age("variant")));
			Copy("back", "second");
			Assert.Equal(3, (await Send(Vera("38"), Existing.Update)).Cards);
		}

		/// <summary>The card itself was deleted for a while, and its persona went on.</summary>
		[Fact]
		public async Task AnImportedCardIsUpdatedNextToItsPersonaLaterOnToo()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			await Send(Vera("35", 2), Existing.Update);
			Copy("card-0", "persona");
			await Send(Vera("36", 3), Existing.Update);
			Copy("card-0", "file", persona: false);
			Export("file");
			JsonObject file = sanctum.Cards["file"];
			file["data"]["nickname"] = "Vee";
			Delete("file");
			Delete("card-0");
			await Send(Vera("37", 4), Existing.Update);
			await Send(Vera("38", 5), Existing.Update);
			Assert.Equal("personas", (string)Link["kind"]);

			sanctum.Cards["back"] = file;
			sanctum.Pictures["back"] = FakeSanctum.Png(3);
			Sent sent = await Send(Vera("39", 6), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal((2, 1, false), (sent.Cards, sent.Events, sent.Beside));
			Assert.Equal(("39", "39"), (Age("persona"), Age("back")));
			Assert.Equal("Vee", (string)sanctum.Cards["back"]["data"]["nickname"]);
			Assert.Equal(("book-0", ""), (Books("back"), Embedded("back")));
			Assert.Equal(FakeSanctum.Png(6), sanctum.Pictures["back"]);
			Assert.Equal(("back", "characters"), ((string)Link["card"], (string)Link["kind"]));
			Assert.Null(Link["was"]);
			Assert.Null(sanctum.Storage["marks:card-0"]);
		}

		/// <summary>A duplicate only has a link to the log, so it never was in a file.</summary>
		[Fact]
		public async Task ADuplicateWithTheSameNameIsNoImportedCard()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			Copy("card-0", "persona");
			await Send(Vera("35"), Existing.Update);
			Copy("card-0", "variant", persona: false);
			Delete("card-0");
			Assert.Equal(1, (await Send(Vera("36", 2), Existing.Update)).Cards);
			Assert.Equal(("36", "35"), (Age("persona"), Age("variant")));
			Assert.Equal(FakeSanctum.Png(1), sanctum.Pictures["variant"]);

			// The one that was in a file is next to it.
			Copy("variant", "back", persona: false);
			Export("back");
			Assert.Equal(2, (await Send(Vera("37"), Existing.Update)).Cards);
			Assert.Equal(("37", "37", "35"), (Age("persona"), Age("back"), Age("variant")));
		}

		/// <summary>What someone does with the log in the card counts, although the library has it too.</summary>
		[Fact]
		public async Task WhatWasDeletedInAnImportedCardStaysAway()
		{
			LogEvents All(params LogEvent[] more) => Log(100, new[] { Event("a", 10), Event("b", 20), Event("c", 30), Event("d", 40) }
				.Concat(more).ToArray());
			await Send(Vera(), log: All());
			JsonArray library = sanctum.Books["book-0"]["entries"].AsArray();
			JsonNode In(JsonNode book, string id) => book["entries"].AsArray().SingleOrDefault(e => ((string)e["content"]).Contains("(" + id + ")"));
			// Edited in the library, before the export.
			In(sanctum.Books["book-0"], "d")["comment"] = "first";
			Export("card-0");
			JsonNode own = sanctum.Cards["card-0"]["data"]["character_book"];
			own["entries"].AsArray().Remove(In(own, "a"));
			DeleteFrom(own, "today");
			In(own, "b")["enabled"] = false;

			await Send(Vera("35"), Existing.Update, All(Event("e", 50)));
			Assert.Equal(("book-0", ""), (Books("card-0"), Embedded("card-0")));
			void Check()
			{
				JsonNode book = sanctum.Books["book-0"];
				Assert.Null(In(book, "a"));
				Assert.Null(EntryOf(book, "today"));
				Assert.False((bool)In(book, "b")["enabled"]);
				Assert.True((bool)In(book, "c")["enabled"]);
				Assert.Equal("first", (string)In(book, "d")["comment"]);
			}
			Check();
			Assert.NotNull(In(sanctum.Books["book-0"], "e"));
			await Send(Vera("36"), Existing.Update, All(Event("e", 50), Event("f", 60)));
			Check();
			Assert.Equal(4, (int)Link["log"]["count"] - 1);
		}

		/// <summary>The library's log can only take the place of what it has.</summary>
		[Fact]
		public async Task AnImportedCardKeepsWhatTheLibraryDoesNotHave()
		{
			await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20)));
			CardParts kit = new CardParts();
			kit.AddLabel("name", "Kit");
			await Bridge.Send(sanctum.Port, kit, Log(100, Event("b", 20), Event("k", 30)), "rw-kit", "New Hope", Existing.New);
			// Kit's log on Vera's card, too. Then the card comes back.
			sanctum.Cards["card-0"]["data"]["extensions"]["sanctum"]["lorebooks"] = new JsonArray("book-0", "book-1");
			Export("card-0");
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal("book-0", Books("card-0"));
			Assert.Contains("(k)", Embedded("card-0") + sanctum.Cards["card-0"]["data"]["character_book"].ToJsonString());
			Assert.Single(sanctum.Cards["card-0"]["data"]["character_book"]["entries"].AsArray());

			// The lorebook is gone, and a new log starts with what the game still knows.
			await Send(Vera("35"), Existing.New, Log(100, Event("a", 10), Event("b", 20)));
			string card = (string)Link["card"], book = (string)Link["book"];
			Export(card);
			sanctum.Books.Remove(book);
			await Send(Vera("36"), Existing.Update, Log(100, Event("c", 30)));
			Link.AsObject().Remove("book");
			await Send(Vera("37"), Existing.Update, Log(100, Event("c", 30)));
			await Send(Vera("38"), Existing.Update, Log(100, Event("c", 30)));
			string own = sanctum.Cards[card]["data"]["character_book"].ToJsonString();
			Assert.Contains("(a)", own);
			Assert.Contains("(b)", own);
			Assert.Equal((string)Link["book"], Books(card));
		}

		private static JsonNode EntryOf(JsonNode book, string id) => book["entries"].AsArray()
			.SingleOrDefault(e => (string)e["extensions"]?["sanctum_bridge"]?["event"] == id);

		private static void DeleteFrom(JsonNode book, string id) => book["entries"].AsArray().Remove(EntryOf(book, id));

		/// <summary>The card is exported, deleted and imported.</summary>
		/// <returns>The log in it.</returns>
		private JsonNode BringBack(string id = "card-0", string to = "back")
		{
			Copy(id, to, persona: false);
			Export(to);
			Delete(id);
			return sanctum.Cards[to]["data"]["character_book"];
		}

		/// <summary>
		/// The reader's own lorebook goes first in a file, and then nothing is left of the log's but its
		/// entries. The same goes for an edited entry that stayed on the card the last time.
		/// </summary>
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task WhatWasDeletedNextToALorebookOfTheirOwnStaysAway(bool twice)
		{
			LogEvents log = Log(100, Event("a", 10), Event("b", 20), Event("c", 30));
			await Send(Vera(), log: log);
			JsonNode own;
			if (twice)
			{
				EntryOf(BringBack(), "c")["comment"] = "edited";
				await Send(Vera("35"), Existing.Update, log);
				Assert.Equal("edited", Embedded("back"));
				own = BringBack("back", "again");
			}
			else
			{
				sanctum.Cards["card-0"]["data"]["character_book"] = new JsonObject
				{
					["entries"] = new JsonArray(new JsonObject { ["comment"] = "mine", ["content"] = "Written in Sanctum" })
				};
				own = BringBack(to: "again");
			}
			DeleteFrom(own, "a");
			for (int i = 0; i < 2; i++)
			{
				await Send(Vera("36"), Existing.Update, log);
				Assert.Equal(("book-0", twice ? "edited" : "mine"), (Books("again"), Embedded("again")));
				Assert.Null(EntryOf(sanctum.Books["book-0"], "a"));
				Assert.NotNull(EntryOf(sanctum.Books["book-0"], "b"));
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task WhatWasEditedAndSwitchedInAnImportedCardIsThatWay(bool before)
		{
			LogEvents log = Log(100, Event("a", 10), Event("b", 20));
			await Send(Vera(), log: log);
			if (before)
				EntryOf(sanctum.Books["book-0"], "a")["comment"] = "edited";
			JsonNode a = EntryOf(BringBack(), "a");
			a["comment"] = "edited";
			a["enabled"] = false;
			await Send(Vera("35"), Existing.Update, log);
			Assert.False((bool)EntryOf(sanctum.Books["book-0"], "a")["enabled"]);
			Assert.Equal(before ? "" : "edited", Embedded("back"));
		}

		/// <summary>A file can be older than what was done in the library.</summary>
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task AnOldFileSwitchesNothingBack(bool on)
		{
			LogEvents log = Log(100, Event("a", 10), Event("b", 20));
			await Send(Vera(), log: log);
			JsonNode a = EntryOf(sanctum.Books["book-0"], "a");
			if (on)
				a["enabled"] = false;
			else
				a["comment"] = "edited";
			Copy("card-0", "back", persona: false);
			Export("back");
			Delete("card-0");
			a["comment"] = "edited";
			a["enabled"] = on;
			await Send(Vera("35"), Existing.Update, log);
			Assert.Equal(("book-0", "35"), (Books("back"), Age("back")));
			Assert.Equal(("edited", on), ((string)EntryOf(sanctum.Books["book-0"], "a")["comment"],
				(bool)EntryOf(sanctum.Books["book-0"], "a")["enabled"]));
		}

		/// <summary>Someone new has done little yet, and nothing in the card may be as it was.</summary>
		[Theory]
		[InlineData("off")]
		[InlineData("edited")]
		[InlineData("deleted")]
		public async Task AnImportedCardWithAShortLogUsesTheLibraryAgain(string how)
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			Copy("card-0", "persona");
			await Send(Vera("35"), Existing.Update);
			JsonNode own = BringBack();
			if (how == "off")
				EntryOf(own, "a")["enabled"] = false;
			else if (how == "edited")
				EntryOf(own, "a")["comment"] = "edited";
			else
				DeleteFrom(own, "a");
			Assert.Equal(2, (await Send(Vera("36"), Existing.Update, Log(200, Event("a", 10), Event("b", 120)))).Cards);
			Assert.Equal(("book-0", how == "edited" ? how : ""), (Books("back"), Embedded("back")));
			Assert.NotNull(EntryOf(sanctum.Books["book-0"], "b"));
			Assert.Equal(how == "deleted", EntryOf(sanctum.Books["book-0"], "a") == null);
		}

		/// <summary>The file is from before the player went back to an earlier save.</summary>
		[Fact]
		public async Task WhatNeverHappenedLeavesAnImportedCardToo()
		{
			await Send(Vera(), log: Log(100000, Event("a", 10), Event("x", 90000)));
			Copy("card-0", "back", persona: false);
			Export("back");
			await Send(Vera(), Existing.Update, Log(50000, Event("a", 10)));
			Assert.Null(EntryOf(sanctum.Books["book-0"], "x"));
			Delete("card-0");
			await Send(Vera("35"), Existing.Update, Log(60000, Event("a", 10)));
			Assert.Equal(("35", "book-0", ""), (Age("back"), Books("back"), Embedded("back")));
			// It did, in the later save.
			await Send(Vera("36"), Existing.Update, Log(100000, Event("a", 10), Event("x", 90000)));
			Assert.NotNull(EntryOf(sanctum.Books["book-0"], "x"));
			Assert.Equal("", (string)sanctum.Books["book-0"]["extensions"]["sanctum_bridge"]["undone"]);
		}

		[Fact]
		public async Task ANewLogLeavesOutWhatWasDeletedInAnImportedCard()
		{
			LogEvents log = Log(100, Event("a", 10), Event("b", 20), Event("c", 30));
			await Send(Vera(), log: log);
			JsonNode own = BringBack();
			sanctum.Books.Clear();
			DeleteFrom(own, "a");
			EntryOf(own, "b")["comment"] = "edited";
			await Send(Vera("35"), Existing.Update, log);
			Assert.Empty(sanctum.Books);
			// "Start a new log" on the plugin's page.
			Link.AsObject().Remove("book");
			await Send(Vera("36"), Existing.Update, log);
			string book = (string)Link["book"];
			Assert.Equal((book, "edited"), (Books("back"), Embedded("back")));
			Assert.True((bool)EntryOf(sanctum.Cards["back"]["data"]["character_book"], "b")["extensions"]["group_override"]);
			Assert.Null(EntryOf(sanctum.Books[book], "a"));
		}

		/// <summary>There is nothing in it to know it by, but it still has the name.</summary>
		[Fact]
		public async Task AnImportedCardWithoutALogGoesBeforeADuplicate()
		{
			await Send(Vera());
			Copy("card-0", "variant", persona: false);
			sanctum.Cards["variant"]["data"]["name"] = "Vera (copy)";
			BringBack();
			Assert.Equal("Vera", (await Send(Vera("35"))).Name);
			await Send(Vera("35"), Existing.Update);
			Assert.Equal(("35", "34"), (Age("back"), Age("variant")));
		}

		/// <summary>The editor shows an imported card without a lorebook, so that is easily done.</summary>
		[Fact]
		public async Task AnImportedCardThatWasLinkedByHandHasTheLogOnce()
		{
			await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20)));
			Export("card-0");
			sanctum.Cards["card-0"]["data"]["extensions"]["sanctum"]["lorebooks"] = new JsonArray("mine", "book-0");
			await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal(("mine book-0", ""), (Books("card-0"), Embedded("card-0")));
		}

		/// <summary>A file has the picture, but not the images beside it.</summary>
		[Fact]
		public async Task APictureChosenInSanctumStaysOnAnImportedCard()
		{
			await Send(Vera(picture: 1), log: Log(100, Event("a", 10)));
			await Send(Vera(picture: 2), Existing.Update);
			sanctum.Pictures["card-0"] = FakeSanctum.Png(1);
			Assert.True((await Send(Vera(picture: 3), Existing.Update)).Beside);
			Copy("card-0", "back", persona: false);
			Export("back");
			sanctum.Cards["back"]["data"].AsObject().Remove("assets");
			Delete("card-0");
			Sent sent = await Send(Vera(picture: 4), Existing.Update);
			Assert.Equal((1, "back"), (sent.Cards, (string)Link["card"]));
			Assert.Equal(FakeSanctum.Png(1), sanctum.Pictures["back"]);
			Assert.Equal(new[] { "picture" }, sent.Kept);
		}

		[Fact]
		public async Task AnImportedCardKeepsTheLogInItWhenTheOtherIsGone()
		{
			await Send(Vera(), log: Log(100, Event("a", 10), Event("b", 20, true)));
			Export("card-0");
			sanctum.Books.Clear();
			await Send(Vera(), Existing.Update, Log(100, Event("a", 10), Event("b", 20, true)));
			Assert.Contains("(b)", sanctum.Cards["card-0"].ToJsonString());
			Assert.Equal("", Books("card-0"));
			sanctum.Cards["card-0"]["data"]["extensions"]["sanctum"]["fields"]["age"] = "16";
			await Send(Vera(), Existing.Update);
			Assert.DoesNotContain("(b)", sanctum.Cards["card-0"].ToJsonString());
			Assert.Contains("(a)", sanctum.Cards["card-0"].ToJsonString());
		}

		[Fact]
		public async Task ACardFromAWhileAgoGetsTheNewPortrait()
		{
			await Send(Vera());
			Copy("card-0", "back", persona: false);
			await Send(Vera(picture: 2), Existing.Update);
			await Send(Vera(picture: 3), Existing.Update);
			Delete("card-0");
			Assert.False((await Send(Vera(picture: 4), Existing.Update)).Beside);
			Assert.Equal(FakeSanctum.Png(4), sanctum.Pictures["back"]);
			// An older one that someone puts there after that is their choice.
			sanctum.Pictures["back"] = FakeSanctum.Png(2);
			Assert.True((await Send(Vera(picture: 5), Existing.Update)).Beside);
			Assert.Equal(FakeSanctum.Png(2), sanctum.Pictures["back"]);
		}

		/// <summary>Until the first update, only the name says which of them was made with "Duplicate".</summary>
		[Fact]
		public async Task ADuplicateWithANameOfItsOwnIsTheReaders()
		{
			void Name(string id, string name) => sanctum.Cards[id]["data"]["name"] = name;
			await Send(Vera());
			Copy("card-0", "persona");
			Copy("persona", "evil");
			Name("evil", "Evil Vera");
			Assert.Equal(2, (await Send(Vera("35"), Existing.Update)).Cards);
			Assert.Equal(2, (await Send(Vera("36"), Existing.Update)).Cards);
			Assert.Equal(("36", "34"), (Age("persona"), Age("evil")));

			// A persona made from a duplicate.
			Delete("persona");
			Delete("evil");
			await Send(Vera("36"), Existing.Update);
			Copy("card-0", "variant", persona: false);
			Name("variant", "Evil Vera");
			Copy("variant", "evil");
			Assert.Equal(1, (await Send(Vera("37"), Existing.Update)).Cards);
			Assert.Equal(("36", "36"), (Age("variant"), Age("evil")));
			// One that only got another name is still the pawn's, and stays that.
			Copy("card-0", "me");
			Name("me", "Me");
			Delete("evil");
			Assert.Equal(2, (await Send(Vera("38"), Existing.Update)).Cards);
			Name("me", "Myself");
			Assert.Equal(2, (await Send(Vera("39"), Existing.Update)).Cards);
			Assert.Equal(("39", "Myself"), (Age("me"), (string)sanctum.Cards["me"]["data"]["name"]));
		}

		[Fact]
		public async Task APersonaOfADuplicateThatTookOverIsUpdated()
		{
			await Send(Vera());
			Copy("card-0", "variant", persona: false);
			sanctum.Cards["variant"]["data"]["name"] = "Vera (copy)";
			Delete("card-0");
			await Send(Vera("35"), Existing.Update);
			Copy("variant", "persona");
			Assert.Equal(2, (await Send(Vera("36"), Existing.Update)).Cards);
			Assert.Equal(("36", "36"), (Age("variant"), Age("persona")));
		}

		/// <summary>
		/// The bridge reads all links and writes them right after. In between is the one moment that
		/// it can't see what the page does.
		/// </summary>
		private static bool IsBetween(string body) => body.Contains("storage.set") && body.Contains("\"key\":\"sent\"");

		/// <summary>What the reader does on the plugin's page while the game is busy counts.</summary>
		[Fact]
		public async Task UnlinkingDuringAnUpdateIsNotUndone()
		{
			int at = 0;
			for (int steps = 1; steps > 0; at++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				sanctum.Books.Clear();
				await Send(Vera(), log: Log(100, Event("a", 10)));
				steps = at;
				sanctum.Meanwhile = body =>
				{
					if (steps < 0 || steps-- > 0)
						return;
					if (IsBetween(body))
					{
						steps = 0;
						return;
					}
					sanctum.Storage["sent"].AsObject().Remove(Pawn);
					sanctum.Storage["marks:card-0"] = null;
				};
				await Send(Vera("35", 2), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
				sanctum.Meanwhile = null;
				if (steps >= 0)
					break;
				// Before it began, this is someone new.
				Assert.Equal(at == 0 ? "card-1" : null, (string)Link?["card"]);
				Assert.Null(sanctum.Storage["marks:card-0"]);
				steps = 1;
			}
			Assert.InRange(at, 10, 40);
		}

		[Fact]
		public async Task StartingANewLogDuringAnUpdateIsNotUndone()
		{
			await Send(Vera(), log: Log(100, Event("a", 10)));
			int steps = 8;
			sanctum.Meanwhile = body => _ = steps-- == 0 && !IsBetween(body) && Link.AsObject().Remove("book");
			await Send(Vera("35", 2), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			sanctum.Meanwhile = null;
			Assert.Null(Link["book"]);
			await Send(Vera("35", 2), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
			Assert.Equal("book-1", (string)Link["book"]);
		}

		/// <summary>The card and the log are gone, so both are made again, whatever goes wrong.</summary>
		[Fact]
		public async Task ANewCardGetsANewLogWhenTheOldOneIsGone()
		{
			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				sanctum.Books.Clear();
				await Send(Vera(), log: Log(100, Event("a", 10)));
				Delete("card-0");
				sanctum.Books.Remove("book-0");
				sanctum.Cards["another"] = sanctum.Books["another"] = new JsonObject();
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(Vera(), log: Log(100, Event("a", 10)))) != null;
				sanctum.FailAt = -1;
				await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10)));
				await Send(Vera("35"), Existing.Update, Log(100, Event("a", 10)));
				Assert.NotNull(sanctum.Books.GetValueOrDefault((string)Link["book"]));
				Assert.Equal(1, (int)Link["log"]["count"]);
			}
			Assert.InRange(steps, 10, 40);
		}

		/// <summary>One lorebook, linked to the card, wherever the first update stopped.</summary>
		[Fact]
		public async Task ALogThatStopsHalfwayIsMadeUpForLater()
		{
			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				sanctum.Books.Clear();
				await Send(Vera());
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(Vera("35", 2), Existing.Update, Log(100, Event("a", 10)))) != null;
				sanctum.FailAt = -1;
				await Send(Vera("35", 2), Existing.Update, Log(100, Event("a", 10), Event("b", 20)));
				string book = Books("card-0");
				Assert.Equal(3, sanctum.Books[book]["entries"].AsArray().Count);
				Assert.Equal(2, (int)Link["log"]["count"]);
				Assert.InRange(sanctum.Books.Count, 1, 2);
			}
			Assert.InRange(steps, 15, 40);
		}
	}
}
