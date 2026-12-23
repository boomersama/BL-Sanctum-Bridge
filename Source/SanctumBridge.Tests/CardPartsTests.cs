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
			parts.AddCustom("stats_basics", "Stats: Basics", new Dictionary<string, string> { ["Move {speed}"] = "4.6 c/s" });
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
			Assert.Equal("4.6 c/s", (string)Custom(card, "stats_basics")["value"]["Move speed"]);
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
			Assert.Empty(parts.Marks());
			Assert.Equal("", parts.Name);
		}

		[Fact]
		public void NothingNewChangesNothing()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardParts.Changes changes = Vera().Update(card, Vera().Marks());
			Assert.False(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal(Vera().Marks(), changes.Marks);
		}

		[Fact]
		public void BringsNewsIn()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardParts next = Vera(age: "35", medicine: 13.5);
			next.AddCustom("colony_title", "Title", "Surgeon");
			CardParts.Changes changes = next.Update(card, Vera().Marks());
			Assert.True(changes.Any);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", (string)Sanctum(card)["fields"]["age"]);
			Assert.Equal(13.5, (double)Custom(card, "medicine_skill")["value"]);
			Assert.Equal("Title", (string)Custom(card, "colony_title")["title"]);
			Assert.False(next.Update(card, changes.Marks).Any);
		}

		[Fact]
		public void OldNewsIsNotAnEdit()
		{
			JsonObject card = Stored(Vera().ToCard()), old = Stored(card);
			CardParts.Changes changes = Vera(age: "35").Update(card, Vera().Marks());
			changes = Vera(age: "36").Update(card, changes.Marks);
			// An editor that was open all along saves what it had.
			changes = Vera(age: "37").Update(old, changes.Marks);
			Assert.Empty(changes.Kept);
			Assert.Equal("37", (string)Sanctum(old)["fields"]["age"]);
			for (int age = 38; age < 60; age++)
				changes = Vera(age: age.ToString()).Update(old, changes.Marks);
			Assert.InRange(changes.Marks["field.age"].Length, 1, 100);
			Assert.Equal(Vera().Marks()["name"], changes.Marks["name"]);
		}

		[Fact]
		public void KeepsWhatWasEditedInSanctum()
		{
			JsonObject card = Stored(Vera().ToCard());
			Custom(card, "childhood")["value"] = "My own story.";
			Custom(card, "childhood")["title"] = "Early years";
			card["data"]["scenario"] = "A field hospital.";
			Sanctum(card)["look"] = new JsonObject { ["accent"] = "#ff0000" };
			Dictionary<string, string> marks = Vera().Marks();

			// The game has no news for it: nothing to tell.
			CardParts.Changes changes = Vera(age: "35").Update(card, marks);
			Assert.Empty(changes.Kept);
			Assert.Equal("35", (string)Sanctum(card)["fields"]["age"]);

			changes = Vera(age: "36", childhood: "News.").Update(card, changes.Marks);
			Assert.Equal(new[] { "custom.childhood" }, changes.Kept);
			Assert.Equal(marks["custom.childhood"], changes.Marks["custom.childhood"]);
			Assert.Equal("My own story.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
			Assert.Equal("A field hospital.", (string)card["data"]["scenario"]);
			Assert.Equal("#ff0000", (string)Sanctum(card)["look"]["accent"]);

			// Written back by hand to what was sent: it's the game's again.
			Custom(card, "childhood")["value"] = "Vat-grown medic.";
			changes = Vera(age: "36", childhood: "News.").Update(card, changes.Marks);
			Assert.Empty(changes.Kept);
			Assert.Equal("News.", (string)Custom(card, "childhood")["value"]);
			Assert.Equal("Early years", (string)Custom(card, "childhood")["title"]);
		}

		[Fact]
		public void KeepsWhatWasDeletedInSanctumAway()
		{
			JsonObject card = Stored(Vera().ToCard());
			Sanctum(card)["custom_fields"].AsArray().Remove(Custom(card, "genes"));
			Dictionary<string, string> marks = Vera().Marks();
			CardParts.Changes changes = Vera().Update(card, marks);
			Assert.Null(Custom(card, "genes"));
			Assert.Equal(marks["custom.genes"], changes.Marks["custom.genes"]);

			// Not in the game for a while either, and then back.
			CardParts without = new CardParts();
			without.AddLabel("name", "Vera Okonkwo");
			changes = without.Update(card, changes.Marks);
			Assert.Equal(marks["custom.genes"], changes.Marks["custom.genes"]);
			Vera().Update(card, changes.Marks);
			Assert.Null(Custom(card, "genes"));
		}

		[Fact]
		public void TakesOutWhatTheGameNoLongerHas()
		{
			JsonObject card = Stored(Vera().ToCard());
			CardParts next = new CardParts();
			next.AddLabel("name", "Vera Okonkwo");
			CardParts.Changes changes = next.Update(card, Vera().Marks());
			Assert.Equal("", (string)card["data"]["nickname"]);
			Assert.Equal("", (string)Sanctum(card)["fields"]["age"]);
			Assert.Empty(Sanctum(card)["custom_fields"].AsArray());
			Assert.Empty(changes.Kept);
			Assert.Equal(new[] { "name" }, changes.Marks.Keys);
		}

		[Fact]
		public void DoesNotWriteOverWhatWasThereFirst()
		{
			JsonObject card = Stored(Vera().ToCard());
			Sanctum(card)["fields"]["race"] = "My own race";
			CardParts next = Vera();
			next.AddField("race", "Human");
			CardParts.Changes changes = next.Update(card, Vera().Marks());
			Assert.Equal(new[] { "field.race" }, changes.Kept);
			Assert.Equal("My own race", (string)Sanctum(card)["fields"]["race"]);
		}

		[Fact]
		public void MarksGoByTheValue()
		{
			Dictionary<string, string> marks = Vera().Marks();
			JsonObject card = JsonNode.Parse(Vera().ToCard().ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true,
				Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
			}).Replace("12", "12.0")).AsObject();
			Assert.False(Vera().Update(card, marks).Any);
		}

		[Theory]
		[InlineData("{}")]
		[InlineData("{\"data\":5}")]
		[InlineData("{\"data\":{\"extensions\":[],\"nickname\":7}}")]
		[InlineData("{\"data\":{\"extensions\":{\"sanctum\":{\"fields\":[1],\"custom_fields\":[1,null,{\"key\":3}]}}}}")]
		public void GetsByWithOddCards(string json)
		{
			JsonObject card = JsonNode.Parse(json).AsObject();
			Vera().Update(card, Vera().Marks());
			Vera().Update(card, new Dictionary<string, string>());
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
