using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	/// <summary>What a pawn looks like, in words: the game only has pictures and colors for it.</summary>
	internal static class PawnLooks
	{
		private static readonly (string key, Color color)[] HairColors =
		{
			("Black", new Color(0.2f, 0.2f, 0.2f)),
			("DarkBrown", new Color(0.31f, 0.21f, 0.13f)),
			("Brown", new Color(0.50f, 0.33f, 0.19f)),
			("LightBrown", new Color(0.72f, 0.55f, 0.33f)),
			("Blond", new Color(0.93f, 0.79f, 0.61f)),
			("Auburn", new Color(0.60f, 0.25f, 0.13f)),
			("Ginger", new Color(0.86f, 0.46f, 0.16f)),
			("Gray", new Color(0.60f, 0.60f, 0.60f)),
			("White", new Color(0.93f, 0.93f, 0.93f)),
			("Red", new Color(0.80f, 0.12f, 0.12f)),
			("Pink", new Color(0.90f, 0.50f, 0.70f)),
			("Purple", new Color(0.50f, 0.28f, 0.70f)),
			("Blue", new Color(0.25f, 0.40f, 0.80f)),
			("Green", new Color(0.30f, 0.60f, 0.30f))
		};

		private static readonly (string key, Color color)[] SkinColors =
		{
			("Pale", new Color(0.95f, 0.93f, 0.88f)),
			("Fair", new Color(1.00f, 0.94f, 0.84f)),
			("Light", new Color(1.00f, 0.94f, 0.74f)),
			("Tan", new Color(0.89f, 0.62f, 0.35f)),
			("Brown", new Color(0.65f, 0.45f, 0.25f)),
			("DarkBrown", new Color(0.45f, 0.32f, 0.17f)),
			("Gray", new Color(0.60f, 0.60f, 0.62f)),
			("White", new Color(1.00f, 1.00f, 1.00f)),
			("Black", new Color(0.16f, 0.16f, 0.18f)),
			("Red", new Color(0.75f, 0.25f, 0.22f)),
			("Orange", new Color(0.90f, 0.50f, 0.15f)),
			("Yellow", new Color(0.90f, 0.85f, 0.30f)),
			("Green", new Color(0.45f, 0.65f, 0.35f)),
			("Blue", new Color(0.40f, 0.55f, 0.80f)),
			("Purple", new Color(0.58f, 0.40f, 0.68f)),
			("Pink", new Color(0.92f, 0.60f, 0.66f))
		};

		public static string Describe(Pawn pawn)
		{
			List<string> lines = new List<string>();
			void Add(string key, params NamedArgument[] args) =>
				lines.Add(("BLSanctumBridge.Looks." + key).Translate(args).Resolve());

			string build = Build(pawn.story.bodyType);
			if (build != null)
				Add("Build", build);
			Add("Skin", ColorName("Skin", SkinColors, pawn.story.SkinColor));
			HairDef hair = pawn.story.hairDef;
			if (hair != null && (hair.noGraphic || hair == HairDefOf.Bald))
				Add("HairOnly", hair.label);
			else if (hair != null)
				Add("Hair", ColorName("Hair", HairColors, pawn.story.HairColor), hair.label);
			if (pawn.style?.beardDef != null && !pawn.style.beardDef.noGraphic && pawn.style.beardDef != BeardDefOf.NoBeard)
				Add("Beard", pawn.style.beardDef.label);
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
			if (key.CanTranslate())
				return key.Translate();
			return body.label.NullOrEmpty() ? null : body.label;
		}

		private static string ColorName(string kind, (string key, Color color)[] names, Color color)
		{
			// Weighted the way eyes see brightness, so dark browns and blacks come out right.
			float Distance(Color c)
			{
				float r = c.r - color.r, g = c.g - color.g, b = c.b - color.b;
				return 2f * r * r + 4f * g * g + 3f * b * b;
			}
			return ("BLSanctumBridge." + kind + "Color." + names.MinBy(n => Distance(n.color)).key).Translate();
		}
	}
}
