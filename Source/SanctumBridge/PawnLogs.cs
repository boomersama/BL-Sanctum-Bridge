using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// Remembers what the Log tab says about the people of the colony, in the save. The game only
	/// keeps the last 150 interactions of the whole colony and some 20 battles, so this reads the
	/// new ones a few times an hour. It also has prisoners, and anyone who was sent to Sanctum.
	///
	/// An interaction is one event, and so is a battle, once it is over. They are kept as text: the
	/// people in them change their names, or are gone for good.
	/// </summary>
	public class PawnLogs : GameComponent
	{
		private const int Interval = 250;
		/// <summary>The most lines of a battle that are worth telling. A hunt has less to say.</summary>
		private const int MaxLines = 12, MaxHuntLines = 3;
		/// <summary>A growth vat ages someone this much faster than the calendar.</summary>
		private const int FastestAging = 20;

		/// <summary>By the pawn's number, which is never used again.</summary>
		private readonly Dictionary<int, LogEvents> logs = new Dictionary<int, LogEvents>();
		/// <summary>The number of the last interaction that was read.</summary>
		private int lastEntry = -1;
		/// <summary>The tick up to which battles that are over were read.</summary>
		private int lastBattles = -1;
		/// <summary>
		/// The battles that were still going on the last time. When one ends can move back: the lines
		/// about an animal go when it is butchered.
		/// </summary>
		private readonly HashSet<Battle> goingOn = new HashSet<Battle>();
		/// <summary>
		/// The numbers of lines about battles that go on, which are in the logs already: see
		/// <see cref="BeforeLinesGo"/>.
		/// </summary>
		private HashSet<int> told = new HashSet<int>();
		/// <summary>
		/// When the last of those battles is over for the game. It doesn't look at the lines that are
		/// left: until then, whoever fought in one goes on in the same battle.
		/// </summary>
		private int toldUntil = -1;

		/// <summary>The game makes one for every save, also for those from before this mod.</summary>
		public PawnLogs(Game game)
		{
		}

		public override void GameComponentTick()
		{
			if (Find.TickManager.TicksGame % Interval == 0 && SanctumBridgeMod.Settings.logs)
				CatchUp();
		}

		/// <summary>
		/// What happened to a pawn, with the day and the names for Sanctum. Null when the player has
		/// turned this off.
		/// </summary>
		internal static LogEvents For(Pawn pawn)
		{
			PawnLogs all = Current.Game?.GetComponent<PawnLogs>();
			if (all == null || !SanctumBridgeMod.Settings.logs)
				return null;
			all.CatchUp();
			if (!all.logs.ContainsKey(pawn.thingIDNumber))
				all.Begin(pawn);
			LogEvents log = all.logs[pawn.thingIDNumber].Copy();
			// What is going on right now, too. The next update has all of it.
			foreach (Battle battle in Find.BattleLog.Battles.Where(b => !all.IsOver(b)))
				all.Read(battle, pawn, log);
			string name = PawnCard.Label(pawn.LabelShortCap);
			log.Now = GenTicks.TicksAbs;
			log.Today = "BLSanctumBridge.Log.Today".Translate(DateOf(log.Now, pawn));
			log.Title = "BLSanctumBridge.Log.Title".Translate(name);
			log.About = "BLSanctumBridge.Log.About".Translate(name);
			return log;
		}

		// ---------- reading the game's log ----------

		private void CatchUp()
		{
			List<LogEntry> entries = Find.PlayLog.AllEntries;
			// The newest come first.
			for (int i = entries.Count - 1; i >= 0; i--)
			{
				if (entries[i].LogID <= lastEntry)
					continue;
				foreach (Pawn pawn in entries[i].GetConcerns().OfType<Pawn>().Distinct().ToList())
					if (logs.TryGetValue(pawn.thingIDNumber, out LogEvents log))
						Read(entries[i], pawn, log);
			}
			foreach (LogEntry entry in entries)
				lastEntry = Math.Max(lastEntry, entry.LogID);

			List<Battle> battles = Find.BattleLog.Battles;
			foreach (Battle battle in battles)
				if (!IsOver(battle))
					goingOn.Add(battle);
				else if (IsNew(battle))
				{
					Tell(battle);
					goingOn.Remove(battle);
					// Someone who joins the colony later gets all of it.
					told.ExceptWith(battle.Entries.Select(e => e.LogID));
				}
			lastBattles = GenTicks.TicksAbs;
			// One that became part of another isn't on the list any more.
			if (goingOn.Count > 0)
				goingOn.RemoveWhere(b => !battles.Contains(b));
			else if (told.Count > 0)
				told.Clear();

			// The game uses these lists again while a line is read, so this needs its own.
			foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction
				.Concat(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony).ToList())
				if (pawn.RaceProps.Humanlike && !logs.ContainsKey(pawn.thingIDNumber))
					Begin(pawn);
		}

		/// <summary>Someone new, with what the game still knows about them.</summary>
		private void Begin(Pawn pawn)
		{
			LogEvents log = logs[pawn.thingIDNumber] = new LogEvents { Since = GenTicks.TicksAbs };
			foreach (LogEntry entry in Find.PlayLog.AllEntries.Where(e => e.LogID <= lastEntry && e.Concerns(pawn)))
				Read(entry, pawn, log);
			foreach (Battle battle in Find.BattleLog.Battles)
				Read(battle, pawn, log, !IsOver(battle));
		}

		/// <summary>Whether a battle that is over still has to be read.</summary>
		private bool IsNew(Battle battle) => goingOn.Contains(battle) || EndOf(battle) > lastBattles;

		/// <summary>Puts what isn't there yet of a battle in the logs of everyone who was part of it.</summary>
		private void Tell(Battle battle)
		{
			foreach (Pawn pawn in ConcernsOf(battle).ToList())
				if (logs.TryGetValue(pawn.thingIDNumber, out LogEvents log))
					Read(battle, pawn, log);
			told.UnionWith(battle.Entries.Select(e => e.LogID));
		}

		/// <summary>
		/// The game drops an animal's lines when nothing is left of it, and that can be before the
		/// battle is over. So the logs get what there is by then, and the rest as another event.
		/// </summary>
		internal static void BeforeLinesGo(Pawn gone) => Guarded(gone, () =>
		{
			PawnLogs all = Current.Game?.GetComponent<PawnLogs>();
			if (all == null || !SanctumBridgeMod.Settings.logs)
				return;
			foreach (Battle battle in Find.BattleLog.Battles.Where(b => b.Concerns(gone) && (!all.IsOver(b) || all.IsNew(b))).ToList())
			{
				all.toldUntil = Math.Max(all.toldUntil, EndOf(battle));
				all.Tell(battle);
				all.goingOn.Add(battle);
			}
		});

		private static int EndOf(Battle battle) =>
			battle.Entries.Count == 0 ? -1 : battle.Entries[0].Tick + Battle.TicksForBattleExit;

		private bool IsOver(Battle battle)
		{
			int now = GenTicks.TicksAbs;
			return EndOf(battle) <= now && (toldUntil <= now || !battle.Entries.Any(e => told.Contains(e.LogID)));
		}

		private static IEnumerable<Pawn> ConcernsOf(Battle battle) =>
			battle.Entries.SelectMany(e => e.GetConcerns()).OfType<Pawn>().Distinct();

		/// <summary>One line, or one battle, that can't be read is no reason to go without the others.</summary>
		private static void Guarded(object what, Action read)
		{
			try
			{
				read();
			}
			catch (Exception e)
			{
				Log.WarningOnce("[BL] Sanctum Bridge: left something out of a pawn's log (" + what.GetType() + "): " + e,
					what.GetType().FullName.GetHashCode() ^ 0x53424c47);
			}
		}

		// ---------- interactions ----------

		private static readonly AccessTools.FieldRef<PlayLogEntry_Interaction, InteractionDef> KindOfTwo =
			AccessTools.FieldRefAccess<PlayLogEntry_Interaction, InteractionDef>("intDef");
		private static readonly AccessTools.FieldRef<PlayLogEntry_InteractionSinglePawn, InteractionDef> KindOfOne =
			AccessTools.FieldRefAccess<PlayLogEntry_InteractionSinglePawn, InteractionDef>("intDef");

		private static void Read(LogEntry entry, Pawn pawn, LogEvents log) => Guarded(entry, () =>
		{
			// A mod can have a kind of its own. Who knows what is in there.
			InteractionDef kind = entry switch
			{
				PlayLogEntry_Interaction two => KindOfTwo(two),
				PlayLogEntry_InteractionSinglePawn one => KindOfOne(one),
				_ => null
			};
			List<Pawn> others = entry.GetConcerns().OfType<Pawn>().Where(p => p != pawn).Distinct().ToList();
			if (kind == null || (entry is PlayLogEntry_Interaction && others.Count == 0))
				return;
			List<Pawn> people = others.Append(pawn).Where(p => p.RaceProps.Humanlike).ToList();
			string text = PawnCard.Clean(entry.ToGameStringFromPOV(pawn)), what = WithoutNames(entry, text);
			// Everything goes along at any age, but for this. Nobody under 18 is ever part of it.
			bool sex = IsSex(kind, what), adults = sex || IsRomance(kind, what);
			if (adults && !people.All(p => WasAdult(p, entry.Tick)))
				return;
			LogEvent happened = Event(pawn, others, entry.Tick, entry.LogID + "|" + kind.defName, kind.LabelCap, text);
			happened.Everyday = IsEveryday(kind) || others.Any(p => !p.RaceProps.Humanlike);
			happened.Adults = adults;
			happened.Explicit = sex;
			if (adults)
				happened.People = people.Select(PawnCard.SourceOf).ToList();
			Add(log, happened);
		});

		/// <summary>Mods that are all about sex, whatever their interactions are called.</summary>
		private static readonly string[] AdultMods = { "RCP.Lovin", "rim.job.world" };

		private static bool IsSex(InteractionDef kind, string text)
		{
			// The game's own lines can be about it, too, and mods add to them. Its names are not: in
			// Japanese, a romance attempt is called what it calls seduction.
			if (Subjects.IsSex(text) || IsFromMod(kind) && Subjects.IsSex(NameOf(kind)))
				return true;
			ModMetaData mod = IsFromMod(kind) ? kind.modContentPack?.ModMetaData : null;
			return mod != null && AdultMods.Any(id => mod.SamePackageId(id, true)
				|| mod.Dependencies.Any(d => id.Equals(d.packageId, StringComparison.OrdinalIgnoreCase)));
		}

		/// <summary>The game's own that are about romance, in any language. Mods give some of them a worker of their own.</summary>
		private static readonly string[] Romances = { "RomanceAttempt", "MarriageProposal", "Breakup", "WordOfLove" };

		private static bool IsRomance(InteractionDef kind, string text) => kind.Worker is InteractionWorker_RomanceAttempt
			|| kind.Worker is InteractionWorker_MarriageProposal || kind.Worker is InteractionWorker_Breakup
			|| Romances.Contains(kind.defName) || Subjects.IsRomance(IsFromMod(kind) ? NameOf(kind) : "", text);

		private static bool IsFromMod(InteractionDef kind) => kind.modContentPack?.IsOfficialMod != true;

		private static string NameOf(InteractionDef kind) =>
			Subjects.WordsOf(kind.defName + " " + kind.label + " " + kind.Worker.GetType().Name);

		/// <summary>Whether someone was 18 at the time, by both ages, however they grew up.</summary>
		private static bool WasAdult(Pawn pawn, int tick)
		{
			long since = (long)Math.Max(0, GenTicks.TicksAbs - tick) * FastestAging;
			long then = Math.Min(pawn.ageTracker.AgeBiologicalTicks, pawn.ageTracker.AgeChronologicalTicks) - since;
			return LovinTab.IsAdult(pawn) && then >= (long)LovinTab.MinimumAge * GenDate.TicksPerYear;
		}

		/// <summary>What happens every day, to everyone, and says little about anyone.</summary>
		private static bool IsEveryday(InteractionDef kind) => kind.Worker is InteractionWorker_Chitchat
			|| kind == InteractionDefOf.BuildRapport || kind == InteractionDefOf.ReduceWill
			|| kind == InteractionDefOf.Suppress || kind == InteractionDefOf.BabyPlay
			|| kind.defName.StartsWith("Lesson", StringComparison.Ordinal) || Subjects.IsSmallTalk(NameOf(kind));

		// ---------- battles ----------

		/// <param name="old">Reads what the logs have already, for someone new, and not the rest.</param>
		private void Read(Battle battle, Pawn pawn, LogEvents log, bool old = false) => Guarded(battle, () =>
		{
			List<LogEntry> lines = Enumerable.Reverse(battle.Entries).Where(e => told.Contains(e.LogID) == old)
				.Where(e => e.GetType().Assembly == typeof(LogEntry).Assembly && e.Concerns(pawn) && e.ShowInCompactView()).ToList();
			if (lines.Count == 0)
				return;
			List<Pawn> others = lines.SelectMany(e => e.GetConcerns()).OfType<Pawn>().Where(p => p != pawn).Distinct().ToList();
			// Everyone has their own part in it, so this isn't the same event as in the others' logs. A
			// battle can become part of another, but its lines keep their numbers.
			LogEntry first = lines[0];
			bool hunt = others.Count > 0 && others.All(IsGame) && !lines.Any(e => IsFallOf(e, pawn))
				&& !battle.Entries.Any(IsBite);
			lines = lines.OrderByDescending(e => e is BattleLogEntry_StateTransition).Where(e => CanBeTold(e, pawn))
				.Take(hunt ? MaxHuntLines : MaxLines).OrderBy(e => lines.IndexOf(e)).ToList();
			string name;
			// This draws from the game's dice when the battle has no name yet.
			Rand.PushState(Gen.HashCombineInt(battle.CreationTimestamp, battle.Entries.Count));
			try
			{
				name = battle.GetName();
			}
			finally
			{
				Rand.PopState();
			}
			LogEvent happened = Event(pawn, others, first.Tick, first.LogID + "|" + pawn.ThingID, name,
				string.Join(" ", lines.Select(e => e.ToGameStringFromPOV(pawn).CapitalizeFirst())), false);
			happened.Everyday = hunt;
			Add(log, happened);
		});

		private static readonly AccessTools.FieldRef<LogEntry_DamageResult, List<BodyPartRecord>> Damaged =
			AccessTools.FieldRefAccess<LogEntry_DamageResult, List<BodyPartRecord>>("damagedParts");
		private static readonly AccessTools.FieldRef<BattleLogEntry_StateTransition, BodyPartRecord> Culprit =
			AccessTools.FieldRefAccess<BattleLogEntry_StateTransition, BodyPartRecord>("culpritTargetPart");
		private static readonly AccessTools.FieldRef<BattleLogEntry_StateTransition, BodyPartRecord> CulpritHediff =
			AccessTools.FieldRefAccess<BattleLogEntry_StateTransition, BodyPartRecord>("culpritHediffTargetPart");

		private static IEnumerable<BodyPartRecord> PartsOf(LogEntry entry) => (entry switch
		{
			LogEntry_DamageResult hit => Damaged(hit),
			BattleLogEntry_StateTransition fall => new List<BodyPartRecord> { Culprit(fall), CulpritHediff(fall) },
			_ => null
		})?.Where(p => p != null) ?? Enumerable.Empty<BodyPartRecord>();

		/// <summary>
		/// Mods give everyone private parts, children too. Nobody is told that a child was hit there, or
		/// did that to someone.
		/// </summary>
		private static bool CanBeTold(LogEntry entry, Pawn pawn) =>
			entry.GetConcerns().OfType<Pawn>().All(p => !p.RaceProps.Humanlike || WasAdult(p, entry.Tick))
			|| !PartsOf(entry).Any(p => Subjects.IsPrivate(Subjects.WordsOf(p.def.defName)))
				&& !Subjects.IsPrivate(WithoutNames(entry, entry.ToGameStringFromPOV(pawn)));

		/// <summary>Insects have a faction of their own.</summary>
		private static bool IsGame(Pawn pawn) => pawn.RaceProps.Animal && (pawn.Faction == null || pawn.Faction.IsPlayer);

		/// <summary>
		/// A deer that never had a chance is no news. An animal that goes for a person or for one of
		/// their animals is, even if it is the colony's own.
		/// </summary>
		private static bool IsBite(LogEntry entry)
		{
			if (!(entry is BattleLogEntry_MeleeCombat))
				return false;
			// Who hits comes first.
			List<Pawn> two = entry.GetConcerns().OfType<Pawn>().ToList();
			return two.Count == 2 && two[0].RaceProps.Animal && (two[1].RaceProps.Humanlike || two[1].Faction != null);
		}

		/// <summary>Whether a line says that someone went down or died.</summary>
		private static bool IsFallOf(LogEntry entry, Pawn pawn) => entry is BattleLogEntry_StateTransition
			&& entry.IconFromPOV(pawn) is { } icon && (icon == LogEntry.Downed || icon == LogEntry.Skull);

		// ---------- writing ----------

		private static void Add(LogEvents log, LogEvent happened)
		{
			if (happened.Text.Length > 0)
				log.Add(happened);
		}

		private static LogEvent Event(Pawn pawn, List<Pawn> others, int tick, string id, string label, string text,
			bool withNames = true)
		{
			string with = others.Select(p => PawnCard.Label(p.LabelShortCap)).Distinct().Take(3).ToCommaList();
			label = PawnCard.Label(label).CapitalizeFirst();
			return new LogEvent
			{
				Id = IdOf(tick + "|" + id),
				Tick = tick,
				Date = DateOf(tick, pawn),
				Label = withNames && with.Length > 0 ? "BLSanctumBridge.Log.With".Translate(label, with).ToString() : label,
				Text = PawnCard.Clean(text),
				Keys = (others.Count > 0 ? others : new List<Pawn> { pawn }).SelectMany(NamesOf).Distinct().Take(20).ToList()
			};
		}

		/// <summary>What someone goes by in a chat.</summary>
		private static IEnumerable<string> NamesOf(Pawn pawn)
		{
			yield return PawnCard.Label(pawn.Name?.ToStringShort ?? pawn.KindLabel);
			if (pawn.Name is NameTriple name)
				yield return PawnCard.Label(name.First);
		}

		/// <summary>Whatever the log can call someone.</summary>
		private static string WithoutNames(LogEntry entry, string text) =>
			Subjects.Without(entry.GetConcerns().OfType<Pawn>().SelectMany(AllNamesOf), text);

		private static IEnumerable<string> AllNamesOf(Pawn pawn) => pawn.Name is NameTriple name
			? new[] { pawn.LabelShort, name.First, name.Nick, name.Last } : new[] { pawn.LabelShort };

		/// <summary>The same in every save of this world, and says nothing about it.</summary>
		private static string IdOf(string what) => Convert.ToHexString(SHA256.HashData(
			Encoding.UTF8.GetBytes(PawnCard.WorldId + "|" + what)), 0, 10).ToLowerInvariant();

		private static string DateOf(int tick, Pawn pawn) => GenDate.DateFullStringAt(tick,
			pawn.Tile.Valid ? Find.WorldGrid.LongLatOf(pawn.Tile) : Vector2.zero);

		// ---------- the save ----------

		public override void ExposeData()
		{
			Scribe_Values.Look(ref lastEntry, "lastEntry", -1);
			Scribe_Values.Look(ref lastBattles, "lastBattles", -1);
			Scribe_Values.Look(ref toldUntil, "toldUntil", -1);
			if (Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars)
				return;
			Scribe_Collections.Look(ref told, "told", LookMode.Value);
			told ??= new HashSet<int>();
			List<Saved> pawns = logs.Select(l => new Saved { Pawn = l.Key, Log = l.Value }).ToList();
			Scribe_Collections.Look(ref pawns, "pawns", LookMode.Deep);
			if (Scribe.mode != LoadSaveMode.LoadingVars)
				return;
			logs.Clear();
			foreach (Saved saved in pawns ?? new List<Saved>())
				if (saved != null)
					logs[saved.Pawn] = saved.Log;
		}

		/// <summary>
		/// Forgets those who are gone for good, a year after their last event. Someone in a grave
		/// isn't on the game's lists either, and may be back.
		/// </summary>
		public override void FinalizeInit()
		{
			HashSet<int> there = PawnsFinder.All_AliveOrDead.Select(p => p.thingIDNumber).ToHashSet();
			int now = GenTicks.TicksAbs;
			logs.RemoveAll(l => !there.Contains(l.Key)
				&& now - Math.Max(l.Value.Since, l.Value.All.Count == 0 ? 0 : l.Value.All.Last().Tick) > GenDate.TicksPerYear);
		}

		/// <summary>One pawn's log in the save, packed: it is a lot of text that is much the same.</summary>
		public class Saved : IExposable
		{
			internal int Pawn;
			internal LogEvents Log = new LogEvents();

			public void ExposeData()
			{
				if (Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars)
					return;
				Scribe_Values.Look(ref Pawn, "pawn");
				Scribe_Values.Look(ref Log.Since, "since");
				Scribe_Values.Look(ref Log.LostEveryday, "lostEveryday", -1);
				Scribe_Values.Look(ref Log.LostOther, "lostOther", -1);
				byte[] events = Scribe.mode == LoadSaveMode.Saving ? Encoding.UTF8.GetBytes(Log.Pack()) : null;
				DataExposeUtility.LookByteArray(ref events, "events");
				if (Scribe.mode == LoadSaveMode.LoadingVars && events != null)
					Log.Unpack(Encoding.UTF8.GetString(events));
			}
		}
	}
}
