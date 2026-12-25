using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SanctumBridge
{
	/// <summary>What to do when the pawn already has a card.</summary>
	internal enum Existing
	{
		Ask,
		Update,
		New
	}

	internal enum Outcome
	{
		Created,
		Updated,
		/// <summary>There is a card already, and nothing was changed: the player has to choose.</summary>
		Exists
	}

	internal class Sent
	{
		public Outcome Outcome;
		/// <summary>What the card is called in Sanctum.</summary>
		public string Name;
		/// <summary>How many cards there are: the first, and what was made of it as a persona.</summary>
		public int Cards;
		/// <summary>A card has a picture chosen in Sanctum, so the new portrait went beside it.</summary>
		public bool Beside;
		/// <summary>How many events from the pawn's log are new in Sanctum.</summary>
		public int Events;
		/// <summary>Parts of the cards that kept what was written in Sanctum.</summary>
		public List<string> Kept = new List<string>();
	}

	/// <summary>
	/// Sends a pawn to Sanctum: a new card the first time, an update after that. A character that
	/// was made into a persona in Sanctum (or the other way around) is a copy of the card, and gets
	/// the same update. The pawn's log goes in one lorebook for all of them, see <see cref="LogBook"/>.
	///
	/// The plugin in Sanctum remembers which cards belong to which pawn ("sent"), and what was sent
	/// to a card ("marks:" and its id, see <see cref="CardHistory"/>). Works on any thread.
	/// </summary>
	internal class Bridge
	{
		private const string Links = "sent", Marks = "marks:";

		private readonly SanctumClient sanctum;
		private readonly CardParts parts;
		private readonly LogEvents log;
		private readonly string source;
		private readonly string colony;
		private readonly string portrait;
		/// <summary>What the plugin remembers about the pawn.</summary>
		private JsonObject link;

		/// <summary>One of the pawn's cards.</summary>
		private class Target
		{
			public string Kind, Id;
			public JsonObject Card;
			public CardHistory History;
		}

		private Bridge(int port, CardParts parts, LogEvents log, string source, string colony)
		{
			sanctum = new SanctumClient(port);
			this.parts = parts;
			this.log = log;
			this.source = source;
			this.colony = colony;
			portrait = parts.Picture == null ? null : CardParts.PictureMark(parts.Picture);
		}

		/// <summary>Throws a <see cref="SanctumException"/> when Sanctum or the plugin isn't there.</summary>
		public static Task Test(int port) => new SanctumClient(port).Stored(Links);

		/// <param name="log">What happened to the pawn, or null when the log stays in the game.</param>
		/// <param name="source">The pawn's own id: see <see cref="PawnCard.Source"/>.</param>
		/// <param name="colony">Shown with the name in the plugin's list of pawns.</param>
		public static Task<Sent> Send(int port, CardParts parts, LogEvents log, string source, string colony,
			Existing existing) => new Bridge(port, parts, log, source, colony).Send(existing);

		private async Task<Sent> Send(Existing existing)
		{
			// This comes first: it only answers when Sanctum is there and the plugin is on.
			JsonObject links = await sanctum.Stored(Links) as JsonObject;
			link = links?[source] as JsonObject ?? new JsonObject();
			List<Target> cards = existing == Existing.New ? new List<Target>() : await Find(existing == Existing.Ask);
			if (cards.Count > 0 && existing == Existing.Ask)
				return new Sent
				{
					Outcome = Outcome.Exists,
					Name = CardParts.TextOf((cards[0].Card["data"] as JsonObject)?["name"]) ?? ""
				};

			Sent sent = new Sent { Outcome = cards.Count > 0 ? Outcome.Updated : Outcome.Created, Name = parts.Name };
			if (cards.Count > 0)
				await Join(cards);
			else
				cards.Add(await Create());
			JsonObject book = await UpdateLog(cards, sent);
			foreach (Target card in cards)
				await Update(card, sent);
			sent.Cards = cards.Count;
			link["name"] = parts.Name;
			link["colony"] = CardText.Label(colony);
			link["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			link["log"] = book == null ? null : LogBook.Summary(book);
			await Remember();
			return sent;
		}

		// ---------- the pawn's cards ----------

		private string Text(string name) => CardParts.TextOf(link[name]);

		private string Id(string name) => SanctumClient.IsId(Text(name)) ? Text(name) : null;

		private List<string> Copies => (link["copies"] as JsonArray ?? new JsonArray()).Select(CardParts.TextOf)
			.Where(SanctumClient.IsId).ToList();

		/// <summary>The link, as the plugin's page and the next update need it.</summary>
		private async Task Remember()
		{
			// The page can have changed what there is about other pawns.
			JsonObject links = await sanctum.Stored(Links) as JsonObject ?? new JsonObject();
			links[source] = link.DeepClone();
			await sanctum.Store(Links, links.DeepClone());
		}

		private Task Remember(Target card) => sanctum.Store(Marks + card.Id, card.History.ToJson());

		/// <summary>
		/// The cards that are still there, the linked one first. When that one was deleted, a copy
		/// takes its place: a character that is a persona now.
		/// </summary>
		private async Task<List<Target>> Find(bool one)
		{
			List<Target> found = new List<Target>();
			string card = Id("card"), family = Id("id");
			if (card == null)
				return found;

			async Task<Target> Get(string kind, string id) => await sanctum.Card(kind, id) is JsonObject there
				? new Target { Kind = kind, Id = id, Card = there } : null;

			string kind = Text("kind") == SanctumClient.Personas ? SanctumClient.Personas : SanctumClient.Characters;
			string other = kind == SanctumClient.Personas ? SanctumClient.Characters : SanctumClient.Personas;
			if (await Get(kind, card) is { } linked)
				found.Add(linked);
			foreach (string place in new[] { other, kind })
			{
				if (Done(place))
					continue;
				foreach (string id in (await sanctum.CardsWith(place, family ?? parts.Name)).Union(Copies))
					if (!Done(place) && await Get(place, id) is { } copy && (CardParts.IsCopy(copy.Card, family)
						|| (family == null || Copies.Contains(id)) && parts.IsOldCopy(copy.Card)))
						found.Add(copy);
			}

			// A copy of the same kind is a card of its own, for the player to do something else with.
			bool Done(string place) => found.Count > 0 && (one || place == found[0].Kind);
			return found;
		}

		/// <summary>Gets the cards ready for the same update.</summary>
		private async Task Join(List<Target> cards)
		{
			string before = Id("card");
			foreach (Target card in cards)
			{
				JsonNode history = await sanctum.Stored(Marks + card.Id);
				if (history == null && card.Id != before)
				{
					// It was copied with everything on it, so what was sent to the other counts for it too.
					history = await sanctum.Stored(Marks + before);
					card.History = CardHistory.From(history);
					await Remember(card);
				}
				card.History = CardHistory.From(history);
			}
			link["card"] = cards[0].Id;
			link["kind"] = cards[0].Kind;
			link["id"] = Id("id") ?? NewId();
			link["copies"] = new JsonArray(cards.Skip(1).Select(c => (JsonNode)c.Id).ToArray());
			await Remember();
			if (cards.All(c => c.Id != before))
				await sanctum.Store(Marks + before, null);
		}

		/// <summary>A new character. The ones there were go on without the bridge.</summary>
		private async Task<Target> Create()
		{
			List<string> before = Copies.Append(Id("card")).Where(id => id != null).ToList();
			Target card = new Target
			{
				Kind = SanctumClient.Characters,
				Card = parts.ToCard(),
				History = parts.History()
			};
			card.Id = await sanctum.Create(card.Card);
			// The stand-in picture counts as sent, so a portrait may take its place at any time.
			card.History.Picture = CardParts.PictureMark(await sanctum.Picture(card.Kind, card.Id));
			await Remember(card);
			link = new JsonObject
			{
				["card"] = card.Id,
				["kind"] = card.Kind,
				["id"] = NewId(),
				["copies"] = new JsonArray(),
				["book"] = Id("book"),
				["name"] = parts.Name
			};
			await Remember();
			foreach (string id in before)
				await sanctum.Store(Marks + id, null);
			// Sanctum fills in what the bridge leaves out.
			card.Card = await sanctum.Card(card.Kind, card.Id) ?? throw new SanctumException(Problem.NotSanctum);
			return card;
		}

		/// <summary>Nothing about the pawn or the player, as it goes along when a card is shared.</summary>
		private static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

		// ---------- the update ----------

		/// <summary>
		/// The lorebook with the pawn's log. A book that was deleted in Sanctum isn't made again for
		/// the same card, until the plugin's page is told to. Null when there is none.
		/// </summary>
		private async Task<JsonObject> UpdateLog(List<Target> cards, Sent sent)
		{
			bool minor = cards.Any(card => parts.SaysMinor(card.Card, card.History));
			string id = Id("book");
			JsonObject book = id == null ? null : await sanctum.Book(id);
			if (book != null)
			{
				LogBook.Changes changes = LogBook.Update(book, log, minor);
				if (changes.Any)
					await sanctum.SaveBook(id, book);
				sent.Events = changes.Added;
				return book;
			}
			if (log == null || (id != null && sent.Outcome == Outcome.Updated))
				return null;
			book = LogBook.New(log);
			sent.Events = LogBook.Update(book, log, minor).Added;
			if (sent.Events == 0)
			{
				link["book"] = null;
				return null;
			}
			link["book"] = await sanctum.CreateBook(book);
			await Remember();
			return book;
		}

		/// <summary>
		/// Brings one card up to date. Any step can fail, so what goes on the card next is always
		/// remembered first.
		/// </summary>
		private async Task Update(Target card, Sent sent)
		{
			CardHistory history = card.History;
			CardParts.Changes changes = parts.Update(card.Card, history, Text("id"), Id("book"));
			string now = null;
			bool beside = false;
			if (portrait != null && !(portrait == history.Picture && portrait == history.Beside))
			{
				now = CardParts.PictureMark(await sanctum.Picture(card.Kind, card.Id));
				// The same rule as for the other parts: a picture chosen in Sanctum stays. The portrait
				// goes beside it, in a set of images.
				if (now != portrait && !history.Picture.Split(' ').Contains(now))
					now = null;
				if ((now == null || CardParts.HasImage(card.Card)) && portrait != history.Beside)
				{
					beside = CardParts.AddImage(card.Card);
					if (beside)
						await sanctum.SetImage(card.Kind, card.Id, parts.Picture);
					else if (now == null)
						changes.Kept.Add(CardParts.PicturePart);
				}
			}
			if (changes.Any)
				await Remember(card);
			if (changes.Any || beside)
				await sanctum.Save(card.Kind, card.Id, card.Card);
			if (beside)
			{
				history.Beside = portrait;
				sent.Beside = true;
				await Remember(card);
			}
			if (now != null && portrait != history.Picture)
			{
				history.Picture = portrait + " " + now;
				await Remember(card);
				await sanctum.SetPicture(card.Kind, card.Id, parts.Picture);
				history.Picture = portrait;
				await Remember(card);
			}
			sent.Kept.AddRange(changes.Kept.Where(part => !sent.Kept.Contains(part)));
		}
	}
}
