using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// A pawn as a Sanctum card. What Sanctum has a field for goes there, everything else becomes
	/// a custom field, all by the same rules:
	/// - Each fact is in one field only. What the game doesn't know stays empty, for the player to
	///   write: description, personality, temperament, likes.
	/// - A field is text, or a number when it is only a number.
	/// - Several names go on one line, with commas. Several things that each have something to say
	///   get a line each. A name and what it says always have a colon between them, see Entry().
	/// - A title is short, and the key is the same words. Titles, names and what they say start with
	///   a capital letter.
	/// It is read once, on the click. <see cref="CardParts"/> makes what comes from here safe for a
	/// card, and <see cref="CardStory"/> gives the fields to the model.
	/// </summary>
	internal class PawnCard
	{
		private const int MaxKey = 32;
		private const int MaxText = 20000;
		private const int MaxLabel = 200;

		private readonly Pawn pawn;
		private readonly Dictionary<string, string> labels = new Dictionary<string, string>();

		public CardParts Parts { get; } = new CardParts();
		public string ShortName { get; }
		public string Colony { get; }
		/// <summary>
		/// The same for this pawn in every save of this world, and nothing to anyone else: it is
		/// how the bridge finds the card again.
		/// </summary>
		public string Source { get; }
		/// <summary>What happened to the pawn, or null when the player keeps that in the game.</summary>
		public LogEvents Log { get; private set; }

		public PawnCard(Pawn pawn)
		{
			this.pawn = pawn;
			ShortName = Label(pawn.LabelShortCap);
			Colony = Label(Faction.OfPlayerSilentFail?.Name);
			Source = SourceOf(pawn);

			Part("name", Name);
			Part("basics", Basics);
			Part("belonging", Belonging);
			Part("looks", Looks);
			Part("backstory", Backstory);
			Part("traits", Traits);
			Part("skills", Skills);
			Part("abilities", Abilities);
			Part("genes", Genes);
			Part("records", Records);
			Parts.Minor = !LovinTab.IsAdult(pawn);
			Parts.Minors = PawnsFinder.All_AliveOrDead.Append(pawn)
				.Where(p => p.RaceProps.Humanlike && !LovinTab.IsAdult(p)).Select(SourceOf).ToHashSet();
			Part("lovin", Lovin);
			// Sanctum wants a name, whatever the player or a mod did to this one.
			if (Parts.Name.Length == 0)
			{
				Parts.AddLabel("name", pawn.def.defName);
				Parts.StandInName = true;
			}

			// Without it, the lorebook in Sanctum stays as it is, so nothing is lost.
			Part("log", () => Log = PawnLogs.For(pawn));
			Parts.AddText("creator_notes", Notes());
			Parts.AddTag("game", "RimWorld");
			Part("tags", Tags);
			Parts.AddStory(CardStory.Template);
		}

		/// <summary>What Sanctum calls a part of the card ("custom.traits"), in the player's words.</summary>
		public string PartLabel(string part)
		{
			if (labels.TryGetValue(part, out string label))
				return label;
			if (part.StartsWith("tag."))
				part = "tags";
			string key = part.StartsWith("field.") ? "BLSanctumBridge.Field." + part.Substring(6)
				: "BLSanctumBridge.Part." + part;
			return HasText(key) ? key.Translate().ToString() : part.Split('.').Last().Replace('_', ' ');
		}

		/// <summary>CanTranslate only knows the chosen language; Translate also falls back to English.</summary>
		internal static bool HasText(string key) =>
			key.CanTranslate() || LanguageDatabase.defaultLanguage.HaveTextForKey(key);

		/// <summary>The game's text without color tags and other markup.</summary>
		public static string Clean(string text) => Cut(text, MaxText);

		/// <summary>The same for names and titles, which are kept short.</summary>
		public static string Label(string text) => Cut(text, MaxLabel);

		private static string Cut(string text, int length)
		{
			if (text.NullOrEmpty())
				return "";
			text = text.StripTags().Trim();
			return text.Length <= length ? text : text.Substring(0, length - 3).TrimEnd() + "...";
		}

		/// <summary>The same in every save of this world. Never leaves the game as it is.</summary>
		public static string WorldId => Find.World.info.seedString + "|" + Find.World.info.persistentRandomValue;

		internal static string SourceOf(Pawn pawn)
		{
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(WorldId + "|" + pawn.ThingID));
			return "rw-" + Convert.ToHexString(hash, 0, 20).ToLowerInvariant();
		}

		// ---------- writing ----------

		/// <summary>
		/// One section. When a mod breaks it, the rest of the card still goes out, and a card that
		/// already has this section keeps it.
		/// </summary>
		private void Part(string name, Action read)
		{
			try
			{
				read();
			}
			catch (Exception e)
			{
				Parts.Incomplete = true;
				Verse.Log.Warning("[BL] Sanctum Bridge: left out part of the card (" + name + "): " + e);
			}
		}

		/// <summary>
		/// A key that is still free, for a custom field with this title. Titles are also what the
		/// player reads when a field keeps what was written in Sanctum.
		/// </summary>
		private string KeyFor(string key, string title)
		{
			key = FreeKey(key);
			labels["custom." + key] = title;
			return key;
		}

		/// <summary>A custom field. Nothing when it's empty.</summary>
		private void Text(string key, string value)
		{
			string title = Title(key);
			Parts.AddCustom(KeyFor(key, title), title, Clean(value));
		}

		private void Number(string key, string title, double value) =>
			Parts.AddCustom(KeyFor(key, title), title, value);

		/// <summary>One of Sanctum's own fields.</summary>
		private void Field(string key, string value) => Parts.AddField(key, Clean(value));

		private static string Title(string key) => ("BLSanctumBridge.Field." + key).Translate();

		/// <summary>A name and what there is to say about it, the same way everywhere.</summary>
		private static string Entry(string name, string about)
		{
			name = Label(name);
			// One line each, also when the game's text has several paragraphs.
			about = CardText.Label(Clean(about)).CapitalizeFirst();
			return about.Length == 0 ? name
				: "BLSanctumBridge.Entry".Translate(name, "\u0001").Resolve().Replace("\u0001", about);
		}

		private static string Names(IEnumerable<string> names) =>
			string.Join(", ", names.Select(Label).Where(n => n.Length > 0).Distinct());

		private static string Lines(IEnumerable<string> entries) => string.Join("\n", entries.Distinct());

		/// <summary>A key as Sanctum makes them: lowercase letters, digits and single underscores.</summary>
		private static string KeyOf(string text, string ending = "")
		{
			StringBuilder key = new StringBuilder();
			foreach (char c in text.ToLowerInvariant())
			{
				if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
					key.Append(c);
				else if (key.Length > 0 && key[key.Length - 1] != '_')
					key.Append('_');
			}
			int room = MaxKey - ending.Length;
			if (key.Length > room)
				key.Length = room;
			string result = key.ToString().Trim('_');
			return (result.Length > 0 ? result : "field") + ending;
		}

		private string FreeKey(string key)
		{
			string free = key;
			for (int n = 1; labels.ContainsKey("custom." + free); n++)
			{
				string number = n.ToString();
				free = key.Substring(0, Math.Min(key.Length, MaxKey - number.Length)).TrimEnd('_') + number;
			}
			return free;
		}

		// ---------- the bio ----------

		private void Name()
		{
			string full = ShortName, nick = "";
			if (pawn.Name is NameTriple name)
			{
				full = Label((name.First + " " + name.Last).Trim());
				nick = Label(name.Nick);
				Field("first_name", name.First);
				Field("last_name", name.Last);
			}
			Parts.AddLabel("name", full.Length > 0 ? full : ShortName);
			if (nick != full)
				Parts.AddLabel("nickname", nick);
		}

		private void Basics()
		{
			Gender gender = pawn.gender;
			// "34", and for a baby "2 quadrums", as the Bio tab says it.
			Field("age", pawn.ageTracker.AgeBiologicalYearsFloat.ToStringApproxAge());
			if (pawn.ageTracker.AgeChronologicalYears != pawn.ageTracker.AgeBiologicalYears)
				Number("chronological_age", Title("chronological_age"), pawn.ageTracker.AgeChronologicalYears);
			Text("born", "BLSanctumBridge.BirthDate".Translate(
				Find.ActiveLanguageWorker.OrdinalNumber(pawn.ageTracker.BirthDayOfSeasonZeroBased + 1),
				pawn.ageTracker.BirthQuadrum.Label(), pawn.ageTracker.BirthYear));
			Field("sex", gender.GetLabel().CapitalizeFirst());
			Parts.AddPronouns(Clean(gender.GetPronoun()), Clean(gender.GetObjective()), Clean(gender.GetPossessive()));
			Field("race", pawn.def.LabelCap);
			if (!pawn.story.title.NullOrEmpty())
				Text("colony_title", pawn.story.TitleCap);
			// The Bio tab says "archer chief" or "wild man" for people who are not of the colony.
			if (pawn.Faction == null || !pawn.Faction.IsPlayer)
				Text("kind", pawn.KindLabel.CapitalizeFirst());
			if (pawn.guest != null && (pawn.guest.IsPrisoner || pawn.guest.IsSlave))
				Text("status", ("BLSanctumBridge.Status." + (pawn.guest.IsPrisoner ? "Prisoner" : "Slave")).Translate());
		}

		private void Belonging()
		{
			if (pawn.Faction != null && !pawn.Faction.Hidden)
				Text("faction", pawn.Faction.Name);
			List<ExtraFaction> extra = new List<ExtraFaction>();
			QuestUtility.GetExtraFactionsFromQuestParts(pawn, extra);
			GuestUtility.GetExtraFactionsFromGuestStatus(pawn, extra);
			Text("other_factions", Lines(extra.Where(e => e.faction != null && e.faction != pawn.Faction)
				.Select(e => Entry(e.faction.Name, e.factionType.GetLabel()))));
			if (ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode && pawn.Ideo != null)
			{
				Text("ideoligion", pawn.Ideo.name);
				Precept_Role role = pawn.Ideo.GetRole(pawn);
				if (role != null)
					Text("ideoligion_role", role.LabelForPawn(pawn).CapitalizeFirst());
				Text("ideoligion_certainty", pawn.ideo.Certainty.ToStringPercent());
			}
			if (pawn.royalty != null)
				Text("royal_titles", Lines(pawn.royalty.AllTitlesInEffectForReading.Select(t =>
					Entry(t.def.GetLabelCapFor(pawn), "BLSanctumBridge.RoyalTitle".Translate(t.faction.Name,
						pawn.royalty.GetFavor(t.faction)).Resolve()))));
			// A slave is in the colony's faction, but still loyal to the one they come from.
			if (pawn.guest != null && !pawn.guest.Recruitable && pawn.HomeFaction is { Hidden: false, IsPlayer: false } home)
				Text("unwaveringly_loyal", home.Name);
			StringBuilder quests = new StringBuilder();
			QuestUtility.AppendInspectStringsFromQuestParts(quests, pawn);
			Text("quests", quests.ToString());
		}

		private void Looks()
		{
			Field("appearance", PawnLooks.Describe(pawn));
		}

		private void Backstory()
		{
			foreach (BackstoryDef story in pawn.story.AllBackstories)
				Text(story.slot == BackstorySlot.Childhood ? "childhood" : "adulthood",
					Entry(story.TitleCapFor(pawn.gender), About(story.description)));
		}

		private string About(string text) => text.NullOrEmpty() ? "" :
			Clean(text.Formatted(pawn.Named("PAWN")).AdjustedFor(pawn).Resolve());

		private void Traits()
		{
			Text("traits", Lines(pawn.story.traits.TraitsSorted
				.Select(t => Entry(TraitLabel(t), About(t.CurrentData.description)))));
			Text("incapable_of", Names(pawn.CombinedDisabledWorkTags.GetAllSelectedItems<WorkTags>()
				.Where(t => t != WorkTags.None).Select(t => t.LabelTranslated().CapitalizeFirst())));
		}

		/// <summary>The Bio tab grays out a trait that a gene holds back; here a word does that.</summary>
		private static string TraitLabel(Trait trait) => trait.Suppressed
			? "BLSanctumBridge.Suppressed".Translate(trait.LabelCap).ToString() : trait.LabelCap;

		private void Skills()
		{
			// The Bio tab has none of this for babies: "Skills develop later during childhood".
			if (pawn.DevelopmentalStage.Baby())
				return;
			List<string> passions = new List<string>();
			foreach (SkillRecord skill in pawn.skills.skills
				.OrderByDescending(s => s.def.listOrder))
			{
				if (skill.TotallyDisabled)
					continue;
				string label = Label(skill.def.skillLabel.CapitalizeFirst());
				Number(KeyOf(skill.def.defName, "_skill"), "BLSanctumBridge.SkillTitle".Translate(label), skill.GetLevel());
				if (skill.passion == Passion.None)
					continue;
				string passion = "BLSanctumBridge.Passion." + skill.passion;
				if (HasText(passion) || !IsAversion(skill))
					passions.Add(Entry(label, HasText(passion) ? passion.Translate().ToString() : ""));
			}
			Text("passions", Lines(passions));
			if (ModsConfig.IdeologyActive && pawn.story.favoriteColor != null)
				Text("favorite_color", pawn.story.favoriteColor.label.CapitalizeFirst());
		}

		/// <summary>
		/// Some mods have a "passion" for what someone can't stand. It helps no more than having none.
		/// </summary>
		private bool IsAversion(SkillRecord skill) => skill.LearnRateFactor(true) <= pawn.skills.skills
			.Where(s => s.passion == Passion.None).Select(s => s.LearnRateFactor(true))
			.DefaultIfEmpty(SkillRecord.LearnFactorPassionNone).Min();

		private void Abilities()
		{
			if (pawn.abilities != null)
				Text("abilities", Names(pawn.abilities.AllAbilitiesForReading.Where(a => a.def.showOnCharacterCard)
					.OrderBy(a => a.def.level).ThenBy(a => a.def.EntropyGain).Select(a => a.def.LabelCap.ToString())));
		}

		private bool IsBaseliner => !ModsConfig.BiotechActive || pawn.genes == null
			|| !pawn.genes.UniqueXenotype && pawn.genes.Xenotype == XenotypeDefOf.Baseliner;

		/// <summary>For finding people in Sanctum. "Baseliner" says little there, so that is "Human".</summary>
		private void Tags()
		{
			Parts.AddTag("xenotype", Label(IsBaseliner ? pawn.def.LabelCap.ToString() : pawn.genes.XenotypeLabelCap));
			if (pawn.gender != Gender.None)
				Parts.AddTag("gender", Label(pawn.gender.GetLabel().CapitalizeFirst()));
		}

		private void Genes()
		{
			if (!ModsConfig.BiotechActive || pawn.genes == null)
				return;
			// A baseliner is just a person, with nothing to say about it.
			if (!IsBaseliner)
				Text("xenotype", Entry(pawn.genes.XenotypeLabelCap, pawn.genes.UniqueXenotype ? "" :
					pawn.genes.Xenotype.descriptionShort ?? pawn.genes.Xenotype.description));
			Text("genes", Names(pawn.genes.GenesListForReading.Where(g => g.Active && !IsLook(g.def))
				.Select(g => g.LabelCap)));
		}

		/// <summary>
		/// A gene that only gives a build or a color, which the appearance has. Children have no build
		/// of their own yet, and babies no hair.
		/// </summary>
		private bool IsLook(GeneDef gene)
		{
			if (gene.endogeneCategory == EndogeneCategory.Melanin)
				return true;
			if (gene.bodyType != null)
				return pawn.DevelopmentalStage.Adult();
			bool hair = gene.endogeneCategory == EndogeneCategory.HairColor || gene.hairColorOverride != null;
			return (hair ? !pawn.DevelopmentalStage.Baby() : gene.skinColorOverride != null)
				&& gene.biostatCpx == 0 && gene.biostatMet == 0;
		}

		/// <summary>The Records tab of the info card, a field for each of its columns, without the zeros.</summary>
		private void Records()
		{
			List<string> time = new List<string>(), misc = new List<string>();
			foreach (RecordDef record in DefDatabase<RecordDef>.AllDefsListForReading.OrderBy(r => r.displayOrder))
			{
				if (record.type == RecordType.Time)
				{
					int ticks = pawn.records.GetAsInt(record);
					if (ticks >= GenTicks.TicksPerRealSecond)
						time.Add(Entry(record.LabelCap, ticks.ToStringTicksToPeriod()));
					continue;
				}
				string number = pawn.records.GetValue(record).ToString("0.##");
				if (number != "0")
					misc.Add(Entry(record.LabelCap, number));
			}
			Text("records_time", Lines(time));
			Text("records_misc", Lines(misc));
		}

		/// <summary>One field for each line of the Lovin' tab.</summary>
		private void Lovin()
		{
			foreach ((string key, object value) in LovinTab.Read(pawn))
				if (value is int number)
					Number(key, Title(key), number);
				else
					Text(key, ((string)value).CapitalizeFirst());
		}

		private string Notes()
		{
			Vector2 at = pawn.Tile.Valid ? Find.WorldGrid.LongLatOf(pawn.Tile) : Vector2.zero;
			string date = GenDate.DateFullStringAt(GenTicks.TicksAbs, at);
			return Clean("BLSanctumBridge.Notes".Translate(Colony, date));
		}
	}
}
