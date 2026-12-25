using System.Text;
using System.Text.RegularExpressions;

namespace SanctumBridge
{
	/// <summary>
	/// Makes text safe for a card. Names and descriptions come from the player and from mods, and
	/// {{...}} and {%...%} mean something in a card. Here they are data, so braces go, and nothing
	/// from the game ever runs as a macro or a template in Sanctum.
	/// </summary>
	internal static class CardText
	{
		/// <summary>
		/// Control characters, the private characters Sanctum's macros use as marks, and one that
		/// is a space to Sanctum and nothing here.
		/// </summary>
		private static readonly Regex Hidden = new Regex(
			"[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f\ue000-\uf8ff\ufeff]", RegexOptions.CultureInvariant);
		private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.CultureInvariant);

		/// <summary>Line breaks as \n, no control characters and no halves of characters.</summary>
		public static string Tidy(string text)
		{
			if (string.IsNullOrEmpty(text))
				return "";
			StringBuilder whole = new StringBuilder(text.Length);
			foreach (Rune rune in text.EnumerateRunes())
				whole.Append(rune.ToString());
			return Hidden.Replace(whole.Replace("\r\n", "\n").Replace('\r', '\n').ToString(), "").Trim();
		}

		/// <summary>For the card's texts and the values of its fields.</summary>
		public static string Plain(string text) => Tidy(text).Replace("{", "").Replace("}", "").Trim();

		/// <summary>For names and titles, which are one line.</summary>
		public static string Label(string text) => Spaces.Replace(Plain(text), " ").Trim();
	}
}
