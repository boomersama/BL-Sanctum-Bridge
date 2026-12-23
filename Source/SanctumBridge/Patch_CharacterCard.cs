using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	[StaticConstructorOnStartup]
	internal static class BridgeTex
	{
		public static readonly Texture2D SendCard = ContentFinder<Texture2D>.Get("BLSanctumBridge/SendCard");
	}

	/// <summary>
	/// Adds a button to the row at the top right of the Bio tab, in the free place right of
	/// Banish, at the size and spacing of the others.
	/// </summary>
	[HarmonyPatch(typeof(CharacterCardUtility), nameof(CharacterCardUtility.DrawCharacterCard))]
	internal static class Patch_CharacterCard
	{
		private const float Size = 30f;
		private const float FromRight = 45f;

		private static void Postfix(Rect rect, Pawn pawn, Action randomizeCallback, bool showName)
		{
			// Not while choosing pawns or a growth moment, where the row isn't there either.
			if (randomizeCallback != null || !showName || pawn?.story == null || pawn.Dead
				|| Current.ProgramState != ProgramState.Playing)
				return;
			Widgets.BeginGroup(rect);
			Rect button = new Rect(CharacterCardUtility.PawnCardSize(pawn).x - FromRight, 0f, Size, Size);
			TooltipHandler.TipRegionByKey(button, "BLSanctumBridge.SendTip");
			if (Widgets.ButtonImage(button, BridgeTex.SendCard))
				SendPawn.Clicked(pawn);
			Widgets.EndGroup();
		}
	}
}
