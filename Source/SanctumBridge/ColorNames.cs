using UnityEngine;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// The word for a skin or hair color. Grays are told apart by brightness alone; everything
	/// else goes by hue first, so a gray never turns into a brown and a red stays red.
	/// </summary>
	internal static class ColorNames
	{
		public static string Skin(Color color) => Word(color, true);
		public static string Hair(Color color) => Word(color, false);

		private static string Word(Color color, bool skin) => ("BLSanctumBridge.Color." + Name(color, skin)).Translate();

		internal static string Name(Color color, bool skin)
		{
			float bright = Mathf.Max(color.r, color.g, color.b);
			float spread = bright - Mathf.Min(color.r, color.g, color.b);
			float strong = bright > 0f ? spread / bright : 0f;
			float hue = Hue(color, bright, spread);
			bool earthy = hue >= 12f && hue < 50f;

			if (bright < 0.13f)
				return "Black";
			bool paleSkin = skin && earthy && bright > 0.85f;
			if (strong < (paleSkin ? 0.05f : 0.12f))
				return bright < 0.24f ? "Black" : bright < 0.45f ? "DarkGray" : bright < 0.7f ? "Gray"
					: bright < 0.88f ? "LightGray" : "White";
			// The game's "mid-black" hair has a touch of brown that nobody would call brown.
			if (!skin && bright < 0.35f && strong < 0.2f)
				return "Black";
			if (hue >= 345f || hue < 12f)
				return bright > 0.75f && strong < 0.45f ? "Pink" : bright < 0.45f ? "DarkRed" : "Red";
			if (earthy)
				return skin ? EarthySkin(hue, strong, bright) : EarthyHair(hue, strong, bright);
			if (hue < 70f)
				return "Yellow";
			if (hue < 165f)
				return "Green";
			if (hue < 190f)
				return "Teal";
			if (hue < 243f)
				return "Blue";
			return hue < 290f || bright <= 0.7f ? "Purple" : "Pink";
		}

		private static string EarthySkin(float hue, float strong, float bright)
		{
			if (strong > 0.65f && bright > 0.75f)
				return hue < 38f ? "Orange" : "Yellow";
			if (hue >= 40f && strong > 0.4f)
				return "Yellow";
			if (bright >= 0.82f)
				return strong < 0.1f ? "Pale" : strong < 0.2f ? "Fair" : strong < 0.33f ? "Light"
					: strong < 0.5f ? "Tan" : "LightBrown";
			return bright >= 0.65f ? "LightBrown" : bright >= 0.42f ? "Brown" : "DarkBrown";
		}

		private static string EarthyHair(float hue, float strong, float bright)
		{
			if (strong > 0.85f && bright > 0.95f)
				return hue < 38f ? "Orange" : "Yellow";
			if (bright >= 0.65f)
				return strong > 0.62f && hue < 38f ? "Ginger" : bright >= 0.8f || hue >= 30f ? "Blond" : "LightBrown";
			if (bright >= 0.4f)
				return strong > 0.6f && hue < 22f ? "Auburn" : "Brown";
			return "DarkBrown";
		}

		/// <summary>0 is red, 120 green, 240 blue.</summary>
		private static float Hue(Color c, float bright, float spread)
		{
			if (spread <= 0f)
				return 0f;
			float hue = bright == c.r ? (c.g - c.b) / spread
				: bright == c.g ? (c.b - c.r) / spread + 2f : (c.r - c.g) / spread + 4f;
			return (hue < 0f ? hue + 6f : hue) * 60f;
		}
	}
}
