using System;
using System.Collections.Generic;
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
			parts.AddField("likes", new[] { "Medicine", "Medicine", "" });
			parts.AddPronouns("she", "her", "her");
			parts.AddCustom("childhood", "Childhood", childhood);
			parts.AddCustom("medicine_skill", "Medicine skill", medicine);
			parts.AddCustom("genes", "Genes", new[] { "Red hair", "{{user}}" });
			parts.AddCustom("records_misc", "Records: Misc", new Dictionary<string, string> { ["Cells {mined}"] = "46" });
			parts.AddCustom("unwaveringly_loyal", "Unwaveringly loyal", true);
			parts.AddText("description", "Age: {{char::age}}\nChildhood: {{char::childhood}}");
			parts.AddTags("RimWorld");
			return parts;
		}

		/// <summary>The card as it comes back from Sanctum: the same JSON, read again.</summary>
		private static JsonObject Stored(JsonObject card) => JsonNode.Parse(card.ToJsonString()).AsObject();

		private static JsonObject Sanctum(JsonObject card) => card["data"]["extensions"]["sanctum"].AsObject();

		private static JsonObject Custom(JsonObject card, string key) => Sanctum(card)["custom_fields"].AsArray()
			.Select(f => f.AsObject()).SingleOrDefault(f => (string)f["key"] == key);

		[Fact]
		public void MakesACard()
		{
			JsonObject card = Stored(Vera().ToCard());
			Assert.Equal("chara_card_v3", (string)card["spec"]);
			Assert.Equal("Vera Okonkwo", (string)card["data"]["name"]);
			Assert.Equal("Age: {{char::age}}\nChildhood: {{char::childhood}}", (string)card["data"]["description"]);
			Assert.Equal("34", (string)Sanctum(card)["fields"]["age"]);
			Assert.Equal("[\"Medicine\"]", Sanctum(card)["fields"]["likes"].ToJsonString());
			Assert.Equal("float", (string)Custom(card, "medicine_skill")["type"]);
			Assert.Equal(12, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("\\{\\{user\\}\\}", (string)Custom(card, "genes")["value"][1]);
			Assert.Equal("46", (string)Custom(card, "records_misc")["value"]["Cells mined"]);
			Assert.True((bool)Custom(card, "unwaveringly_loyal")["value"]);
		}

		[Fact]
		public void LeavesOutWhatIsEmpty()
		{
			CardParts parts = new CardParts();
			Assert.False(parts.AddField("height", "  "));
			Assert.False(parts.AddField("likes", Array.Empty<string>()));
			Assert.False(parts.AddCustom("a", "A", "\u0001"));
			Assert.False(parts.AddCustom("b", "B", new Dictionary<string, string> { ["x"] = "" }));
			Assert.False(parts.AddCustom("c", "C", double.NaN));
			Assert.Empty(parts.History().Parts);
			Assert.Equal("", parts.Name);
		}

		/// <summary>What was sent, as the plugin's storage gives it back.</summary>
		private static CardHistory Sent(CardHistory history) =>
			CardHistory.From(JsonNode.Parse(history.ToJson().ToJsonString()));

		private static string Age(JsonObject card) => (string)Sanctum(card)["fields"]["age"];

		private static CardParts With(CardParts parts, string key, string value)
		{
			parts.AddCustom(key, "Title of " + key, value);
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
			next.AddCustom("colony_title", "Title", "Surgeon");
			CardParts.Changes changes = next.Update(card, history);
			Assert.True(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Equal(13.5, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("Title", (string)Custom(card, "colony_title")["title"]);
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
			Assert.Equal("", (string)Custom(card, "quests")["value"]);
			Assert.Equal("Knight", (string)Custom(card, "royal_titles")["value"]);

			// Someone also wrote something in that editor, by chance what the game sent meanwhile.
			card = old;
			card["data"]["nickname"] = "Vee";
			Custom(card, "childhood")["value"] = "News.";
			CardParts.Changes changes = With(Vera(age: "35", childhood: "News."), "royal_titles", "Knight").Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Equal("", (string)Custom(card, "quests")["value"]);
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

		/// <summary>Without the field, a macro that points at it would show up in chats as it's written.</summary>
		[Fact]
		public void EmptiesWhatTheGameNoLongerHas()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardHistory history = Sent(Vera().History());
			JsonArray fields = Sanctum(card)["custom_fields"].AsArray();
			Custom(card, "childhood")["title"] = "Early years";
			string[] keys = fields.Select(f => (string)f["key"]).ToArray();
			CardParts next = new CardParts();
			next.AddLabel("name", "Vera Okonkwo");
			CardParts.Changes changes = next.Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("", (string)card["data"]["nickname"]);
			Assert.Equal("", Age(card));
			Assert.Equal("[]", Sanctum(card)["fields"]["likes"].ToJsonString());
			Assert.Equal(keys, fields.Select(f => (string)f["key"]));
			Assert.Equal("", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("[]", Custom(card, "genes")["value"].ToJsonString());
			Assert.Null(Custom(card, "medicine_skill")["value"]);
			Assert.Null(Custom(card, "records_misc")["value"]);
			Assert.False((bool)Custom(card, "unwaveringly_loyal")["value"]);
			Assert.False(next.Update(card, history).Any);

			// And back, in the same place. An empty field that was deleted comes back too.
			fields.Remove(Custom(card, "genes"));
			Assert.Empty(Vera(age: "35").Update(card, history).Kept);
			Assert.Equal("Vat-grown medic.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
			Assert.Equal(12, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("46", (string)Custom(card, "records_misc")["value"]["Cells mined"]);
			Assert.True((bool)Custom(card, "unwaveringly_loyal")["value"]);
			Assert.Equal(2, Custom(card, "genes")["value"].AsArray().Count);
			Assert.Equal(new[] { "Medicine" }, Sanctum(card)["fields"]["likes"].AsArray().Select(l => (string)l));
		}

		/// <summary>Version 0.2 sent stats. Emptying them would leave a row of empty fields on every card.</summary>
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TakesOldStatsOffTheCard(bool incomplete)
		{
			CardParts old = Vera();
			foreach (string name in new[] { "basics", "combat", "social", "work" })
				old.AddCustom("stats_" + name, "Stats: " + name, new Dictionary<string, string> { ["Speed"] = "4.6" });
			JsonObject card = Stored(old.ToCard()), before = Stored(card);
			CardHistory history = Sent(old.History());
			Custom(card, "stats_combat")["value"]["Speed"] = "Mine";
			card["data"]["scenario"] = "Social: {{char:: Stats_Social }}";
			CardParts next = Vera();
			next.Incomplete = incomplete;
			CardParts.Changes changes = next.Update(card, history);
			Assert.True(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Null(Custom(card, "stats_basics"));
			Assert.Null(Custom(card, "stats_work"));
			Assert.Equal("Mine", (string)Custom(card, "stats_combat")["value"]["Speed"]);
			Assert.Null(Custom(card, "stats_social")["value"]);
			Assert.Equal("46", (string)Custom(card, "records_misc")["value"]["Cells mined"]);
			Assert.False(next.Update(card, Sent(history)).Any);

			// The empty one goes once nothing uses it.
			card["data"]["scenario"] = "";
			Assert.True(next.Update(card, Sent(history)).Any);
			Assert.Null(Custom(card, "stats_social"));

			// An editor that was open all along brings them back once more.
			Assert.True(next.Update(before, Sent(history)).Any);
			Assert.Null(Custom(before, "stats_basics"));
			Assert.Null(Custom(before, "stats_combat"));
		}

		private static CardParts Grown(int lovers)
		{
			CardParts parts = Vera();
			parts.AddCustom("lovin_lovers", "Different lovers", lovers);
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
			Assert.Equal("", (string)Custom(card, "lovin_attracted_to")["value"]);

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
		[InlineData("18", "1,200", false)]
		[InlineData("", null, false)]
		public void GoesByTheAgeOnTheCard(string age, string chronological, bool minor)
		{
			CardParts first = With(Vera(), "chronological_age", "112"), next = With(Grown(3), "chronological_age", "113");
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
			next.AddText("description", "Age: {{char::age}}");
			CardParts.Changes changes = next.Update(card, history);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", Age(card));
			Assert.Equal("Vera Okonkwo", (string)card["data"]["name"]);
			Assert.Equal("Doc", (string)card["data"]["nickname"]);
			Assert.Contains("Childhood", (string)card["data"]["description"]);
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
	}
}
