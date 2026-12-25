using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace SanctumBridge
{
	/// <summary>The button's click, from the pawn to the message on the screen.</summary>
	internal static class SendPawn
	{
		/// <summary>One at a time: a second click while one is on its way does nothing.</summary>
		private static bool busy;

		public static void Clicked(Pawn pawn) => _ = Run(async () =>
		{
			// Everything about the pawn is read here, on the game's own thread.
			PawnCard card = new PawnCard(pawn);
			PawnPicture picture = PawnPicture.Take(pawn);
			card.Parts.Picture = await Task.Run(() => picture?.ToPng());
			await Send(card, Existing.Ask);
		});

		private static async Task Run(Func<Task> send)
		{
			if (busy)
				return;
			busy = true;
			try
			{
				await send();
			}
			catch (Exception e)
			{
				Log.Error("[BL] Sanctum Bridge: could not send the pawn: " + e);
				Messages.Message("BLSanctumBridge.Failed".Translate(), MessageTypeDefOf.RejectInput, false);
			}
			finally
			{
				busy = false;
			}
		}

		private static async Task Send(PawnCard card, Existing existing)
		{
			int port = SanctumBridgeMod.Settings.port;
			try
			{
				Sent sent = await Task.Run(() => Bridge.Send(port, card.Parts, card.Log, card.Source, card.Colony, existing));
				if (sent.Outcome == Outcome.Exists)
					AskAboutExisting(card, PawnCard.Label(sent.Name));
				else
					Done(card, sent);
			}
			catch (SanctumException e)
			{
				Messages.Message("BLSanctumBridge.NotSent".Translate(card.ShortName, e.Text(port)),
					MessageTypeDefOf.RejectInput, false);
				// The settings page has the steps to get the plugin.
				if (e.Problem == Problem.NoPlugin)
					SanctumBridgeMod.Instance.OpenSettings();
			}
		}

		private static void AskAboutExisting(PawnCard card, string name)
		{
			string exists = name.Length == 0 || name == card.ShortName
				? "BLSanctumBridge.Exists".Translate(card.ShortName)
				: "BLSanctumBridge.ExistsNamed".Translate(card.ShortName, name);
			Find.WindowStack.Add(new Dialog_MessageBox(exists + "\n\n" + "BLSanctumBridge.ExistsUpdate".Translate(),
				"BLSanctumBridge.UpdateCard".Translate(), () => _ = Run(() => Send(card, Existing.Update)),
				"Cancel".Translate())
			{
				buttonCText = "BLSanctumBridge.NewCard".Translate(),
				buttonCAction = () => _ = Run(() => Send(card, Existing.New)),
				buttonCClose = true,
				absorbInputAroundWindow = true
			});
		}

		private static void Done(PawnCard card, Sent sent)
		{
			string text = (sent.Outcome != Outcome.Updated ? "BLSanctumBridge.Sent"
				: sent.Cards > 1 ? "BLSanctumBridge.UpdatedAll" : "BLSanctumBridge.Updated").Translate(card.ShortName, sent.Cards);
			if (sent.Events > 0)
				text += " " + (sent.Events == 1 ? "BLSanctumBridge.LogEntry" : "BLSanctumBridge.LogEntries").Translate(sent.Events);
			if (sent.Beside)
				text += " " + "BLSanctumBridge.Beside".Translate();
			List<string> kept = sent.Kept.Select(card.PartLabel).Distinct().ToList();
			if (kept.Count > 0)
				text += " " + "BLSanctumBridge.Kept".Translate(kept.ToCommaList());
			if (card.Parts.Incomplete)
				text += " " + "BLSanctumBridge.Incomplete".Translate();
			Messages.Message(text, MessageTypeDefOf.TaskCompletion, false);
		}

		/// <summary>What went wrong, in words for the player.</summary>
		public static string Text(this SanctumException e, int port) => e.Problem == Problem.Refused
			? "BLSanctumBridge.Problem.Refused".Translate(PawnCard.Label(e.Message))
			: ("BLSanctumBridge.Problem." + e.Problem).Translate(port);
	}
}
