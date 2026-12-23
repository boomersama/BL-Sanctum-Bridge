using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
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
	/// </summary>
	public class PawnCard
	{
		private const int Format = 1;
		private const int MaxKey = 32;
		private const int MaxText = 20000;
		private const int MaxLabel = 200;
		internal const int MaxItems = 200;

		private readonly Pawn pawn;
		private readonly JsonObject card = new JsonObject();
		private readonly JsonObject fields = new JsonObject();
		private readonly JsonArray custom = new JsonArray();
		private readonly Dictionary<string, string> labels = new Dictionary<string, string>();
		private readonly StringBuilder description = new StringBuilder();
		private readonly string source;

		public string ShortName { get; }
		public byte[] Image { get; set; }

		public PawnCard(Pawn pawn)
		{
			this.pawn = pawn;
			ShortName = Label(pawn.LabelShortCap);
			source = SourceOf(pawn);

			Part("name", Name);
			Part("basics", Basics);
			Part("belonging", Belonging);
			Part("looks", Looks);
			Part("backstory", Backstory);
			Part("traits", Traits);
			Part("skills", Skills);
			Part("abilities", Abilities);
			Part("genes", Genes);
			Part("stats", Stats);

			card["description"] = description.ToString().TrimEnd();
			card["creator_notes"] = Notes();
			card["tags"] = new JsonArray("RimWorld");
			card["fields"] = fields;
			card["custom_fields"] = custom;
		}

		public string ToJson(string existing)
		{
			JsonObject body = new JsonObject
			{
				["format"] = Format,
				["source"] = source,
				["existing"] = existing,
				["card"] = card.DeepClone()
			};
			if (Image != null)
				body["image"] = Convert.ToBase64String(Image);
			return body.ToJsonString();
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

		/// <summary>The same for names and titles, which Sanctum keeps short.</summary>
		public static string Label(string text) => Cut(text, MaxLabel);

		/// <summary>
		/// The same for a name or label that goes right into one of the card's texts, where
		/// {{...}} means something. Everything else is a field's value, which Sanctum takes as is.
		/// </summary>
		private static string NoBraces(string text) => Clean(text).Replace("{", "").Replace("}", "");

		private static string Cut(string text, int length)
		{
			if (text.NullOrEmpty())
				return "";
			text = text.StripTags().Trim();
			return text.Length <= length ? text : text.Substring(0, length - 3).TrimEnd() + "...";
		}

		/// <summary>
		/// The same for this pawn in every save of this world, and nothing to anyone else: it is
		/// how Sanctum finds the card again.
		/// </summary>
		private static string SourceOf(Pawn pawn)
		{
			WorldInfo world = Find.World.info;
			string id = world.seedString + "|" + world.persistentRandomValue + "|" + pawn.ThingID;
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(id));
			return "rw-" + Convert.ToHexString(hash, 0, 20).ToLowerInvariant();
		}

		// ---------- writing ----------

		/// <summary>One section. When a mod breaks it, the rest of the card still goes out.</summary>
		private void Part(string name, Action read)
		{
			try
			{
				read();
			}
			catch (Exception e)
			{
				Log.Warning("[BL] Sanctum Bridge: left out part of the card (" + name + "): " + e);
			}
		}

		/// <summary>Adds a custom field, and returns the key it got.</summary>
		private string Custom(string key, string title, string type, JsonNode value)
		{
			key = FreeKey(key);
			title = Label(title);
			labels["custom." + key] = title;
			custom.Add(new JsonObject { ["title"] = title, ["key"] = key, ["type"] = type, ["value"] = value });
			return key;
		}

		/// <summary>A custom field with text, and its line in the description. Nothing when it's empty.</summary>
		private void Text(string key, string value, bool describe = true)
		{
			value = Clean(value);
			if (value.Length == 0)
				return;
			string title = Title(key);
			key = Custom(key, title, "string", value);
			if (describe)
				Line(title, Macro(key));
		}

		private void List(string key, IEnumerable<string> values, bool describe = true)
		{
			List<string> list = values.Select(Clean).Where(v => v.Length > 0).Distinct().Take(MaxItems).ToList();
			if (list.Count == 0)
				return;
			JsonArray array = new JsonArray();
			foreach (string v in list)
				array.Add(v);
			string title = Title(key);
			key = Custom(key, title, "array", array);
			if (describe)
				Line(title, Macro(key));
		}

		/// <summary>One of Sanctum's own fields, and its line in the description.</summary>
		private void Field(string key, string value, bool describe = true)
		{
			value = Clean(value);
			if (value.Length == 0)
				return;
			fields[key] = value;
			if (describe)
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
				fields["first_name"] = NoBraces(name.First);
				fields["last_name"] = NoBraces(name.Last);
			}
			card["name"] = full.Length > 0 ? full : ShortName;
			if (nick.Length > 0 && nick != full)
				card["nickname"] = nick;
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
			fields["pronouns"] = new JsonObject
			{
				["subjective"] = Clean(gender.GetPronoun()),
				["objective"] = Clean(gender.GetObjective()),
				["possessive"] = Clean(gender.GetPossessive())
			};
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
				Custom("unwaveringly_loyal", title, "boolean", true);
				Line(title, Macro("unwaveringly_loyal"));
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
				card["personality"] = Macro("traits");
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
			JsonArray likes = new JsonArray();
			foreach (SkillRecord skill in pawn.skills.skills
				.OrderByDescending(s => s.def.listOrder))
			{
				if (skill.TotallyDisabled)
					continue;
				string label = Clean(skill.def.skillLabel.CapitalizeFirst());
				string key = KeyOf(skill.def.defName, "_skill");
				key = Custom(key, "BLSanctumBridge.SkillTitle".Translate(label), "float", skill.GetLevel());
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
			fields["likes"] = likes;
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

		private void Stats()
		{
			foreach ((string heading, string defName, JsonObject values) in PawnStats.Read(pawn))
				Custom(KeyOf("stats_" + defName.Replace("Pawn", "")), "BLSanctumBridge.StatsTitle".Translate(heading),
					"object", values);
		}

		private string Notes()
		{
			string colony = Faction.OfPlayerSilentFail?.Name ?? "";
			Vector2 at = pawn.Tile.Valid ? Find.WorldGrid.LongLatOf(pawn.Tile) : Vector2.zero;
			string date = GenDate.DateFullStringAt(GenTicks.TicksAbs, at);
			return NoBraces("BLSanctumBridge.Notes".Translate(colony, date));
		}
	}
}
