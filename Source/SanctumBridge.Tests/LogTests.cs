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
				Adults = adults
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
			LogEvents back = new LogEvents();
			back.Unpack(log.Pack());
			Assert.Equal(2, back.All.Count);
			LogEvent a = back.All[1];
			Assert.Equal(("a", 10, true, false, "day 0", "Insult", "One\nand \"two\" | three", "Kit,Old Bo"),
				(a.Id, a.Tick, a.Everyday, a.Adults, a.Date, a.Label, a.Text, string.Join(',', a.Keys)));
			Assert.True(back.All[0].Adults);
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

		private static JsonObject Book(LogEvents log, bool minor = false)
		{
			JsonObject book = LogBook.New(log);
			LogBook.Update(book, log, minor);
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

			LogBook.Changes changes = LogBook.Update(book, Log(1100, events.Append(Event("new", 1050)).ToArray()), false);
			Assert.Equal((true, 1), (changes.Any, changes.Added));
			Assert.EndsWith("e19 new", Always());
			Assert.DoesNotContain("e8 ", Always());
			Assert.False(LogBook.Update(book, Log(1100, events.Append(Event("new", 1050)).ToArray()), false).Any);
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
			LogBook.Update(book, Log(50, events.Append(Event("d", 45)).ToArray()), false);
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
			Assert.Equal(1, LogBook.Update(book, Log(50, Event("a", 10, text: "News"), Event("b", 20)), false).Added);
			Assert.Equal("day 0: News", (string)Entry(book, "a")["content"]);
		}

		[Fact]
		public void AnEarlierSaveTakesBackWhatNeverHappened()
		{
			JsonObject book = Book(Log(400, Event("a", 100), Event("b", 200), Event("c", 300), Event("d", 350)));
			Entry(book, "c")["content"] = "Mine";
			LogBook.Update(book, Log(250, Event("a", 100), Event("e", 240)), false);
			Assert.Equal("today a c e", Ids(book));

			// From before the mod kept a log, or so long ago that it isn't kept any more.
			LogEvents late = Log(1000, Event("f", 900));
			(late.Since, late.LostOther) = (100, 240);
			LogBook.Update(book, late, false);
			Assert.Equal("today a c e f", Ids(book));
			Assert.False((bool)Entry(book, "a")["constant"]);
		}

		[Fact]
		public void NothingForAdultsWhenSomeoneIsAMinor()
		{
			LogEvent[] events = { Event("a", 10), Event("b", 20, adults: true) };
			Assert.Null(Entry(Book(Log(30, events), true), "b"));
			JsonObject book = Book(Log(30, events));
			Assert.NotNull(Entry(book, "b"));
			Entry(book, "b")["content"] = "Mine";
			Assert.True(LogBook.Update(book, null, true).Any);
			Assert.Equal("today a", Ids(book));
			Assert.False(LogBook.Update(book, Log(30, events), true).Any && Entry(book, "b") != null);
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
				LogBook.Update(book, log, false);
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

		/// <summary>"Create persona" in Sanctum: a copy with everything on it.</summary>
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

			// Then only the persona is left, and later it is a character again.
			Delete("card-0");
			sent = await Send(Vera("37", 3));
			Assert.Equal(Outcome.Exists, sent.Outcome);
			sent = await Send(Vera("37", 3), Existing.Update);
			Assert.Equal((Outcome.Updated, "37"), (sent.Outcome, Age("vera-persona")));
			Assert.Equal(("vera-persona", "personas"), ((string)Link["card"], (string)Link["kind"]));
			Assert.Null(sanctum.Storage["marks:card-0"]);
			Delete("vera-copy");
			Copy("vera-persona", "vera-again", persona: false);
			Delete("vera-persona");
			await Send(Vera("38", 3), Existing.Update);
			Assert.Equal(("38", "characters"), (Age("vera-again"), (string)Link["kind"]));
			Assert.Single(sanctum.Cards);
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
