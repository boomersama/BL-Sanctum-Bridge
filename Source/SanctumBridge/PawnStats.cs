using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using RimWorld;
using Verse;

namespace SanctumBridge
{
	/// <summary>The numbers on the Stats tab of a pawn's info card, one group per category.</summary>
	internal static class PawnStats
	{
		public static IEnumerable<(StatCategoryDef category, JsonObject values)> Read(Pawn pawn)
		{
			foreach (IGrouping<StatCategoryDef, StatDrawEntry> group in Entries(pawn)
				.GroupBy(e => e.category).OrderBy(g => g.Key.displayOrder))
			{
				JsonObject values = new JsonObject();
				foreach (StatDrawEntry entry in group.OrderByDescending(e => e.DisplayPriorityWithinCategory)
					.ThenBy(e => e.LabelCap))
				{
					string label = PawnCard.Label(entry.LabelCap);
					string value = PawnCard.Clean(entry.ValueString);
					if (label.Length > 0 && value.Length > 0 && !values.ContainsKey(label) && values.Count < 200)
						values.Add(label, value);
				}
				if (values.Count > 0)
					yield return (group.Key, values);
			}
		}

		/// <summary>The entries the Stats tab shows (StatsReportUtility), without its long explanations.</summary>
		private static List<StatDrawEntry> Entries(Pawn pawn)
		{
			List<StatDrawEntry> entries = new List<StatDrawEntry>();
			StatRequest request = StatRequest.For(pawn);
			foreach (StatDef stat in DefDatabase<StatDef>.AllDefsListForReading)
			{
				try
				{
					if (!stat.showNonAbstract || !stat.Worker.ShouldShowFor(request) || stat.Worker.IsDisabledFor(pawn))
						continue;
					float value = pawn.GetStatValue(stat);
					if (stat.showOnDefaultValue || value != stat.defaultBaseValue)
						entries.Add(new StatDrawEntry(stat.category, stat, value, request));
				}
				catch (Exception e)
				{
					// One broken stat from a mod shouldn't stop the card.
					Log.WarningOnce("[BL] Sanctum Bridge: left out the stat " + stat.defName + ": " + e.Message,
						stat.shortHash ^ 0x5ba7c4);
				}
			}
			entries.RemoveAll(e => e.category == null || !e.ShouldDisplay(pawn));
			return entries;
		}
	}
}
