using System;
using System.Collections.Generic;
using System.Linq;

namespace SanctumBridge
{
	/// <summary>One thing that happened to a pawn, in the words of the game's log.</summary>
	internal class LogEvent
	{
		private const char Between = '\u001f', BetweenKeys = '\u001d';

		/// <summary>The same for everyone it says the same of, and in no other world.</summary>
		public string Id = "";
		/// <summary>When it happened, in ticks since the year 5500. Its place among all other events.</summary>
		public int Tick;
		public string Date = "";
		/// <summary>What kind of thing it is, such as "Insult (Kit)".</summary>
		public string Label = "";
		public string Text = "";
		/// <summary>What brings it up in a chat: the names of the others.</summary>
		public List<string> Keys = new List<string>();
		/// <summary>Small talk, training animals, a hunt. There is a lot of it, and little to say about it.</summary>
		public bool Everyday;
		/// <summary>Romance, and everything from mods. Nobody under 18 was part of it.</summary>
		public bool Adults;
		/// <summary>From a mod, so nobody knows how explicit it is. Those are for adults, too.</summary>
		public bool Explicit;
		/// <summary>
		/// Everyone who was part of something for adults, by <see cref="PawnCard.Source"/>. They can
		/// be under 18 later on: the game has ways to make people younger.
		/// </summary>
		public List<string> People = new List<string>();

		public string Pack() => string.Join(Between, Id, Tick.ToString(),
			(Everyday ? "e" : "") + (Adults ? "a" : "") + (Explicit ? "x" : ""), Date, Label, Text,
			string.Join(BetweenKeys, Keys), string.Join(BetweenKeys, People));

		/// <summary>An event from <see cref="Pack"/>, or null when it isn't one.</summary>
		public static LogEvent Unpack(string packed)
		{
			string[] all = packed.Split(Between);
			return all.Length != 8 || all[0].Length == 0 || !int.TryParse(all[1], out int tick) ? null : new LogEvent
			{
				Id = all[0],
				Tick = tick,
				Everyday = all[2].Contains('e'),
				Adults = all[2].Contains('a'),
				Explicit = all[2].Contains('x'),
				Date = all[3],
				Label = all[4],
				Text = all[5],
				Keys = all[6].Split(BetweenKeys, StringSplitOptions.RemoveEmptyEntries).ToList(),
				People = all[7].Split(BetweenKeys, StringSplitOptions.RemoveEmptyEntries).ToList()
			};
		}
	}

	/// <summary>
	/// Everything the mod remembers about one pawn, the oldest first. There is room for a few
	/// years. What falls off the end is still in Sanctum when it was sent before.
	/// </summary>
	internal class LogEvents
	{
		private const char Between = '\u001e';
		public const int MaxEveryday = 200, MaxOther = 1000;

		public readonly List<LogEvent> All = new List<LogEvent>();

		/// <summary>Everything that happened after this tick is here, unless it fell off the end.</summary>
		public int Since;
		/// <summary>The ticks of the last events that fell off the end.</summary>
		public int LostEveryday = -1, LostOther = -1;

		// Only for the way to Sanctum.
		/// <summary>The tick in the game.</summary>
		public int Now;
		/// <summary>What the first entry says: the date, and how to read the others.</summary>
		public string Today = "";
		/// <summary>The name and the description of a new lorebook.</summary>
		public string Title = "", About = "";

		/// <summary>Adds an event. One that is there already changes: a battle can go on.</summary>
		public void Add(LogEvent happened)
		{
			All.RemoveAll(e => e.Id == happened.Id);
			int at = All.Count;
			while (at > 0 && All[at - 1].Tick > happened.Tick)
				at--;
			All.Insert(at, happened);
			if (All.Count(e => e.Everyday == happened.Everyday) <= (happened.Everyday ? MaxEveryday : MaxOther))
				return;
			LogEvent oldest = All.First(e => e.Everyday == happened.Everyday);
			All.Remove(oldest);
			if (happened.Everyday)
				LostEveryday = Math.Max(LostEveryday, oldest.Tick);
			else
				LostOther = Math.Max(LostOther, oldest.Tick);
		}

		/// <summary>
		/// Whether something that isn't here has never happened: the player went back to an earlier
		/// save, and things took another turn.
		/// </summary>
		public bool NeverHappened(int tick, bool everyday) =>
			tick > Now || tick > Math.Max(Since, everyday ? LostEveryday : LostOther);

		public string Pack() => string.Join(Between, All.Select(e => e.Pack()));

		public void Unpack(string packed)
		{
			All.Clear();
			All.AddRange(packed.Split(Between).Select(LogEvent.Unpack).Where(e => e != null));
		}

		public LogEvents Copy()
		{
			LogEvents copy = new LogEvents { Since = Since, LostEveryday = LostEveryday, LostOther = LostOther };
			copy.All.AddRange(All);
			return copy;
		}
	}
}
