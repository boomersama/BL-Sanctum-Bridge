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
	/// A pawn as a Sanctum card. What Sanctum has a field for goes there, everything else on the
	/// Bio tab becomes a custom field. The description points at the fields ({{char::age}}), so
	/// it follows along when one of them changes in Sanctum. It is read once, on the click.
	/// <see cref="CardParts"/> makes what comes from here safe for a card.
	/// </summary>
	internal class PawnCard
	{
		private const int MaxKey = 32;
		private const int MaxText = 20000;
		private const int MaxLabel = 200;

		private readonly Pawn pawn;
		private readonly Dictionary<string, string> labels = new Dictionary<string, string>();
		private readonly StringBuilder description = new StringBuilder();

		public CardParts Parts { get; } = new CardParts();
		public string ShortName { get; }
		public string Colony { get; }
		/// <summary>
		/// The same for this pawn in every save of this world, and nothing to anyone else: it is
		/// how the bridge finds the card again.
		/// </summary>
		public string Source { get; }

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
			Part("lovin", Lovin);
			// Sanctum wants a name, whatever the player or a mod did to this one.
			if (Parts.Name.Length == 0)
			{
				Parts.AddLabel("name", pawn.def.defName);
				Parts.StandInName = true;
			}

			Parts.AddText("description", description.ToString());
			Parts.AddText("creator_notes", Notes());
			Parts.AddTags("RimWorld");
		}

		/// <summary>What Sanctum calls a part of the card ("custom.traits"), in the player's words.</summary>
		public string PartLabel(string part)
		{
			if (labels.TryGetValue(part, out string label))
				return label;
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

		/// <summary>The same for a name or label that goes right into one of the card's texts.</summary>
		private static string NoBraces(string text) => CardText.NoBraces(Clean(text));

		private static string Cut(string text, int length)
		{
			if (text.NullOrEmpty())
				return "";
			text = text.StripTags().Trim();
			return text.Length <= length ? text : text.Substring(0, length - 3).TrimEnd() + "...";
		}

		private static string SourceOf(Pawn pawn)
		{
			WorldInfo world = Find.World.info;
			string id = world.seedString + "|" + world.persistentRandomValue + "|" + pawn.ThingID;
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(id));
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
				Log.Warning("[BL] Sanctum Bridge: left out part of the card (" + name + "): " + e);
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

		/// <summary>A custom field with text, and its line in the description. Nothing when it's empty.</summary>
		private void Text(string key, string value, bool describe = true)
		{
			string title = Title(key);
			key = KeyFor(key, title);
			if (Parts.AddCustom(key, title, Clean(value)) && describe)
				Line(title, Macro(key));
		}

		private void List(string key, IEnumerable<string> values, bool describe = true)
		{
			string title = Title(key);
			key = KeyFor(key, title);
			if (Parts.AddCustom(key, title, values.Select(Clean)) && describe)
				Line(title, Macro(key));
		}

		/// <summary>One of Sanctum's own fields, and its line in the description.</summary>
		private void Field(string key, string value, bool describe = true)
		{
			if (Parts.AddField(key, Clean(value)) && describe)
				Line(Title(key), Macro(key));
		}

		private void Line(string title, string text) =>
			description.Append("BLSanctumBridge.Line".Translate(title, "\u0001").Resolve().Replace("\u0001", text)).Append('\n');

		private static string Title(string key) => ("BLSanctumBridge.Field." + key).Translate();

		private static string Macro(string key) => "{{char::" + key + "}}";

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
				Field("first_name", NoBraces(name.First), describe: false);
				Field("last_name", NoBraces(name.Last), describe: false);
			}
			Parts.AddLabel("name", full.Length > 0 ? full : ShortName);
			if (nick != full)
				Parts.AddLabel("nickname", nick);
			Line(Title("name"), NoBraces(pawn.Name?.ToStringFull ?? ShortName));
		}

		private void Basics()
		{
			Gender gender = pawn.gender;
			// "34", and for a baby "2 quadrums", as the Bio tab says it.
			Field("age", pawn.ageTracker.AgeBiologicalYearsFloat.ToStringApproxAge());
			if (pawn.ageTracker.AgeChronologicalYears != pawn.ageTracker.AgeBiologicalYears)
				Text("chronological_age", pawn.ageTracker.AgeChronologicalYears.ToString());
			Text("born", "BLSanctumBridge.BirthDate".Translate(
				Find.ActiveLanguageWorker.OrdinalNumber(pawn.ageTracker.BirthDayOfSeasonZeroBased + 1),
				pawn.ageTracker.BirthQuadrum.Label(), pawn.ageTracker.BirthYear), describe: false);
			Field("sex", gender.GetLabel().CapitalizeFirst());
			Parts.AddPronouns(Clean(gender.GetPronoun()), Clean(gender.GetObjective()), Clean(gender.GetPossessive()));
			string race = pawn.def.LabelCap;
			if (ModsConfig.BiotechActive && pawn.genes != null)
				race = "BLSanctumBridge.RaceXenotype".Translate(race, pawn.genes.XenotypeLabel);
			Field("race", race);
			if (!pawn.story.title.NullOrEmpty())
				Text("colony_title", pawn.story.TitleCap);
			// The Bio tab says "archer chief" and the like for people of other factions.
			if (pawn.Faction != null && !pawn.Faction.IsPlayer)
				Text("kind", pawn.KindLabel.CapitalizeFirst());
		}

		private void Belonging()
		{
			if (pawn.Faction != null && !pawn.Faction.Hidden)
				Text("faction", pawn.Faction.Name);
			List<ExtraFaction> extra = new List<ExtraFaction>();
			QuestUtility.GetExtraFactionsFromQuestParts(pawn, extra);
			GuestUtility.GetExtraFactionsFromGuestStatus(pawn, extra);
			List("other_factions", extra.Where(e => e.faction != null && e.faction != pawn.Faction)
				.Select(e => e.faction.Name + " (" + e.factionType.GetLabel() + ")"));
			if (ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode && pawn.Ideo != null)
			{
				Text("ideoligion", pawn.Ideo.name);
				Precept_Role role = pawn.Ideo.GetRole(pawn);
				if (role != null)
					Text("ideoligion_role", role.LabelForPawn(pawn).CapitalizeFirst());
				Text("ideoligion_certainty", pawn.ideo.Certainty.ToStringPercent(), describe: false);
			}
			if (pawn.royalty != null)
				List("royal_titles", pawn.royalty.AllTitlesInEffectForReading.Select(t =>
					"BLSanctumBridge.RoyalTitle".Translate(t.def.GetLabelCapFor(pawn), t.faction.Name,
						pawn.royalty.GetFavor(t.faction)).Resolve()));
			if (pawn.guest != null && !pawn.guest.Recruitable)
			{
				string title = Title("unwaveringly_loyal");
				string key = KeyFor("unwaveringly_loyal", title);
				Parts.AddCustom(key, title, true);
				Line(title, Macro(key));
			}
			StringBuilder quests = new StringBuilder();
			QuestUtility.AppendInspectStringsFromQuestParts(quests, pawn);
			Text("quests", quests.ToString(), describe: false);
		}

		private void Looks()
		{
			Field("appearance", PawnLooks.Describe(pawn));
		}

		private void Backstory()
		{
			foreach (BackstoryDef story in pawn.story.AllBackstories)
				Text(story.slot == BackstorySlot.Childhood ? "childhood" : "adulthood",
					story.TitleCapFor(pawn.gender) + ". " + About(story.description));
		}

		private string About(string text) => text.NullOrEmpty() ? "" :
			Clean(text.Formatted(pawn.Named("PAWN")).AdjustedFor(pawn).Resolve());

		private void Traits()
		{
			List<Trait> traits = pawn.story.traits.TraitsSorted.ToList();
			Field("temperament", traits.Where(t => !t.Suppressed).Select(t => Clean(t.LabelCap))
				.ToCommaList(emptyIfNone: true), describe: false);
			Text("traits", traits.Select(t => TraitLabel(t) + ": " + About(t.CurrentData.description)).ToLineList(),
				describe: false);
			if (traits.Count > 0)
				Parts.AddText("personality", Macro("traits"));
			List("incapable_of", pawn.CombinedDisabledWorkTags.GetAllSelectedItems<WorkTags>()
				.Where(t => t != WorkTags.None).Select(t => t.LabelTranslated().CapitalizeFirst()));
		}

		/// <summary>The Bio tab grays out a trait that a gene holds back; here a word does that.</summary>
		private static string TraitLabel(Trait trait) => trait.Suppressed
			? "BLSanctumBridge.Suppressed".Translate(trait.LabelCap).ToString() : trait.LabelCap;

		private void Skills()
		{
			// The Bio tab has none of this for babies: "Skills develop later during childhood".
			if (pawn.DevelopmentalStage.Baby())
				return;
			List<string> levels = new List<string>();
			List<string> passions = new List<string>();
			List<string> likes = new List<string>();
			foreach (SkillRecord skill in pawn.skills.skills
				.OrderByDescending(s => s.def.listOrder))
			{
				if (skill.TotallyDisabled)
					continue;
				string label = Clean(skill.def.skillLabel.CapitalizeFirst());
				string title = "BLSanctumBridge.SkillTitle".Translate(label);
				string key = KeyFor(KeyOf(skill.def.defName, "_skill"), title);
				Parts.AddCustom(key, title, skill.GetLevel());
				levels.Add(NoBraces(label) + " " + Macro(key));
				if (skill.passion == Passion.None)
					continue;
				string passion = "BLSanctumBridge.Passion." + skill.passion;
				passions.Add(HasText(passion) ? passion.Translate(label).ToString() : label);
				likes.Add(label);
			}
			if (levels.Count > 0)
				Line(Title("skills"), levels.ToCommaList());
			List("passions", passions);
			if (ModsConfig.IdeologyActive && pawn.story.favoriteColor != null)
			{
				string color = Clean(pawn.story.favoriteColor.label);
				Text("favorite_color", color);
				if (color.Length > 0)
					likes.Add("BLSanctumBridge.LikesColor".Translate(color).ToString());
			}
			Parts.AddField("likes", likes);
		}

		private void Abilities()
		{
			if (pawn.abilities != null)
				List("abilities", pawn.abilities.AllAbilitiesForReading.Where(a => a.def.showOnCharacterCard)
					.OrderBy(a => a.def.level).ThenBy(a => a.def.EntropyGain).Select(a => a.def.LabelCap.ToString()));
		}

		private void Genes()
		{
			if (!ModsConfig.BiotechActive || pawn.genes == null)
				return;
			string about = pawn.genes.UniqueXenotype ? "" :
				pawn.genes.Xenotype.descriptionShort ?? pawn.genes.Xenotype.description;
			Text("xenotype", (pawn.genes.XenotypeLabelCap + ". " + Clean(about)).Trim());
			// The genes for plain skin colors are all called "Skin color". The appearance has the color.
			List("genes", pawn.genes.GenesListForReading.Where(g => g.Active
				&& g.def.endogeneCategory != EndogeneCategory.Melanin).Select(g => g.LabelCap), describe: false);
		}

		/// <summary>The Records tab of the info card, under the two headings it has there, without the zeros.</summary>
		private void Records()
		{
			List<KeyValuePair<string, string>> time = new List<KeyValuePair<string, string>>();
			List<KeyValuePair<string, string>> misc = new List<KeyValuePair<string, string>>();
			foreach (RecordDef record in DefDatabase<RecordDef>.AllDefsListForReading.OrderBy(r => r.displayOrder))
			{
				if (record.type == RecordType.Time)
				{
					int ticks = pawn.records.GetAsInt(record);
					if (ticks >= GenTicks.TicksPerRealSecond)
						time.Add(KeyValuePair.Create(Label(record.LabelCap), ticks.ToStringTicksToPeriod()));
					continue;
				}
				string number = pawn.records.GetValue(record).ToString("0.##");
				if (number != "0")
					misc.Add(KeyValuePair.Create(Label(record.LabelCap), number));
			}
			AddRecords("records_time", "TimeRecordsCategory", time);
			AddRecords("records_misc", "MiscRecordsCategory", misc);
		}

		private void AddRecords(string key, string heading, List<KeyValuePair<string, string>> records)
		{
			string title = "BLSanctumBridge.Line".Translate("TabRecords".Translate(), heading.Translate());
			Parts.AddCustom(KeyFor(key, title), title, records);
		}

		/// <summary>One field for each line of the Lovin' tab.</summary>
		private void Lovin()
		{
			foreach (LovinTab.Line line in LovinTab.Read(pawn))
			{
				string key = KeyFor(line.Key, line.Label);
				if (line.Value is int number)
					Parts.AddCustom(key, line.Label, number);
				else
					Parts.AddCustom(key, line.Label, Clean((string)line.Value));
			}
		}

		private string Notes()
		{
			Vector2 at = pawn.Tile.Valid ? Find.WorldGrid.LongLatOf(pawn.Tile) : Vector2.zero;
			string date = GenDate.DateFullStringAt(GenTicks.TicksAbs, at);
			return NoBraces("BLSanctumBridge.Notes".Translate(Colony, date));
		}
	}
}
