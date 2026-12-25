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
		/// <summary>Everyone under 18, in the game or on a card: see <see cref="CardParts.Minors"/>.</summary>
		private HashSet<string> minors;
		/// <summary>What the plugin remembers about everyone, when it was last read.</summary>
		private JsonObject links;
		/// <summary>What the plugin remembers about the pawn.</summary>
		private JsonObject link;
		/// <summary>The same, as the plugin has it. Null while it has nothing.</summary>
		private JsonObject stored;
		/// <summary>The player unlinked the pawn on the plugin's page, while this was going on.</summary>
		private bool unlinked;

		/// <summary>One of the pawn's cards.</summary>
		private class Target
		{
			public string Kind, Id;
			public JsonObject Card;
			public CardHistory History;
			/// <summary>Whether the card has to be saved, whatever the update does.</summary>
			public bool Changed;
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
			links = await sanctum.Stored(Links) as JsonObject ?? new JsonObject();
			stored = links[source] as JsonObject;
			link = stored?.DeepClone() as JsonObject ?? new JsonObject();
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
			await UpdateLog(cards, sent);
			foreach (Target card in cards)
				await Update(card, sent);
			sent.Cards = cards.Count;
			link["name"] = parts.Name;
			link["colony"] = CardText.Label(colony);
			link["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			await Remember();
			if (unlinked)
				foreach (string id in cards.Select(c => c.Id).Append(Id("was")).Where(id => id != null))
					await sanctum.Store(Marks + id, null);
			return sent;
		}

		// ---------- the pawn's cards ----------

		private string Text(string name) => CardParts.TextOf(link[name]);

		private string Id(string name) => Id(link, name);

		private static string Id(JsonObject link, string name) =>
			CardParts.TextOf(link?[name]) is string id && SanctumClient.IsId(id) ? id : null;

		private List<string> Copies => CopiesOf(link);

		private static List<string> CopiesOf(JsonObject link) => (link["copies"] as JsonArray ?? new JsonArray())
			.Select(CardParts.TextOf).Where(SanctumClient.IsId).ToList();

		private static string KindOf(JsonObject link) => CardParts.TextOf(link["kind"]) == SanctumClient.Personas
			? SanctumClient.Personas : SanctumClient.Characters;

		private static string OtherThan(string kind) =>
			kind == SanctumClient.Personas ? SanctumClient.Characters : SanctumClient.Personas;

		/// <summary>The link, as the plugin's page and the next update need it.</summary>
		private async Task Remember()
		{
			// The page can have changed this in the meantime, and then that is what the player wants.
			links = await sanctum.Stored(Links) as JsonObject ?? new JsonObject();
			JsonObject now = links[source] as JsonObject;
			unlinked |= stored != null && now == null;
			if (unlinked)
				return;
			if (Id(stored, "book") != null && now?["book"] == null)
			{
				link.Remove("book");
				link.Remove("log");
			}
			stored = link.DeepClone() as JsonObject;
			links[source] = link.DeepClone();
			await sanctum.Store(Links, links.DeepClone());
		}

		private Task Remember(Target card) => sanctum.Store(Marks + card.Id, card.History.ToJson());

		/// <summary>
		/// The cards that are still there. When the linked one was deleted, a copy takes its place: a
		/// character that is a persona now. When there is no such copy either, it may have been
		/// imported again, or the player went on with a duplicate.
		/// </summary>
		private async Task<List<Target>> Find(bool one)
		{
			List<Target> found = new List<Target>();
			string card = Id("card"), family = Id("id"), kind = KindOf(link);
			if (card == null)
				return found;
			string[] names = new[] { parts.Name, Text("name") }.Where(n => !string.IsNullOrEmpty(n)).Distinct().ToArray();
			bool IsCopy(Target of) => CardParts.IsCopy(of.Card, family) || parts.IsOldCopy(of.Card, names);

			if (await Get(kind, card) is { } linked)
				found.Add(linked);
			foreach (string id in Copies)
				if (!(one && found.Count > 0) && (await Get(OtherThan(kind), id) ?? await Get(kind, id)) is { } copy
					&& IsCopy(copy))
					found.Add(copy);
			Target last = null, named = null;
			foreach (string place in new[] { OtherThan(kind), kind })
			{
				if (found.Count > 0 && (one || place == found[0].Kind))
					continue;
				List<Target> others = new List<Target>();
				foreach (string text in family == null ? names : new[] { family })
					foreach (string id in await sanctum.CardsWith(place, text))
						if (found.Concat(others).All(c => c.Id != id) && await Get(place, id) is { } copy && IsCopy(copy))
							others.Add(copy);
				List<Target> made = family == null ? others
					: await Made(others, place, names.Concat(found.Select(c => CardParts.NameOf(c.Card))).ToList(),
						found.Any(c => c.Kind == place));
				found.AddRange(place == kind ? made.Take(1) : made);
				last ??= others.FirstOrDefault();
				named ??= others.FirstOrDefault(c => names.Contains(CardParts.NameOf(c.Card)));
			}
			if (found.Count == 0 && last != null)
				found.Add(named ?? last);
			// Personas are made from the character, so that is where new ones are looked for.
			return found.OrderBy(c => c.Kind != SanctumClient.Characters).ToList();
		}

		private async Task<Target> Get(string kind, string id) => await sanctum.Card(kind, id) is JsonObject card
			? new Target { Kind = kind, Id = id, Card = card } : null;

		/// <summary>
		/// Which cards that share the pawn's id were made from the pawn's own card: a character that
		/// became a persona, or the other way around. Or it is that card, back from an export after it
		/// was deleted: then it has the log in it. Not what was made with "Duplicate", or from a
		/// duplicate: that is the reader's, and only its name tells.
		/// </summary>
		/// <param name="names">What the pawn and its cards are called.</param>
		/// <param name="any">Whether there is one already.</param>
		private async Task<List<Target>> Made(List<Target> others, string kind, List<string> names, bool any)
		{
			if (others.Count == 0)
				return others;
			List<Target> named = others.Where(c => names.Contains(CardParts.NameOf(c.Card))).ToList();
			others = others.Where(c => CardParts.IsOtherKind(c.Card, kind)).ToList();
			List<Target> made = named.Where(others.Contains).ToList();
			if (!any && made.Count == 0)
			{
				JsonObject library = Id("book") is { } book ? await sanctum.Book(book) : null;
				made.AddRange(named.Where(c => CardParts.IsBack(c.Card, library)).Take(1));
			}
			if (any || made.Count > 0 || others.Count != 1 || CardParts.IsDuplicate(others[0].Card))
				return made;
			// It got another name before its first update. Unless it is a persona of a duplicate, with that name.
			string name = CardParts.NameOf(others[0].Card);
			foreach (string id in await sanctum.CardsWith(OtherThan(kind), Id("id")))
				if (id != Id("card") && await Get(OtherThan(kind), id) is { } card && CardParts.NameOf(card.Card) == name)
					return made;
			return others;
		}

		/// <summary>Gets the cards ready for the same update.</summary>
		private async Task Join(List<Target> cards)
		{
			string before = Id("card"), was = Id("was"), kind = KindOf(link);
			foreach (Target card in cards)
			{
				JsonNode history = await sanctum.Stored(Marks + card.Id);
				if (history == null && card.Id != before)
				{
					// It was copied with everything on it, so what was sent to the other counts for it too.
					// One that is back after a copy went on without it has its own.
					if (was != null && card.Kind != kind && !CardParts.IsOtherKind(card.Card, card.Kind))
						history = await sanctum.Stored(Marks + was);
					card.History = CardHistory.From(history ?? await sanctum.Stored(Marks + before));
					// That can be a while ago. With the image, it was given another picture since.
					if (!CardParts.HadImage(card.Card))
						card.History.TakeOlder();
					await Remember(card);
				}
				else
					card.History = CardHistory.From(history);
			}
			link["card"] = cards[0].Id;
			link["kind"] = cards[0].Kind;
			link["id"] = Id("id") ?? NewId();
			link["copies"] = new JsonArray(cards.Skip(1).Select(c => (JsonNode)c.Id).ToArray());
			// For when it comes back: all that is left are copies of the other kind.
			string gone = cards.All(c => c.Kind != kind) ? before : cards.All(c => c.Kind == kind) ? was : null;
			link.Remove("was");
			if (gone != null)
				link["was"] = gone;
			await Remember();
			foreach (string id in new[] { before, was })
				if (id != null && id != gone && cards.All(c => c.Id != id))
					await sanctum.Store(Marks + id, null);
		}

		/// <summary>A new character. The ones there were go on without the bridge.</summary>
		private async Task<Target> Create()
		{
			List<string> before = Copies.Append(Id("card")).Append(Id("was")).Where(id => id != null).ToList();
			Target card = new Target
			{
				Kind = SanctumClient.Characters,
				Card = parts.ToCard(),
				History = parts.History()
			};
			card.Id = await sanctum.Create(card.Card);
			// The stand-in picture counts as sent, so a portrait may take its place at any time.
			card.History.Has(CardParts.PictureMark(await sanctum.Picture(card.Kind, card.Id)));
			await Remember(card);
			// The log is the pawn's, so it goes on in the same lorebook.
			string book = Id("book") is { } old && await sanctum.Book(old) != null ? old : null;
			link = new JsonObject
			{
				["card"] = card.Id,
				["kind"] = card.Kind,
				["id"] = NewId(),
				["copies"] = new JsonArray(),
				["book"] = book,
				["log"] = book == null ? null : link["log"]?.DeepClone(),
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
		/// Brings the lorebook with the pawn's log up to date. A book that was deleted in Sanctum
		/// isn't made again for the same card, until the plugin's page is told to.
		/// </summary>
		private async Task UpdateLog(List<Target> cards, Sent sent)
		{
			string id = Id("book");
			JsonObject book = id == null ? null : await sanctum.Book(id);
			List<string> people = cards.Select(c => CardParts.BookIn(c.Card)).Append(book).SelectMany(LogBook.PeopleIn)
				.Concat(log?.All.SelectMany(e => e.People) ?? Enumerable.Empty<string>()).Distinct().ToList();
			await FindMinors(cards, people);
			LogBook.Changes changes = new LogBook.Changes();
			bool taken = false;
			void TakeBack()
			{
				foreach (Target card in cards)
				{
					card.Changed = CardParts.TakeBack(card.Card, id, book, out bool changed);
					taken |= changed;
				}
			}
			if (book != null)
			{
				TakeBack();
				changes = LogBook.Update(book, log, minors);
				if (changes.Any || taken)
					await sanctum.SaveBook(id, book);
			}
			else if (log != null && (id == null || sent.Outcome == Outcome.Created))
			{
				book = LogBook.New(log);
				changes = LogBook.Update(book, log, minors);
				if (changes.Added == 0)
					book = null;
				link["book"] = id = book == null ? null : await sanctum.CreateBook(book);
				link["log"] = book == null ? null : LogBook.Summary(book);
				await Remember();
				if (book != null)
					TakeBack();
				if (taken)
					await sanctum.SaveBook(id, book);
			}
			sent.Events = changes.Added;
			// A book without one was deleted in Sanctum, and that is what the page says.
			link["log"] = book == null ? null : LogBook.Summary(book);
			if (minors.Contains(source))
				await CleanOthers(cards);
		}

		/// <summary>
		/// Adds those whose cards say they are under 18. The log is in the chat with every card that
		/// uses it, also with one that the bridge leaves alone. Takes no time when there is nothing
		/// for adults, as for most.
		/// </summary>
		private async Task FindMinors(List<Target> cards, List<string> people)
		{
			minors = new HashSet<string>(parts.Minors);
			// The log is sent before the cards, and that can be where it stops. So for someone who just
			// turned 18, what is for adults comes with the update after this one.
			if (cards.Any(card => CardParts.SaysMinor(card.Card) || parts.SaysMinor(card.Card, card.History)))
				minors.Add(source);
			foreach (string person in people.Append(source).Distinct().Where(p => people.Count > 0 && !minors.Contains(p)))
			{
				JsonObject about = person == source ? link : links[person] as JsonObject;
				if (about == null)
					continue;
				string book = Id(about, "book");
				List<string> theirs = person == source ? new List<string>()
					: CopiesOf(about).Append(Id(about, "card")).Where(id => id != null).ToList();
				foreach (string kind in new[] { SanctumClient.Characters, SanctumClient.Personas })
				{
					List<string> users = book == null ? new List<string>() : await sanctum.CardsWith(kind, book);
					foreach (string id in theirs.Union(users).Where(id => cards.All(c => c.Id != id)))
						if (!minors.Contains(person) && await sanctum.Card(kind, id) is JsonObject card
							&& (theirs.Contains(id) || CardParts.Uses(card, book)) && CardParts.SaysMinor(card))
							minors.Add(person);
				}
			}
		}

		/// <summary>
		/// Takes what the pawn, who is under 18, was part of out of everyone's log. Who that was isn't
		/// always known: the game forgets, and an earlier update may have stopped before this.
		/// </summary>
		private async Task CleanOthers(List<Target> cards)
		{
			foreach (string person in links.Select(l => l.Key).Where(p => p != source).ToList())
				await CleanLogOf(person);
			// A card that was exported and is back has the log in it.
			foreach (string kind in new[] { SanctumClient.Characters, SanctumClient.Personas })
				foreach (string id in await sanctum.CardsWith(kind, source))
					if (cards.All(c => c.Id != id) && await sanctum.Card(kind, id) is JsonObject card
						&& CardParts.BookIn(card) is { } own && LogBook.Update(own, null, minors).Any)
						await sanctum.Save(kind, id, card);
		}

		private async Task CleanLogOf(string person)
		{
			if (!(links[person] is JsonObject theirs) || !(Id(theirs, "book") is { } id)
				|| !(await sanctum.Book(id) is JsonObject book))
				return;
			if (LogBook.Update(book, null, minors).Any)
				await sanctum.SaveBook(id, book);
			// The page shows the last events, and that may not have been stored the last time.
			else if (JsonNode.DeepEquals(theirs["log"], LogBook.Summary(book)))
				return;
			links = await sanctum.Stored(Links) as JsonObject ?? new JsonObject();
			if (!(links[person] is JsonObject now))
				return;
			now["log"] = LogBook.Summary(book);
			await sanctum.Store(Links, links.DeepClone());
		}

		/// <summary>
		/// Brings one card up to date. Any step can fail, so what goes on the card next is always
		/// remembered first.
		/// </summary>
		private async Task Update(Target card, Sent sent)
		{
			CardHistory history = card.History;
			CardParts.Changes changes = parts.Update(card.Card, history, card.Kind, Text("id"), Id("book"));
			// What was edited in there, or all of it when the lorebook in the library is gone.
			bool cleaned = CardParts.BookIn(card.Card) is { } own && LogBook.Update(own, null, minors).Any;
			string now = null;
			bool beside = false;
			if (portrait != null && !(portrait == history.Picture && portrait == history.Beside))
			{
				now = CardParts.PictureMark(await sanctum.Picture(card.Kind, card.Id));
				// The same rule as for the other parts: a picture chosen in Sanctum stays. The portrait
				// goes beside it, in a set of images.
				if (now != portrait && !history.Picture.Split(' ').Contains(now))
				{
					now = null;
					// An older portrait that is there later on was chosen, too.
					history.Picture = history.Picture.Split(' ')[0];
				}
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
			if (changes.Any || beside || cleaned || card.Changed)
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
				history.Has(portrait);
				await Remember(card);
			}
			sent.Kept.AddRange(changes.Kept.Where(part => !sent.Kept.Contains(part)));
		}
	}
}
