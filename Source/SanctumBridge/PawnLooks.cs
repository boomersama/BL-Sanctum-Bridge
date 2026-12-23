using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SanctumBridge
{
	/// <summary>What a pawn looks like, in words: the game only has pictures and colors for it.</summary>
	internal static class PawnLooks
	{
		public static string Describe(Pawn pawn)
		{
			List<string> lines = new List<string>();
			void Add(string key, params NamedArgument[] args) =>
				lines.Add(("BLSanctumBridge.Looks." + key).Translate(args).Resolve());

			string build = Build(pawn.story.bodyType);
			if (build != null)
				Add("Build", build);
			Add("Skin", ColorNames.Skin(pawn.story.SkinColor));
			// Babies have hair on paper, but the game doesn't draw it yet.
			HairDef hair = pawn.DevelopmentalStage.Baby() ? null : pawn.story.hairDef;
			if (hair != null && (hair.noGraphic || hair == HairDefOf.Bald))
				Add("NoHair", hair.label);
			else if (hair != null)
			{
				string color = ColorNames.Hair(pawn.story.HairColor);
				// Many hair mods only number their styles ("ABChair19"), which says nothing about the look.
				if (hair.label.NullOrEmpty() || hair.label.Any(char.IsDigit))
					Add("HairColor", color);
				else
					Add("Hair", color, hair.label);
			}
			BeardDef beard = pawn.style?.beardDef;
			if (beard != null && !beard.noGraphic && beard != BeardDefOf.NoBeard)
				Add("Beard", beard.label);
			List<string> tattoos = new[] { pawn.style?.FaceTattoo, pawn.style?.BodyTattoo }
				.Where(t => t != null && !t.noGraphic && t != TattooDefOf.NoTattoo_Face && t != TattooDefOf.NoTattoo_Body)
				.Select(t => t.label).ToList();
			if (tattoos.Count > 0)
				Add("Tattoos", tattoos.ToCommaList());
			List<string> worn = (pawn.apparel?.WornApparel ?? new List<Apparel>())
				.Select(a => GenLabel.ThingLabel(a.def, a.Stuff)).Distinct().ToList();
			if (worn.Count > 0)
				Add("Wearing", worn.ToCommaList());
			return lines.ToLineList();
		}

		private static string Build(BodyTypeDef body)
		{
			if (body == null)
				return null;
			string key = "BLSanctumBridge.Build." + body.defName;
			if (PawnCard.HasText(key))
				return key.Translate();
			return body.label.NullOrEmpty() ? null : body.label;
		}
	}
}
