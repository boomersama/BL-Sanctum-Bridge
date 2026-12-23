using System;
using System.Collections.Generic;
using System.Linq;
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
		/// <summary>Parts of the card that kept what was written in Sanctum.</summary>
		public List<string> Kept = new List<string>();
	}

	/// <summary>
	/// Sends a pawn to Sanctum: a new card the first time, an update after that. The plugin in
	/// Sanctum remembers which card belongs to which pawn ("sent"), and what was sent to a card
	/// ("marks:" and its id, see <see cref="CardHistory"/>). Works on any thread.
	/// </summary>
	internal static class Bridge
	{
		private const string Links = "sent", Marks = "marks:";

		/// <summary>Throws a <see cref="SanctumException"/> when Sanctum or the plugin isn't there.</summary>
		public static Task Test(int port) => new SanctumClient(port).Stored(Links);

		/// <param name="source">The pawn's own id: see <see cref="PawnCard.Source"/>.</param>
		/// <param name="colony">Shown with the name in the plugin's list of pawns.</param>
		public static async Task<Sent> Send(int port, CardParts parts, string source, string colony, Existing existing)
		{
			SanctumClient sanctum = new SanctumClient(port);
			// This comes first: it only answers when Sanctum is there and the plugin is on.
			JsonObject links = await sanctum.Stored(Links) as JsonObject;
			string id = CardParts.TextOf((links?[source] as JsonObject)?["card"]);
			if (!SanctumClient.IsCardId(id))
				id = null;
			JsonObject card = existing != Existing.New && id != null ? await sanctum.Card(id) : null;
			if (card != null && existing == Existing.Ask)
				return new Sent
				{
					Outcome = Outcome.Exists,
					Name = CardParts.TextOf((card["data"] as JsonObject)?["name"]) ?? ""
				};

			CardHistory history;
			Task Remember() => sanctum.Store(Marks + id, history.ToJson());

			async Task Link()
			{
				links = await sanctum.Stored(Links) as JsonObject ?? new JsonObject();
				links[source] = new JsonObject
				{
					["card"] = id,
					["name"] = parts.Name,
					["colony"] = CardText.Label(colony),
					["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
				};
				await sanctum.Store(Links, links.DeepClone());
			}

			// Any step can fail, so what goes on the card next is always remembered first.
			async Task SetPicture(string now, string news)
			{
				history.Picture = news + " " + now;
				await Remember();
				await sanctum.SetPicture(id, parts.Picture);
				history.Picture = news;
				await Remember();
			}

			string portrait = parts.Picture == null ? null : CardParts.PictureMark(parts.Picture);
			if (card == null)
			{
				string before = id;
				id = await sanctum.Create(parts.ToCard());
				history = parts.History();
				// The stand-in picture counts as sent, so a portrait may take its place at any time.
				history.Picture = CardParts.PictureMark(await sanctum.Picture(id));
				await Remember();
				await Link();
				if (before != null)
					await sanctum.Store(Marks + before, null);
				if (portrait != null)
					await SetPicture(history.Picture, portrait);
				return new Sent { Outcome = Outcome.Created, Name = parts.Name };
			}

			history = CardHistory.From(await sanctum.Stored(Marks + id));
			CardParts.Changes changes = parts.Update(card, history);
			if (changes.Any)
			{
				await Remember();
				await sanctum.Save(id, card);
			}
			if (portrait != null && portrait != history.Picture)
			{
				// The same rule as for the other parts: a picture chosen in Sanctum stays.
				string now = CardParts.PictureMark(await sanctum.Picture(id));
				if (now == portrait || history.Picture.Split(' ').Contains(now))
					await SetPicture(now, portrait);
				else
					changes.Kept.Add(CardParts.PicturePart);
			}
			await Link();
			return new Sent { Outcome = Outcome.Updated, Name = parts.Name, Kept = changes.Kept };
		}
	}
}
