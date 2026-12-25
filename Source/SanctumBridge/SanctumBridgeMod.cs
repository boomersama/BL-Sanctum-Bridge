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

		/// <summary>Whether to remember what the Log tab says, and to send it along.</summary>
		public bool logs = true;

		public override void ExposeData()
		{
			Scribe_Values.Look(ref port, "port", DefaultPort);
			Scribe_Values.Look(ref logs, "logs", true);
			if (port < 1 || port > 65535)
				port = DefaultPort;
		}
	}

	/// <summary>The mod's settings page: how to get the plugin for Sanctum, Sanctum's port, and a
	/// connection test.</summary>
	public class SanctumBridgeMod : Mod
	{
		/// <summary>Where Sanctum installs the plugin from: this mod's own repository.</summary>
		private const string PluginAddress = "https://github.com/boomersama/sanctum-rimworld-bridge";

		public static SanctumBridgeMod Instance { get; private set; }
		public static SanctumBridgeSettings Settings { get; private set; }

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

		public void OpenSettings()
		{
			if (!Find.WindowStack.IsOpen<Dialog_ModSettings>())
				Find.WindowStack.Add(new Dialog_ModSettings(this));
		}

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

			if (Widgets.ButtonText(Row(list, "BLSanctumBridge.Settings.Plugin".Translate()),
				"BLSanctumBridge.Settings.CopyAddress".Translate()))
			{
				GUIUtility.systemCopyBuffer = PluginAddress;
				Messages.Message("BLSanctumBridge.Settings.Copied".Translate(PluginAddress),
					MessageTypeDefOf.SilentInput, false);
			}

			int before = Settings.port;
			Widgets.TextFieldNumeric(Row(list, "BLSanctumBridge.Settings.Port".Translate()), ref Settings.port,
				ref portBuffer, 1f, 65535f);
			if (Settings.port != before)
				ClearStatus();
			list.Gap();

			if (list.ButtonText("BLSanctumBridge.Settings.Test".Translate(), null, 0.4f) && !testing)
				_ = Test();
			if (status != null)
			{
				GUI.color = statusColor;
				list.Label(status);
				GUI.color = Color.white;
			}
			list.GapLine(24f);
			list.CheckboxLabeled("BLSanctumBridge.Settings.Logs".Translate(), ref Settings.logs,
				"BLSanctumBridge.Settings.LogsTip".Translate());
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

		private async Task Test()
		{
			ClearStatus();
			int mine = tests, port = Settings.port;
			testing = true;
			Show("BLSanctumBridge.Settings.Testing".Translate(), Color.gray);
			string problem = null;
			try
			{
				await Task.Run(() => Bridge.Test(port));
			}
			catch (SanctumException e)
			{
				problem = e.Text(port);
			}
			catch (Exception e)
			{
				Log.Error("[BL] Sanctum Bridge: the connection test failed: " + e);
				problem = "BLSanctumBridge.Settings.TestFailed".Translate();
			}
			// The port changed or the page was closed: this says nothing about now.
			if (mine != tests)
				return;
			testing = false;
			Show(problem ?? "BLSanctumBridge.Settings.Connected".Translate(),
				problem == null ? ColorLibrary.Green : ColorLibrary.RedReadable);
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
