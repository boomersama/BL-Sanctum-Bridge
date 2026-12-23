using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using RimWorld;
using Verse;

namespace SanctumBridge
{
	/// <summary>The numbers on the Stats tab of a pawn's info card, under the headings it has there.</summary>
	internal static class PawnStats
	{
		/// <summary>One line of the tab, read out while a broken stat can still be left out.</summary>
		private readonly struct Line
		{
			public readonly StatCategoryDef Category;
			public readonly int Priority;
			public readonly string Label;
			public readonly string Value;

			public Line(StatDrawEntry entry)
			{
				Category = entry.category;
				Priority = entry.DisplayPriorityWithinCategory;
				Label = PawnCard.Label(entry.LabelCap);
				Value = PawnCard.Clean(entry.ValueString);
			}
		}

		/// <summary>
		/// The headings in the game's order. The game has several categories with the same name
		/// ("Basics") and shows them as one, so they are one here too.
		/// </summary>
		public static IEnumerable<(string heading, string defName, JsonObject values)> Read(Pawn pawn)
		{
			foreach (IGrouping<string, Line> group in Lines(pawn).OrderBy(l => l.Category.displayOrder)
				.ThenByDescending(l => l.Priority).ThenBy(l => l.Label)
				.GroupBy(l => PawnCard.Label(l.Category.LabelCap)))
			{
				JsonObject values = new JsonObject();
				foreach (Line line in group)
					if (line.Label.Length > 0 && line.Value.Length > 0 && !values.ContainsKey(line.Label)
						&& values.Count < PawnCard.MaxItems)
						values.Add(line.Label, line.Value);
				if (values.Count > 0)
					yield return (group.Key, group.Select(l => l.Category.defName).MinBy(n => n.Length), values);
			}
		}

		/// <summary>What the Stats tab lists (StatsReportUtility), without its long explanations.</summary>
		private static List<Line> Lines(Pawn pawn)
		{
			List<Line> lines = new List<Line>();
			StatRequest request = StatRequest.For(pawn);
			void Add(StatDrawEntry entry)
			{
				if (entry?.category != null && entry.ShouldDisplay(pawn))
					lines.Add(new Line(entry));
			}
			foreach (StatDef stat in DefDatabase<StatDef>.AllDefsListForReading)
			{
				try
				{
					if (!stat.showNonAbstract || !stat.Worker.ShouldShowFor(request) || stat.Worker.IsDisabledFor(pawn))
						continue;
					float value = pawn.GetStatValue(stat);
					if (stat.showOnDefaultValue || value != stat.defaultBaseValue)
						Add(new StatDrawEntry(stat.category, stat, value, request));
				}
				catch (Exception e)
				{
					// One broken stat from a mod shouldn't stop the others.
					Log.WarningOnce("[BL] Sanctum Bridge: left out the stat " + stat.defName + ": " + e.Message,
						stat.shortHash ^ 0x5ba7c4);
				}
			}
			AddAll(() => pawn.def.SpecialDisplayStats(request), Add);
			AddAll(pawn.SpecialDisplayStats, Add);
			return lines;
		}

		/// <summary>The lines that aren't stats, such as life stage and body size.</summary>
		private static void AddAll(Func<IEnumerable<StatDrawEntry>> read, Action<StatDrawEntry> add)
		{
			try
			{
				foreach (StatDrawEntry entry in read())
					add(entry);
			}
			catch (Exception e)
			{
				Log.WarningOnce("[BL] Sanctum Bridge: left out some lines of the Stats tab: " + e.Message, 0x5ba7c5);
			}
		}
	}
}
