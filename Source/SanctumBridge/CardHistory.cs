using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SanctumBridge
{
	/// <summary>
	/// What was sent to a card: a hash ("mark") of each part, with the number of the update that
	/// brought it, the newest first ("7:abc 3:def"). The card has the number of its last update
	/// in it. An editor that was open during an update and saves later brings the old number back
	/// with the old values. So the number always tells which values the card had before anyone
	/// edited it, and old news isn't taken for an edit.
	/// </summary>
	internal class CardHistory
	{
		/// <summary>The mark of everything that's empty or not there.</summary>
		public const string Nothing = "-";

		private const int Remembered = 8;
		private const int MaxRevision = 1000000000;

		private readonly Dictionary<string, string> parts = new Dictionary<string, string>();

		/// <summary>The number of the last update.</summary>
		public int Revision { get; private set; }

		/// <summary>
		/// The mark of the last portrait sent. While one is on its way there are two, because the
		/// one before it may still be on the card.
		/// </summary>
		public string Picture = "";

		/// <summary>
		/// The last few portraits that were on the card, the newest first. A copy that was made a
		/// while ago has one of these.
		/// </summary>
		private string older = "";

		/// <summary>A picture that the bridge has put on the card.</summary>
		public void Has(string picture)
		{
			Picture = picture;
			older = string.Join(' ', Marks(older).Prepend(picture).Distinct().Take(Remembered));
		}

		/// <summary>From now on, any of the last few portraits is the game's own.</summary>
		public void TakeOlder() => Picture = string.Join(' ', Marks(Picture).Concat(Marks(older)).Distinct());

		private static string[] Marks(string marks) => marks.Split(' ', StringSplitOptions.RemoveEmptyEntries);

		/// <summary>The mark of the last portrait that went beside a picture chosen in Sanctum.</summary>
		public string Beside = "";

		public List<string> Parts => parts.Keys.ToList();

		/// <summary>
		/// What was sent for a part by the time of an update. When that is too long ago to know,
		/// this is the last that was sent, so whatever else the card has counts as an edit.
		/// </summary>
		public string At(string part, int revision)
		{
			if (!parts.TryGetValue(part, out string marks))
				return Nothing;
			List<string[]> known = marks.Split(' ').Select(m => m.Split(':'))
				.Where(m => m.Length == 2 && int.TryParse(m[0], out _)).ToList();
			return (known.FirstOrDefault(m => int.Parse(m[0]) <= revision)
				?? (known.Count < Remembered ? null : known[0]))?[1] ?? Nothing;
		}

		/// <summary>Adds the next update, with what the card has for each part now.</summary>
		public void Add(IEnumerable<KeyValuePair<string, string>> marks)
		{
			Revision++;
			foreach (KeyValuePair<string, string> mark in marks)
				if (At(mark.Key, Revision) != mark.Value)
					parts[mark.Key] = string.Join(' ', (parts.TryGetValue(mark.Key, out string older) ? older.Split(' ')
						: Array.Empty<string>()).Prepend(Revision + ":" + mark.Value).Take(Remembered));
		}

		/// <summary>What was sent under one name counts for another from now on.</summary>
		public void Rename(string from, string to)
		{
			if (parts.Remove(from, out string marks))
				parts.TryAdd(to, marks);
		}

		// ---------- to and from the plugin's storage ----------

		public JsonObject ToJson()
		{
			JsonObject all = new JsonObject();
			foreach (KeyValuePair<string, string> part in parts)
				all[part.Key] = part.Value;
			return new JsonObject { ["revision"] = Revision, ["parts"] = all, ["picture"] = Picture, ["older"] = older,
				["beside"] = Beside };
		}

		public static CardHistory From(JsonNode stored)
		{
			CardHistory history = new CardHistory();
			if (!(stored is JsonObject all) || !(all["parts"] is JsonObject parts))
				return history;
			history.Revision = RevisionOf(all["revision"], MaxRevision) ?? 0;
			history.Picture = CardParts.TextOf(all["picture"]) ?? "";
			history.older = CardParts.TextOf(all["older"]) ?? "";
			history.Beside = CardParts.TextOf(all["beside"]) ?? "";
			foreach (KeyValuePair<string, JsonNode> part in parts)
				if (CardParts.TextOf(part.Value) is string marks)
					history.parts[part.Key] = marks;
			return history;
		}

		/// <summary>A number that some update up to the last one had, or null.</summary>
		public static int? RevisionOf(JsonNode node, int last) =>
			node is JsonValue value && value.TryGetValue(out int number) && number > 0 && number <= last ? number : (int?)null;
	}
}
