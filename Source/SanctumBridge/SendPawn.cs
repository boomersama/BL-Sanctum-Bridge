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

		public static void Clicked(Pawn pawn)
		{
			if (busy)
				return;
			if (!BridgeKey.Saved)
			{
				// The settings page says how to get one.
				Find.WindowStack.Add(new Dialog_ModSettings(SanctumBridgeMod.Instance));
				return;
			}
			_ = Send(pawn);
		}

		private static async Task Send(Pawn pawn)
		{
			busy = true;
			try
			{
				// Everything about the pawn is read here, on the game's own thread.
				PawnCard card = new PawnCard(pawn);
				PawnPicture picture = PawnPicture.Take(pawn);
				card.Image = await Task.Run(() => picture?.ToPng());
				await Send(card, "ask");
			}
			catch (Exception e)
			{
				Failed(e);
			}
			finally
			{
				busy = false;
			}
		}

		private static async Task SendAgain(PawnCard card, string existing)
		{
			if (busy)
				return;
			busy = true;
			try
			{
				await Send(card, existing);
			}
			catch (Exception e)
			{
				Failed(e);
			}
			finally
			{
				busy = false;
			}
		}

		private static async Task Send(PawnCard card, string existing)
		{
			BridgeAnswer answer = await BridgeClient.Send(card.ToJson(existing));
			if (answer.Code == "exists")
				AskAboutExisting(card, answer.Name);
			else if (answer.Ok)
				Done(card, answer);
			else
				Messages.Message("BLSanctumBridge.NotSent".Translate(card.ShortName, answer.Problem()),
					MessageTypeDefOf.RejectInput, false);
		}

		private static void AskAboutExisting(PawnCard card, string name)
		{
			string exists = name.Length == 0 || name == card.ShortName
				? "BLSanctumBridge.Exists".Translate(card.ShortName)
				: "BLSanctumBridge.ExistsNamed".Translate(card.ShortName, name);
			Find.WindowStack.Add(new Dialog_MessageBox(exists + "\n\n" + "BLSanctumBridge.ExistsUpdate".Translate(),
				"BLSanctumBridge.UpdateCard".Translate(), () => _ = SendAgain(card, "update"),
				"Cancel".Translate())
			{
				buttonCText = "BLSanctumBridge.NewCard".Translate(),
				buttonCAction = () => _ = SendAgain(card, "new"),
				buttonCClose = true,
				absorbInputAroundWindow = true
			});
		}

		private static void Done(PawnCard card, BridgeAnswer answer)
		{
			string text = (answer.Code == "updated" ? "BLSanctumBridge.Updated" : "BLSanctumBridge.Sent")
				.Translate(card.ShortName);
			List<string> kept = answer.Kept.Select(card.PartLabel).Distinct().ToList();
			if (kept.Count > 0)
				text += " " + "BLSanctumBridge.Kept".Translate(kept.ToCommaList());
			Messages.Message(text, MessageTypeDefOf.TaskCompletion, false);
		}

		private static void Failed(Exception e)
		{
			Log.Error("[BL] Sanctum Bridge: could not send the pawn: " + e);
			Messages.Message("BLSanctumBridge.Failed".Translate(), MessageTypeDefOf.RejectInput, false);
		}
	}
}
