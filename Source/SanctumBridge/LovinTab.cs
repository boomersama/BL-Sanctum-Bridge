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

		/// <summary>
		/// The mod has the same rule, and goes by biological age. A card shows both ages, so here
		/// both count: someone grown in a vat can be 20 and 5 at once.
		/// </summary>
		public static bool IsAdult(Pawn pawn) => pawn.DevelopmentalStage.Adult()
			&& pawn.ageTracker.AgeBiologicalYears >= MinimumAge
			&& pawn.ageTracker.AgeChronologicalYears >= MinimumAge;

		/// <summary>
		/// Every line that says something, as the key of its field and a text or a whole number. So
		/// no zeros and no "none". Romantic traits are with the other traits. Only the people whose
		/// tab the player can open: the mod knows this of visitors and enemies too, but doesn't show it.
		/// </summary>
		public static IEnumerable<(string Key, object Value)> Read(Pawn pawn)
		{
			if (!IsAdult(pawn) || !(pawn.IsColonist || pawn.IsPrisonerOfColony)
				|| ModLister.GetActiveModWithIdentifier("RCP.Lovin", ignorePostfix: true) == null)
				return Enumerable.Empty<(string, object)>();
			object profile = Call("CompLovin", "ProfileOf", pawn);
			return profile == null ? Enumerable.Empty<(string, object)>()
				: Measurements(pawn).Concat(Preferences(pawn, profile)).Concat(History(profile))
					.Where(l => !(l.Value is int number ? number == 0 : ((string)l.Value).NullOrEmpty()))
					.Select(l => (CardParts.AdultsOnly + l.Key, l.Value));
		}

		private static IEnumerable<(string Key, object Value)> Measurements(Pawn pawn)
		{
			foreach (string feature in new[] { "Penis", "Vagina", "Breasts" })
			{
				object kind = Enum.Parse(TypeOf("Feature"), feature);
				object[] args = { pawn, kind, 0f };
				if ((bool)Call("Measurements", "TryGet", args))
					yield return (feature.ToLowerInvariant(), Call("Measurements", "Label", kind, args[2]));
			}
		}

		private static IEnumerable<(string Key, object Value)> Preferences(Pawn pawn, object profile)
		{
			if ((bool)Call("HeroMode", "IsHero", pawn))
				yield return ("hero", "Yes".Translate().ToString());
			yield return ("attracted_to", Call("Attraction", "Label", pawn));
			yield return ("sexual_preference", ((Def)Get(profile, "preference"))?.label);
		}

		private static IEnumerable<(string Key, object Value)> History(object profile)
		{
			yield return ("lovers", Get(profile, "Lovers"));
			yield return ("times", Get(profile, "TimesLovin"));
			foreach (string act in new[] { "Vaginal", "Oral", "Anal" })
			{
				object kind = Enum.Parse(TypeOf("SexAct"), act);
				foreach (bool gave in new[] { true, false })
					yield return ((gave ? "gave_" : "received_") + act.ToLowerInvariant(),
						Member(AccessTools.Method(profile.GetType(), "Times")).Invoke(profile, new[] { kind, gave }));
			}
			yield return ("masturbation", Get(profile, "masturbation"));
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
