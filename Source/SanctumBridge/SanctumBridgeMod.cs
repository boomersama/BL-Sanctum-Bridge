using System;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	public class SanctumBridgeSettings : ModSettings
	{
		public const int DefaultPort = 3033;

		/// <summary>The port Sanctum listens on. The address is always this computer.</summary>
		public int port = DefaultPort;

		public override void ExposeData()
		{
			Scribe_Values.Look(ref port, "port", DefaultPort);
			if (port < 1 || port > 65535)
				port = DefaultPort;
		}
	}

	/// <summary>The mod's settings page: Sanctum's key and port, and a connection test.</summary>
	public class SanctumBridgeMod : Mod
	{
		public static SanctumBridgeMod Instance { get; private set; }
		public static SanctumBridgeSettings Settings { get; private set; }

		private string typed = "";
		private string portBuffer;
		private string status;
		private Color statusColor;
		private bool testing;
		/// <summary>Goes up when a running test's answer is no longer of use.</summary>
		private int tests;

		public SanctumBridgeMod(ModContentPack content) : base(content)
		{
			Instance = this;
			Settings = GetSettings<SanctumBridgeSettings>();
			new Harmony("BL.SanctumBridge").PatchAll(typeof(SanctumBridgeMod).Assembly);
		}

		public override string SettingsCategory() => "[BL] Sanctum Bridge";

		/// <summary>The page closed: what the last test said may no longer be true next time.</summary>
		public override void WriteSettings()
		{
			base.WriteSettings();
			ClearStatus();
		}

		public override void DoSettingsWindowContents(Rect inRect)
		{
			Listing_Standard list = new Listing_Standard();
			list.Begin(new Rect(inRect.x, inRect.y, Mathf.Min(inRect.width, 620f), inRect.height));

			list.Label("BLSanctumBridge.Settings.Intro".Translate());
			list.Gap();

			if (BridgeKey.Saved)
			{
				if (Widgets.ButtonText(Row(list, "BLSanctumBridge.Settings.KeySaved".Translate()),
					"BLSanctumBridge.Settings.ForgetKey".Translate()))
				{
					ClearStatus();
					if (!BridgeKey.Forget())
						Messages.Message("BLSanctumBridge.Settings.KeyNotDeleted".Translate(), MessageTypeDefOf.RejectInput, false);
				}
			}
			else
			{
				KeyBox(list);
			}

			int before = Settings.port;
			Widgets.TextFieldNumeric(Row(list, "BLSanctumBridge.Settings.Port".Translate()), ref Settings.port,
				ref portBuffer, 1f, 65535f);
			if (Settings.port != before)
				ClearStatus();
			list.Gap();

			if (BridgeKey.Saved)
			{
				if (list.ButtonText("BLSanctumBridge.Settings.Test".Translate(), null, 0.4f) && !testing)
					_ = Test();
				if (status != null)
				{
					GUI.color = statusColor;
					list.Label(status);
					GUI.color = Color.white;
				}
			}
			list.End();
		}

		/// <summary>A line with a label, and room for a control on the right.</summary>
		private static Rect Row(Listing_Standard list, string label)
		{
			Rect row = list.GetRect(30f);
			list.Gap(6f);
			Text.Anchor = TextAnchor.MiddleLeft;
			Widgets.Label(row.LeftPart(0.4f), label);
			Text.Anchor = TextAnchor.UpperLeft;
			return row.RightPart(0.6f);
		}

		/// <summary>Saves the key as soon as a whole one is pasted, and never shows it again.</summary>
		private void KeyBox(Listing_Standard list)
		{
			typed = Widgets.TextField(Row(list, "BLSanctumBridge.Settings.PasteKey".Translate()), typed) ?? "";
			if (typed.Length == 0)
				return;
			if (!BridgeKey.LooksRight(typed))
			{
				GUI.color = ColorLibrary.RedReadable;
				list.Label("BLSanctumBridge.Settings.NotAKey".Translate());
				GUI.color = Color.white;
				return;
			}
			try
			{
				BridgeKey.Save(typed);
				typed = "";
				_ = Test();
			}
			catch (Exception e)
			{
				typed = "";
				Log.Error("[BL] Sanctum Bridge: could not save the key: " + e.Message);
				Messages.Message("BLSanctumBridge.Settings.KeyNotSaved".Translate(), MessageTypeDefOf.RejectInput, false);
			}
		}

		private async Task Test()
		{
			ClearStatus();
			int mine = tests;
			testing = true;
			Show("BLSanctumBridge.Settings.Testing".Translate(), Color.gray);
			BridgeAnswer answer = await BridgeClient.Test();
			// The key or the port changed, or the page was closed: this says nothing about now.
			if (mine != tests)
				return;
			testing = false;
			if (answer.Ok)
				Show("BLSanctumBridge.Settings.Connected".Translate(), ColorLibrary.Green);
			else
				Show(answer.Problem(), ColorLibrary.RedReadable);
		}

		private void ClearStatus()
		{
			tests++;
			testing = false;
			status = null;
		}

		private void Show(string text, Color color)
		{
			status = text;
			statusColor = color;
		}
	}
}
