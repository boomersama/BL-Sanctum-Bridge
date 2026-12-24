using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// The lines of the Lovin' tab, while [RCP] Lovin' is there. The bridge doesn't need that mod,
	/// so it finds its code by name. Adults only: see <see cref="IsAdult"/>.
	/// </summary>
	internal static class LovinTab
	{
		private const int MinimumAge = 18;

		public readonly struct Line
		{
			public readonly string Key;
			public readonly string Label;
			/// <summary>A text or a whole number.</summary>
			public readonly object Value;

			public Line(string key, string label, object value)
			{
				Key = CardParts.AdultsOnly + key;
				Label = label.Translate();
				Value = value;
			}
		}

		/// <summary>
		/// The mod has the same rule, and goes by biological age. A card shows both ages, so here
		/// both count: someone grown in a vat can be 20 and 5 at once.
		/// </summary>
		public static bool IsAdult(Pawn pawn) => pawn.DevelopmentalStage.Adult()
			&& pawn.ageTracker.AgeBiologicalYears >= MinimumAge
			&& pawn.ageTracker.AgeChronologicalYears >= MinimumAge;

		/// <summary>
		/// Every line that says something, so no zeros and no "none". Only the people whose tab the
		/// player can open: the mod knows this of visitors and enemies too, but doesn't show it.
		/// </summary>
		public static IEnumerable<Line> Read(Pawn pawn)
		{
			if (!IsAdult(pawn) || !(pawn.IsColonist || pawn.IsPrisonerOfColony)
				|| ModLister.GetActiveModWithIdentifier("RCP.Lovin", ignorePostfix: true) == null)
				return Enumerable.Empty<Line>();
			object profile = Call("CompLovin", "ProfileOf", pawn);
			return profile == null ? Enumerable.Empty<Line>()
				: Measurements(pawn).Concat(Preferences(pawn, profile)).Concat(History(profile))
					.Where(l => !(l.Value is int number ? number == 0 : ((string)l.Value).NullOrEmpty()));
		}

		private static IEnumerable<Line> Measurements(Pawn pawn)
		{
			foreach ((string feature, string key, string label) in new[]
			{
				("Penis", "penis_length", "RCP_PenisLength"),
				("Vagina", "vaginal_depth", "RCP_VaginalDepth"),
				("Breasts", "breasts", "RCP_Breasts")
			})
			{
				object kind = Enum.Parse(TypeOf("Feature"), feature);
				object[] args = { pawn, kind, 0f };
				if ((bool)Call("Measurements", "TryGet", args))
					yield return new Line(key, label, Call("Measurements", "Label", kind, args[2]));
			}
		}

		private static IEnumerable<Line> Preferences(Pawn pawn, object profile)
		{
			if ((bool)Call("HeroMode", "IsHero", pawn))
				yield return new Line("hero", "RCP_Hero", "RCP_HeroYes".Translate().ToString());
			yield return new Line("attracted_to", "RCP_AttractedTo", Call("Attraction", "Label", pawn));
			yield return new Line("sexual_preference", "RCP_SexualPreference",
				((Def)Get(profile, "preference"))?.label);
			IEnumerable<TraitDef> romantic = (IEnumerable<TraitDef>)Get(
				Member(AccessTools.Field(TypeOf("LovinDefOf"), "RCP_LovinTuning")).GetValue(null), "romanticTraits");
			yield return new Line("romantic_traits", "RCP_RomanticTraits", pawn.story.traits.allTraits
				.Where(t => !t.Suppressed && romantic.Contains(t.def)).Select(t => t.LabelCap)
				.ToCommaList(emptyIfNone: true));
		}

		private static IEnumerable<Line> History(object profile)
		{
			yield return new Line("lovers", "RCP_Lovers", Get(profile, "Lovers"));
			yield return new Line("times", "RCP_TimesLovin", Get(profile, "TimesLovin"));
			foreach (string act in new[] { "Vaginal", "Oral", "Anal" })
			{
				object kind = Enum.Parse(TypeOf("SexAct"), act);
				foreach (bool gave in new[] { true, false })
					yield return new Line((gave ? "gave_" : "received_") + act.ToLowerInvariant(),
						(gave ? "RCP_Gave" : "RCP_Received") + act,
						Member(AccessTools.Method(profile.GetType(), "Times")).Invoke(profile, new[] { kind, gave }));
			}
			yield return new Line("masturbation", "RCP_TimesMasturbation", Get(profile, "masturbation"));
		}

		// ---------- the other mod's code ----------

		private static Type TypeOf(string name) => Member(GenTypes.GetTypeInAnyAssembly("RCPLovin." + name));

		private static object Call(string type, string method, params object[] args) =>
			Member(AccessTools.Method(TypeOf(type), method)).Invoke(null, args);

		/// <summary>A property or a field.</summary>
		private static object Get(object of, string name) => AccessTools.Property(of.GetType(), name) is { } property
			? property.GetValue(of) : Member(AccessTools.Field(of.GetType(), name)).GetValue(of);

		/// <summary>When the other mod has changed, the log should say so. The card goes out without these lines.</summary>
		private static T Member<T>(T found) where T : class =>
			found ?? throw new MissingMemberException("This version of [RCP] Lovin' works in a way the bridge doesn't know.");
	}
}
