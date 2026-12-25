using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace SanctumBridge.Tests
{
	public class CardPartsTests
	{
		private static CardParts Vera(string age = "34", string childhood = "Vat-grown medic.", double medicine = 12)
		{
			CardParts parts = new CardParts();
			parts.AddLabel("name", "Vera Okonkwo");
			parts.AddLabel("nickname", "Doc");
			parts.AddField("age", age);
			parts.AddPronouns("she", "her", "her");
			parts.AddCustom("childhood", "Childhood", childhood);
			parts.AddCustom("medicine_skill", "Medicine skill", medicine);
			parts.AddCustom("genes", "Genes", "Red hair, {{user}}");
			parts.AddCustom("records_misc", "Records: Misc", "Cells {mined}: 46\r\nKills: 5");
			parts.AddText("creator_notes", "From {{char::age}}");
			parts.AddTag("game", "RimWorld");
			parts.AddStory("{{ original }} {# {{char::age}} #}\r\n{{ '\\n' }}");
			return parts;
		}

		/// <summary>The card as it comes back from Sanctum: the same JSON, read again.</summary>
		private static JsonObject Stored(JsonObject card) => JsonNode.Parse(card.ToJsonString()).AsObject();

		private static JsonObject Sanctum(JsonObject card) => card["data"]["extensions"]["sanctum"].AsObject();

		private static JsonObject Custom(JsonObject card, string key) => Sanctum(card)["custom_fields"].AsArray()
			.Select(f => f.AsObject()).SingleOrDefault(f => (string)f["key"] == key);

		private static string Story(JsonObject card) => (string)Sanctum(card)["story_template"];

		[Fact]
		public void MakesACard()
		{
			JsonObject card = Stored(Vera().ToCard());
			Assert.Equal("chara_card_v3", (string)card["spec"]);
			Assert.Equal("Vera Okonkwo", (string)card["data"]["name"]);
			Assert.Equal("From char::age", (string)card["data"]["creator_notes"]);
			Assert.Equal("34", Age(card));
			Assert.Equal("float", (string)Custom(card, "medicine_skill")["type"]);
			Assert.Equal(12, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("string", (string)Custom(card, "genes")["type"]);
			Assert.Equal("Red hair, user", (string)Custom(card, "genes")["value"]);
			Assert.Equal("Cells mined: 46\nKills: 5", (string)Custom(card, "records_misc")["value"]);
			Assert.Equal("{{ original }} {# {{char::age}} #}\n{{ '\\n' }}", Story(card));
			Assert.Null(card["data"]["description"]);
			Assert.Null(card["data"]["personality"]);
		}

		[Fact]
		public void LeavesOutWhatIsEmpty()
		{
			CardParts parts = new CardParts();
			parts.AddField("height", "  ");
			parts.AddCustom("a", "A", "\u0001");
			parts.AddCustom("b", "B", "{}");
			parts.AddCustom("c", "C", double.NaN);
			Assert.Empty(parts.History().Parts);
			Assert.Equal("", parts.Name);
		}

		/// <summary>The template holds nothing from the game, and doesn't look like it uses a field.</summary>
		[Fact]
		public void TheRealTemplateGoesOutAsItIs()
		{
			CardParts parts = Vera();
			parts.AddStory(CardStory.Template);
			Assert.Equal(CardStory.Template, Story(Stored(parts.ToCard())));
			Assert.DoesNotContain("\t", CardStory.Template);
			Assert.DoesNotMatch(@"::\s*\w", CardStory.Template);
		}

		/// <summary>What was sent, as the plugin's storage gives it back.</summary>
		private static CardHistory Sent(CardHistory history) =>
			CardHistory.From(JsonNode.Parse(history.ToJson().ToJsonString()));

		private static string Age(JsonObject card) => (string)Sanctum(card)["fields"]["age"];

		private static CardParts With(CardParts parts, string key, string value)
		{
			parts.AddCustom(key, char.ToUpperInvariant(key[0]) + key.Substring(1).Replace('_', ' '), value);
			return parts;
		}

		[Fact]
		public void NothingNewChangesNothing()
		{
			JsonObject card = Stored(Vera().ToCard()), before = Stored(card);
			CardHistory history = Sent(Vera().History());
			string was = history.ToJson().ToJsonString();
			CardParts.Changes changes = Vera().Update(card, history);
			Assert.False(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal(before.ToJsonString(), card.ToJsonString());
			Assert.Equal(was, history.ToJson().ToJsonString());
		}

		[Fact]
		public void BringsNewsIn()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			CardParts next = Vera(age: "35", medicine: 13.5);
			next.AddCustom("colony_title", "Colony title", "Surgeon");
			CardParts.Changes changes = next.Update(card, history);
			Assert.True(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Equal(13.5, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("Colony title", (string)Custom(card, "colony_title")["title"]);
			Assert.Equal(2, (int)card["data"]["extensions"]["sanctum_bridge"]["revision"]);
			Assert.False(next.Update(Stored(card), Sent(history)).Any);
		}

		/// <summary>An editor that was open all along saves what it had, over newer values.</summary>
		[Fact]
		public void OldNewsIsNotAnEdit()
		{
			JsonObject card = Stored(With(Vera(), "quests", "Escort").ToCard()), old = Stored(card);
			CardHistory history = Sent(With(Vera(), "quests", "Escort").History());
			With(Vera(age: "35"), "royal_titles", "Knight").Update(card, history);
			Assert.Null(Custom(card, "quests"));
			Assert.Equal("Knight", (string)Custom(card, "royal_titles")["value"]);

			// Someone also wrote something in that editor, by chance what the game sent meanwhile.
			card = old;
			card["data"]["nickname"] = "Vee";
			Custom(card, "childhood")["value"] = "News.";
			CardParts.Changes changes = With(Vera(age: "35", childhood: "News."), "royal_titles", "Knight").Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Null(Custom(card, "quests"));
			Assert.Equal("Knight", (string)Custom(card, "royal_titles")["value"]);
			Assert.Equal("Vee", (string)card["data"]["nickname"]);
			changes = With(Vera(age: "36", childhood: "More news."), "royal_titles", "Knight").Update(card, history);
			Assert.Equal(new[] { "custom.childhood" }, changes.Kept);
			Assert.Equal("36", Age(card));
			Assert.Equal("News.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Vee", (string)card["data"]["nickname"]);
		}

		[Fact]
		public void OldValuesPutBackByHandAreEdits()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Vera(age: "35").Update(card, history);
			Sanctum(card)["fields"]["age"] = "34";
			CardParts.Changes changes = Vera(age: "35", medicine: 13).Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("34", Age(card));
			changes = Vera(age: "36").Update(card, history);
			Assert.Equal(new[] { "field.age" }, changes.Kept);
			Assert.Equal("34", Age(card));
		}

		[Fact]
		public void AnEditStaysOneWhenTheGameGetsThereToo()
		{
			JsonObject card = Stored(Vera(medicine: 8).ToCard());
			CardHistory history = Sent(Vera(medicine: 8).History());
			Custom(card, "medicine_skill")["value"] = 10.0;
			for (int level = 9; level < 13; level++)
			{
				CardParts.Changes changes = Vera(age: level.ToString(), medicine: level).Update(card, history);
				Assert.Equal(level == 10 ? Array.Empty<string>() : new[] { "custom.medicine_skill" }, changes.Kept);
				Assert.Equal(10, (double)Custom(card, "medicine_skill")["value"]);
				Assert.Equal(level.ToString(), Age(card));
			}
		}

		[Fact]
		public void ACardThatWasNeverSavedStillGetsTheNews()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Assert.True(Vera(age: "35").Update(Stored(card), history).Any);
			Assert.Empty(Vera(age: "36").Update(card, history).Kept);
			Assert.Equal("36", Age(card));
		}

		/// <summary>An editor that is so far behind that what it started with is forgotten.</summary>
		[Fact]
		public void AVeryOldEditorKeepsWhatWasDeletedInIt()
		{
			JsonObject card = Stored(Vera().ToCard()), old = Stored(card);
			CardHistory history = Sent(Vera().History());
			for (int n = 0; n < 12; n++)
				Vera(age: "4" + n, childhood: "Story " + n).Update(card, history);
			Sanctum(old)["custom_fields"].AsArray().Remove(Custom(old, "childhood"));
			for (int n = 0; n < 2; n++)
			{
				CardParts.Changes changes = Vera(age: "5" + n, childhood: "New story " + n, medicine: 13 + n).Update(old, history);
				Assert.Equal(new[] { "field.age", "custom.childhood" }, changes.Kept);
				Assert.Null(Custom(old, "childhood"));
				Assert.Equal(13 + n, (double)Custom(old, "medicine_skill")["value"]);
			}
		}

		[Fact]
		public void ACardWithoutANumberIsTakenAsTheLastOneSent()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Vera(age: "35").Update(card, history);
			Vera(age: "36").Update(card, history);
			card["data"]["extensions"].AsObject().Remove("sanctum_bridge");
			Assert.Empty(Vera(age: "37").Update(card, history).Kept);
			Assert.Equal("37", Age(card));
		}

		[Fact]
		public void TheHistoryStaysShort()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			for (int age = 35; age < 70; age++)
				Assert.Empty(Vera(age: age.ToString()).Update(card, history).Kept);
			JsonNode marks = history.ToJson()["parts"];
			Assert.Equal(8, ((string)marks["field.age"]).Split(' ').Length);
			Assert.Single(((string)marks["name"]).Split(' '));
		}

		[Fact]
		public void KeepsWhatWasEditedInSanctum()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Custom(card, "childhood")["value"] = "My own story.";
			Custom(card, "childhood")["title"] = "Early years";
			card["data"]["scenario"] = "A field hospital.";
			Sanctum(card)["look"] = new JsonObject { ["accent"] = "#ff0000" };
			card["data"]["extensions"]["other_app"] = new JsonObject { ["x"] = 1 };

			// The game has no news for it: nothing to tell.
			CardParts.Changes changes = Vera(age: "35").Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));

			changes = Vera(age: "36", childhood: "News.").Update(card, history);
			Assert.Equal(new[] { "custom.childhood" }, changes.Kept);
			Assert.Equal("My own story.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
			Assert.Equal("A field hospital.", (string)card["data"]["scenario"]);
			Assert.Equal("#ff0000", (string)Sanctum(card)["look"]["accent"]);
			Assert.Equal(1, (int)card["data"]["extensions"]["other_app"]["x"]);

			// Written back by hand to what was sent: it's the game's again.
			Custom(card, "childhood")["value"] = "Vat-grown medic.";
			changes = Vera(age: "36", childhood: "News.").Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("News.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
		}

		[Fact]
		public void KeepsWhatWasDeletedInSanctumAway()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Sanctum(card)["custom_fields"].AsArray().Remove(Custom(card, "genes"));
			Assert.False(Vera().Update(card, history).Any);

			// Not in the game for a while either, and then back.
			CardParts without = new CardParts();
			without.AddLabel("name", "Vera Okonkwo");
			Assert.Empty(without.Update(card, history).Kept);
			Assert.Null(Custom(card, "genes"));
			Assert.Empty(Vera(age: "35").Update(card, history).Kept);
			Assert.Null(Custom(card, "genes"));
			Assert.Equal("35", Age(card));
		}

		[Fact]
		public void TakesOffWhatTheGameNoLongerHas()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			Custom(card, "childhood")["title"] = "Early years";
			// Without the field, a macro that points at it would show up in chats as it's written.
			card["data"]["description"] = "{{ char :: Medicine_Skill | upper }}, char::genes";
			CardParts next = new CardParts();
			next.AddLabel("name", "Vera Okonkwo");
			CardParts.Changes changes = next.Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("", (string)card["data"]["nickname"]);
			Assert.Equal("", Age(card));
			Assert.Equal("", Story(card));
			Assert.Equal(new[] { "childhood", "medicine_skill" },
				Sanctum(card)["custom_fields"].AsArray().Select(f => (string)f["key"]));
			Assert.Equal("", (string)Custom(card, "childhood")["value"]);
			Assert.Null(Custom(card, "medicine_skill")["value"]);
			// An empty field that you make yourself is yours.
			Sanctum(card)["custom_fields"].AsArray().Add(new JsonObject { ["title"] = "Genes", ["key"] = "genes", ["type"] = "string", ["value"] = "" });
			Assert.False(next.Update(card, history).Any);
			Assert.NotNull(Custom(card, "genes"));

			// And back.
			Assert.Empty(Vera(age: "35").Update(card, history).Kept);
			Assert.Equal("Vat-grown medic.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
			Assert.Equal(12, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("Cells mined: 46\nKills: 5", (string)Custom(card, "records_misc")["value"]);
			Assert.Equal("Red hair, user", (string)Custom(card, "genes")["value"]);
			Assert.NotEqual("", Story(card));
		}

		[Fact]
		public void ATemplateOfYourOwnStays()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			foreach (string own in new[] { "", "{{ original }} Mine." })
			{
				Sanctum(card)["story_template"] = own;
				Assert.Empty(Vera(age: "35" + own.Length).Update(card, history).Kept);
				Assert.Equal(own, Story(card));
			}
		}

		/// <summary>
		/// Version 0.3 said many things twice, had lists and objects, and listed it all in the
		/// description. The card is one that it made.
		/// </summary>
		private static (JsonObject Card, CardHistory History) FromOldVersion()
		{
			using Stream file = typeof(CardPartsTests).Assembly.GetManifestResourceStream("0.3.0.json");
			JsonNode old = JsonNode.Parse(file);
			return (Stored(old["card"].AsObject()), CardHistory.From(old["history"]));
		}

		private static CardParts NewVersion()
		{
			CardParts parts = Vera();
			parts.AddField("race", "Human");
			parts.AddCustom("kind", "Kind", "Archer chief");
			parts.AddCustom("faction", "Faction", "New Hope");
			parts.AddCustom("other_factions", "Other factions", "Shattered Empire: home faction");
			parts.AddCustom("unwaveringly_loyal", "Unwaveringly loyal", "Shattered Empire");
			parts.AddCustom("passions", "Passions", "Medicine: Burning passion\nPlants: Interested");
			parts.AddCustom("lovin_vagina", "Vagina", "13 cm");
			parts.AddCustom("lovin_lovers", "Lovers", 3);
			return parts;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearsUpCardsFromTheOldVersion(bool incomplete)
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			JsonObject before = Stored(card);
			// Sanctum also keeps the texts where apps for older cards look for them.
			card["description"] = (string)card["data"]["description"];
			CardParts next = NewVersion();
			next.Incomplete = incomplete;
			CardParts.Changes changes = next.Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("", (string)card["data"]["description"]);
			Assert.Equal("", (string)card["data"]["personality"]);
			Assert.Equal("", (string)Sanctum(card)["fields"]["temperament"]);
			Assert.Empty(Sanctum(card)["fields"]["likes"].AsArray());
			Assert.Equal("Human", (string)Sanctum(card)["fields"]["race"]);
			Assert.NotEqual("", Story(card));
			// What a baseliner is may only be missing because it couldn't be read.
			Assert.Equal(incomplete, Custom(card, "xenotype") != null);
			Assert.False(next.Update(card, Sent(history)).Any);
			NewVersion().Update(card, history);
			Assert.Equal(new[]
			{
				"Kind = Archer chief", "Faction = New Hope", "Other factions = Shattered Empire: home faction",
				"Unwaveringly loyal = Shattered Empire", "Childhood = Vat-grown medic.", "Medicine skill = 12",
				"Passions = Medicine: Burning passion\nPlants: Interested", "Genes = Red hair, user",
				"Records: Misc = Cells mined: 46\nKills: 5", "Vagina = 13 cm", "Lovers = 3"
			}, Sanctum(card)["custom_fields"].AsArray().Select(f => f["title"] + " = " + f["value"]));
			Assert.All(Sanctum(card)["custom_fields"].AsArray(), f => Assert.Contains((string)f["type"], new[] { "string", "float" }));

			// An editor that was open since before puts the old card back.
			Assert.Empty(NewVersion().Update(before, history).Kept);
			Assert.Equal(card["data"]["extensions"]["sanctum"].ToJsonString(), before["data"]["extensions"]["sanctum"].ToJsonString());
			Assert.Equal("", (string)before["data"]["description"]);
		}

		[Fact]
		public void WhatYouWroteOnAnOldCardStays()
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			card["data"]["description"] += "\nAlso: {{char::kind}}, {{ CHAR::Lovin_Vaginal_Depth | upper }}, {{char::likes}}, {{char::lovin_romantic_traits}}";
			string mine = ((string)card["data"]["description"]).Replace("Lovin_Vaginal_Depth", "lovin_vagina");
			Custom(card, "passions")["value"] = new JsonArray("Medicine");
			Custom(card, "lovin_lovers")["title"] = "Partners";
			Custom(card, "kind")["value"] = "Captain";
			Sanctum(card)["fields"]["temperament"] = "Calm";
			for (int n = 0; n < 2; n++)
			{
				CardParts.Changes changes = NewVersion().Update(card, history);
				Assert.Equal(new[] { "custom.passions" }, changes.Kept);
				Assert.Equal(n == 0, changes.Any);
				Assert.Equal(mine, (string)card["data"]["description"]);
				Assert.Equal("", (string)card["data"]["personality"]);
				Assert.Equal("Calm", (string)Sanctum(card)["fields"]["temperament"]);
				Assert.Equal("[\"Medicine\"]", Custom(card, "passions")["value"].ToJsonString());
				Assert.Equal("Partners", (string)Custom(card, "lovin_lovers")["title"]);
				Assert.Equal("Captain", (string)Custom(card, "kind")["value"]);
				Assert.Equal("13 cm", (string)Custom(card, "lovin_vagina")["value"]);
				// Empty, so that the macro doesn't show up as it is written.
				Assert.Equal("", (string)Custom(card, "xenotype")["value"]);
				// Nothing on the card says these any more, and your text uses them.
				Assert.Equal("Beautiful", (string)Custom(card, "lovin_romantic_traits")["value"]);
				Assert.Equal(3, Sanctum(card)["fields"]["likes"].AsArray().Count);
			}
			card["data"]["description"] = "";
			Assert.True(NewVersion().Update(card, history).Any);
			Assert.Null(Custom(card, "lovin_romantic_traits"));
			Assert.Empty(Sanctum(card)["fields"]["likes"].AsArray());
		}

		[Fact]
		public void WhatYouDeletedFromAnOldCardStaysAway()
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			foreach (string key in new[] { "kind", "records_misc", "lovin_vaginal_depth" })
				Sanctum(card)["custom_fields"].AsArray().Remove(Custom(card, key));
			NewVersion().Update(card, history);
			NewVersion().Update(card, Sent(history));
			foreach (string key in new[] { "kind", "records_misc", "lovin_vaginal_depth", "lovin_vagina" })
				Assert.Null(Custom(card, key));
		}

		/// <summary>Without the bridge's template, only the old description tells the model anything.</summary>
		[Fact]
		public void AnOldCardWithATemplateOfYourOwnKeepsItsTexts()
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			string description = (string)card["data"]["description"];
			Sanctum(card)["story_template"] = "{{ description }}";
			Assert.Equal(new[] { "story_template" }, NewVersion().Update(card, history).Kept);
			Assert.Equal("{{ description }}", Story(card));
			Assert.Equal(description, (string)card["data"]["description"]);
			Assert.Equal("{{char::traits}}", (string)card["data"]["personality"]);

			Sanctum(card)["story_template"] = "";
			Assert.Empty(NewVersion().Update(card, history).Kept);
			Assert.NotEqual("", Story(card));
			Assert.Equal("", (string)card["data"]["description"]);
		}

		[Theory]
		[InlineData("{{personality}}", true)]
		[InlineData("Hi. {{ char::Personality | upper }}", true)]
		[InlineData("Her personality", false)]
		public void AnOldTextThatYouUseElsewhereStays(string scenario, bool stays)
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			card["data"]["scenario"] = scenario;
			NewVersion().Update(card, history);
			Assert.Equal(stays ? "{{char::traits}}" : "", (string)card["data"]["personality"]);
			Assert.Equal("", (string)card["data"]["description"]);
		}

		/// <summary>An old title is only changed once. After that it's a title that you chose.</summary>
		[Fact]
		public void OldTitlesCanComeBack()
		{
			(JsonObject card, CardHistory history) = FromOldVersion();
			NewVersion().Update(card, history);
			Assert.Equal("Lovers", (string)Custom(card, "lovin_lovers")["title"]);
			Custom(card, "lovin_lovers")["title"] = "Different lovers";
			Assert.False(NewVersion().Update(card, history).Any);
			Assert.Equal("Different lovers", (string)Custom(card, "lovin_lovers")["title"]);
		}

		/// <summary>Version 0.2 sent stats.</summary>
		[Fact]
		public void TakesOldStatsOffTheCard()
		{
			CardParts old = With(With(Vera(), "stats_combat", "Speed: 4.6"), "stats_work", "Speed: 1");
			JsonObject card = Stored(old.ToCard());
			CardHistory history = Sent(old.History());
			Custom(card, "stats_work")["value"] = "Mine";
			Assert.Empty(Vera().Update(card, history).Kept);
			Assert.Null(Custom(card, "stats_combat"));
			Assert.Equal("Mine", (string)Custom(card, "stats_work")["value"]);
		}

		private static CardParts Grown(int lovers)
		{
			CardParts parts = Vera();
			parts.AddCustom("lovin_lovers", "Lovers", lovers);
			parts.AddCustom("lovin_attracted_to", "Attracted to", "men");
			return parts;
		}

		/// <summary>Someone who is under 18 again, whatever became of these fields in the meantime.</summary>
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TakesOffWhatACardMustNotHave(bool incomplete)
		{
			JsonObject card = Stored(Grown(3).ToCard()), before = Stored(card);
			CardHistory history = Sent(Grown(3).History());
			Custom(card, "lovin_lovers")["value"] = 9;
			card["data"]["scenario"] = "{{char::lovin_lovers}}";
			Vera().Update(card, history);
			Assert.Equal(9, (int)Custom(card, "lovin_lovers")["value"]);
			Assert.Null(Custom(card, "lovin_attracted_to"));

			CardParts young = Vera(age: "17");
			young.Minor = true;
			young.Incomplete = incomplete;
			foreach (JsonObject any in new[] { card, before })
			{
				CardParts.Changes changes = young.Update(any, history);
				Assert.True(changes.Any);
				Assert.Empty(changes.Kept);
				Assert.DoesNotContain("\"lovin_", any.ToJsonString());
				Assert.Equal("17", Age(any));
				Assert.Equal("Vat-grown medic.", (string)Custom(any, "childhood")["value"]);
				Assert.False(young.Update(any, Sent(history)).Any);
			}

			// And 18 once more.
			Assert.Empty(Grown(4).Update(card, history).Kept);
			Assert.Equal(4, (double)Custom(card, "lovin_lovers")["value"]);

			// Also without a history.
			young.Update(card, new CardHistory());
			Assert.DoesNotContain("\"lovin_", card.ToJsonString());
		}

		/// <summary>The game says 34, but an age that was written in Sanctum stays on the card.</summary>
		[Theory]
		[InlineData("15", null, true)]
		[InlineData("about 16 years", null, true)]
		[InlineData("34", "5", true)]
		[InlineData("34", "0", true)]
		[InlineData("18 months", null, true)]
		[InlineData("17,5", null, true)]
		[InlineData("{{calc::2026-2010}}", null, true)]
		[InlineData("born in 2010", null, true)]
		[InlineData(" 34.5 ", "\u0663\u0664", false)]
		[InlineData("18", "1,200", false)]
		[InlineData("", null, false)]
		public void GoesByTheAgeOnTheCard(string age, string chronological, bool minor)
		{
			CardParts first = With(Vera(), "chronological_age", "112"), next = Grown(3);
			next.AddCustom("chronological_age", "Chronological age", 113);
			foreach (CardParts sent in new[] { first, next })
			{
				JsonObject card = Stored(sent.ToCard());
				CardHistory history = Sent(sent.History());
				Sanctum(card)["fields"]["age"] = age;
				if (chronological != null)
					Custom(card, "chronological_age")["value"] = chronological;
				next.Update(card, history);
				Assert.Equal(age, Age(card));
				Assert.Equal(!minor, card.ToJsonString().Contains("\"lovin_"));
			}
		}

		[Fact]
		public void WhatWasDeletedStaysDeletedAfterBeingUnder18()
		{
			JsonObject card = Stored(Grown(3).ToCard());
			CardHistory history = Sent(Grown(3).History());
			Sanctum(card)["custom_fields"].AsArray().Remove(Custom(card, "lovin_attracted_to"));
			CardParts young = Vera(age: "17");
			young.Minor = true;
			young.Update(card, history);
			Assert.Null(Custom(card, "lovin_lovers"));
			Grown(4).Update(card, history);
			Assert.Equal(4, (double)Custom(card, "lovin_lovers")["value"]);
			Assert.Null(Custom(card, "lovin_attracted_to"));
		}

		[Fact]
		public void WhatCouldNotBeReadStaysOnTheCard()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			CardParts next = new CardParts { Incomplete = true, StandInName = true };
			next.AddLabel("name", "Human");
			next.AddField("age", "35");
			CardParts.Changes changes = next.Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Equal("Vera Okonkwo", (string)card["data"]["name"]);
			Assert.Equal("Doc", (string)card["data"]["nickname"]);
			Assert.Equal("From char::age", (string)card["data"]["creator_notes"]);
			Assert.NotEqual("", Story(card));
			Assert.Equal("Vat-grown medic.", (string)Custom(card, "childhood")["value"]);

			next.StandInName = false;
			next.AddLabel("name", "Vera Smith");
			next.Update(card, history);
			Assert.Equal("Vera Smith", (string)card["data"]["name"]);
			Assert.Empty(Vera(age: "36", childhood: "News.").Update(card, history).Kept);
			Assert.Equal("News.", (string)Custom(card, "childhood")["value"]);
		}

		[Fact]
		public void DoesNotWriteOverWhatWasThereFirst()
		{
			JsonObject card = Stored(Vera().ToCard());
			Sanctum(card)["fields"]["race"] = "My own race";
			CardParts next = Vera();
			next.AddField("race", "Human");
			CardParts.Changes changes = next.Update(card, Sent(Vera().History()));
			Assert.Equal(new[] { "field.race" }, changes.Kept);
			Assert.Equal("My own race", (string)Sanctum(card)["fields"]["race"]);
		}

		[Fact]
		public void MarksGoByTheValue()
		{
			JsonObject card = JsonNode.Parse(Vera().ToCard().ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true,
				Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
			}).Replace("12", "12.0")).AsObject();
			Assert.False(Vera().Update(card, Vera().History()).Any);
		}

		[Theory]
		[InlineData("{}")]
		[InlineData("{\"data\":5}")]
		[InlineData("{\"data\":{\"extensions\":[],\"nickname\":7}}")]
		[InlineData("{\"data\":{\"extensions\":{\"sanctum_bridge\":7,\"sanctum\":{\"fields\":[1],\"custom_fields\":[1,null,{\"key\":3}]}}}}")]
		[InlineData("{\"data\":{\"extensions\":{\"sanctum_bridge\":{\"revision\":-1e99},\"sanctum\":{\"custom_fields\":[{\"key\":\"genes\"}]}}}}")]
		public void GetsByWithOddCards(string json)
		{
			CardParts none = new CardParts();
			none.AddLabel("name", "Vera");
			foreach (CardParts parts in new[] { Vera(), none })
			{
				parts.Update(JsonNode.Parse(json).AsObject(), Vera().History());
				parts.Update(JsonNode.Parse(json).AsObject(), new CardHistory());
			}
		}

		[Theory]
		[InlineData("null")]
		[InlineData("[]")]
		[InlineData("{\"name\":\"abc\"}")]
		[InlineData("{\"revision\":2147483647,\"parts\":{\"name\":\"x\"},\"picture\":5}")]
		[InlineData("{\"revision\":\"2\",\"parts\":{\"name\":\" 1: :1 1:2:3 99999999999:a\",\"field.age\":7}}")]
		public void WithoutAHistoryEverythingOnTheCardIsKept(string json)
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = CardHistory.From(JsonNode.Parse(json));
			Assert.Equal("", history.Picture);
			CardParts.Changes changes = With(Vera(age: "35"), "quests", "Escort").Update(card, history);
			Assert.Equal(new[] { "field.age" }, changes.Kept);
			Assert.Equal("34", Age(card));
			Assert.Equal("Escort", (string)Custom(card, "quests")["value"]);
			Assert.Equal(1, history.Revision);
		}

		[Fact]
		public void PictureMarksGoByThePixels()
		{
			byte[] Chunk(string type, params byte[] data) => new byte[] { 0, 0, 0, (byte)data.Length }
				.Concat(System.Text.Encoding.ASCII.GetBytes(type)).Concat(data).Concat(new byte[4]).ToArray();
			byte[] Png(params byte[][] chunks) => new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }
				.Concat(chunks.SelectMany(c => c)).ToArray();
			string mark = CardParts.PictureMark(Png(Chunk("IHDR", 1), Chunk("IDAT", 1, 2, 3), Chunk("IEND")));
			Assert.Equal(mark, CardParts.PictureMark(Png(Chunk("IHDR", 1), Chunk("tEXt", 9), Chunk("IDAT", 1, 2, 3), Chunk("IEND"))));
			Assert.NotEqual(mark, CardParts.PictureMark(Png(Chunk("IHDR", 1), Chunk("IDAT", 1, 2, 4), Chunk("IEND"))));
			Assert.Throws<InvalidDataException>(() => CardParts.PictureMark(new byte[] { 1, 2, 3 }));
			byte[] tooLong = { 0xff, 0xff, 0xff, 0xff, 1, 1, 1, 1, 0, 0, 0, 0 };
			Assert.Throws<InvalidDataException>(() => CardParts.PictureMark(Png(tooLong)));
		}

		// ---------- tags ----------

		private static CardParts Tagged(string xenotype, string gender = "Female")
		{
			CardParts parts = Vera();
			parts.AddTag("xenotype", xenotype);
			parts.AddTag("gender", gender);
			return parts;
		}

		private static string TagsOf(JsonObject card) =>
			string.Join(", ", card["data"]["tags"].AsArray().Select(t => (string)t));

		private static void SetTags(JsonObject card, params string[] tags) =>
			card["data"]["tags"] = new JsonArray(tags.Select(t => (JsonNode)t).ToArray());

		[Fact]
		public void HasTags()
		{
			Assert.Equal("RimWorld, Human, Female", TagsOf(Stored(Tagged("Human").ToCard())));
			Assert.Equal("RimWorld, user x, Female", TagsOf(Stored(Tagged("{{user}}\n x").ToCard())));
			Assert.Equal("RimWorld, Female", TagsOf(Stored(Tagged("rimworld").ToCard())));
			Assert.Equal("RimWorld", TagsOf(Stored(Tagged("{}", " ").ToCard())));
		}

		/// <summary>A card from before 0.6, which only has "RimWorld", with the reader's own tags or without.</summary>
		[Theory]
		[InlineData("RimWorld", "RimWorld, Human, Female")]
		[InlineData("Medic,RimWorld,Colony 3", "Medic, RimWorld, Colony 3, Human, Female")]
		[InlineData("Medic,female", "Medic, female, Human")]
		[InlineData("", "Human, Female")]
		public void OlderCardsGetTheNewTags(string tags, string expected)
		{
			JsonObject card = Stored(Vera().ToCard());
			SetTags(card, tags.Split(',', StringSplitOptions.RemoveEmptyEntries));
			JsonObject stored = Vera().History().ToJson();
			JsonObject marks = stored["parts"].AsObject();
			JsonNode mark = marks["tag.game"].DeepClone();
			marks.Remove("tag.game");
			marks["tags"] = mark;
			Assert.Equal("1:vUz5dnGcpGlTDYelalYb", (string)mark);
			CardHistory history = CardHistory.From(stored);
			CardParts.Changes changes = Tagged("Human").Update(card, history);
			Assert.True(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal(expected, TagsOf(card));
			Assert.False(Tagged("Human").Update(card, history = Sent(history)).Any);
			Assert.Equal(expected, TagsOf(card));
		}

		[Fact]
		public void ANewXenotypeReplacesOnlyItsTag()
		{
			JsonObject card = Stored(Tagged("Human").ToCard());
			CardHistory history = Sent(Tagged("Human").History());
			SetTags(card, "Medic", "Human", "RimWorld", "Female", "Favorite");
			Assert.Empty(Tagged("Sanguophage").Update(card, history).Kept);
			Assert.Equal("Medic, Sanguophage, RimWorld, Female, Favorite", TagsOf(card));
			Assert.Empty(Tagged("Human", "Male").Update(card, history).Kept);
			Assert.Equal("Medic, Human, RimWorld, Male, Favorite", TagsOf(card));
			Assert.Empty(Tagged("Human", "").Update(card, history).Kept);
			Assert.Equal("Medic, Human, RimWorld, Favorite", TagsOf(card));
		}

		[Fact]
		public void TagsThatWereDeletedOrRewrittenStayThatWay()
		{
			JsonObject card = Stored(Tagged("Human").ToCard());
			CardHistory history = Sent(Tagged("Human").History());
			SetTags(card, "Vampire", "Female");
			Assert.False(Tagged("Human").Update(card, history).Any);
			Assert.Equal(new[] { "tag.xenotype" }, Tagged("Sanguophage").Update(card, history).Kept);
			Assert.Equal("Vampire, Female", TagsOf(card));
			card["data"].AsObject().Remove("tags");
			Assert.Equal(new[] { "tag.gender" }, Tagged("Human", "Male").Update(card, history).Kept);
			Assert.Null(card["data"]["tags"]);
		}

		[Fact]
		public void ATagThatCouldNotBeReadStays()
		{
			JsonObject card = Stored(Tagged("Human").ToCard());
			CardHistory history = Sent(Tagged("Human").History());
			CardParts broken = Vera();
			broken.Incomplete = true;
			broken.Update(card, history);
			Assert.Equal("RimWorld, Human, Female", TagsOf(card));
		}
	}
}
