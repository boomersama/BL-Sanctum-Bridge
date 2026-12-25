using HarmonyLib;
using Verse;

namespace SanctumBridge
{
	/// <summary>The last moment that the game still knows what a dead animal did in a battle.</summary>
	[HarmonyPatch(typeof(BattleLog), nameof(BattleLog.Notify_PawnDiscarded))]
	internal static class Patch_BattleLog
	{
		private static void Prefix(Pawn p) => PawnLogs.BeforeLinesGo(p);
	}
}
