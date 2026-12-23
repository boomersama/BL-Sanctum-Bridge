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
	/// Sanctum remembers which card belongs to which pawn ("sent"), and what each part of the
	/// card was when it was last sent ("marks:..."). Works on any thread.
	/// </summary>
	internal static class Bridge
	{
		private const string Links = "sent";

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
			JsonObject card = existing != Existing.New && SanctumClient.IsCardId(id) ? await sanctum.Card(id) : null;
			if (card != null && existing == Existing.Ask)
				return new Sent
				{
					Outcome = Outcome.Exists,
					Name = CardParts.TextOf((card["data"] as JsonObject)?["name"]) ?? ""
				};

			async Task Remember(Dictionary<string, string> marks)
			{
				JsonObject all = new JsonObject();
				foreach (KeyValuePair<string, string> mark in marks)
					all[mark.Key] = mark.Value;
				await sanctum.Store("marks:" + source, all);
			}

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

			if (card == null)
			{
				id = await sanctum.Create(parts.ToCard());
				Dictionary<string, string> marks = parts.Marks();
				// The stand-in picture counts as sent, so the portrait may take its place at any time.
				marks[CardParts.PicturePart] = CardParts.PictureMark(await sanctum.Picture(id));
				await Remember(marks);
				await Link();
				if (parts.Picture != null)
				{
					await sanctum.SetPicture(id, parts.Picture);
					marks[CardParts.PicturePart] = CardParts.PictureMark(parts.Picture);
					await Remember(marks);
				}
				return new Sent { Outcome = Outcome.Created, Name = parts.Name };
			}

			Dictionary<string, string> before = ((await sanctum.Stored("marks:" + source) as JsonObject) ?? new JsonObject())
				.Where(m => CardParts.TextOf(m.Value) != null).ToDictionary(m => m.Key, m => CardParts.TextOf(m.Value));
			CardParts.Changes changes = parts.Update(card, before);
			if (changes.Any)
				await sanctum.Save(id, card);
			await UpdatePicture(sanctum, id, parts.Picture, before, changes);
			await Remember(changes.Marks);
			await Link();
			return new Sent { Outcome = Outcome.Updated, Name = parts.Name, Kept = changes.Kept };
		}

		/// <summary>The same rule as for the other parts: a picture chosen in Sanctum stays.</summary>
		private static async Task UpdatePicture(SanctumClient sanctum, string id, byte[] picture,
			Dictionary<string, string> before, CardParts.Changes changes)
		{
			before.TryGetValue(CardParts.PicturePart, out string was);
			if (picture != null)
			{
				string news = CardParts.PictureMark(picture);
				if (!CardParts.IsNewest(was, news))
				{
					string now = CardParts.PictureMark(await sanctum.Picture(id));
					if (now == news || CardParts.WasSent(was, now))
					{
						if (now != news)
							await sanctum.SetPicture(id, picture);
						was = CardParts.Newer(news, was);
					}
					else
					{
						changes.Kept.Add(CardParts.PicturePart);
					}
				}
			}
			if (was != null)
				changes.Marks[CardParts.PicturePart] = was;
		}
	}
}
