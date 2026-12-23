using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SanctumBridge
{
	/// <summary>
	/// Makes text safe for a card. Names and descriptions come from the player and from mods, and
	/// {{...}} and {%...%} mean something in a card. Here they are data: they show as written, and
	/// never run as a macro or a template in Sanctum.
	/// </summary>
	internal static class CardText
	{
		/// <summary>Control characters, and the private characters Sanctum's macros use as marks.</summary>
		private static readonly Regex Hidden = new Regex(
			"[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f\ue000-\uf8ff]", RegexOptions.CultureInvariant);
		private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.CultureInvariant);
		private static readonly Regex OwnMacro = new Regex(
			@"\{\{(?:char|user|char::(?<key>[a-z0-9_]{1,40}))\}\}", RegexOptions.CultureInvariant);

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

		/// <summary>For a field's value. A brace with a backslash prints as a plain one.</summary>
		public static string Plain(string text) => Escape(Tidy(text));

		/// <summary>For names and titles, which also show where braces with a backslash would look odd.</summary>
		public static string Label(string text) => Spaces.Replace(NoBraces(text), " ").Trim();

		public static string NoBraces(string text) => Tidy(text).Replace("{", "").Replace("}", "").Trim();

		/// <summary>
		/// For the card's texts. Leaves {{char}}, {{user}} and {{char::key}} working, the last only
		/// for <paramref name="fields"/>, whose own braces are plain. A text that points at a text
		/// could point at itself, and grow without end.
		/// </summary>
		public static string WithMacros(string text, ICollection<string> fields)
		{
			text = Tidy(text);
			StringBuilder result = new StringBuilder(text.Length);
			int at = 0;
			foreach (Match macro in OwnMacro.Matches(text))
			{
				Group key = macro.Groups["key"];
				if (key.Success && !fields.Contains(key.Value))
					continue;
				result.Append(Escape(text.Substring(at, macro.Index - at))).Append(macro.Value);
				at = macro.Index + macro.Length;
			}
			return result.Append(Escape(text.Substring(at))).ToString();
		}

		private static string Escape(string text) => text.Replace("{", "\\{").Replace("}", "\\}");
	}
}
