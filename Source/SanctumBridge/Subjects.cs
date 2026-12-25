using System.Text.RegularExpressions;

namespace SanctumBridge
{
	/// <summary>
	/// What an interaction is about, going by its words. Mods add all kinds of them, and nothing in
	/// the game says which are about sex or romance. It rather takes one too many for that: then a
	/// child's log goes without a line. Knows nothing of the game.
	/// </summary>
	internal static class Subjects
	{
		private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

		private static readonly Regex Sex = new Regex(@"\b(lovin|love ?making|(make|made|making) love|sex|sexual\w*|sexy|sexting"
			+ @"|(hook|hooks|hooked|hooking)[ -]?ups?|one[ -]night stands?|no strings attached|(sleep|sleeps|slept|sleeping) with"
			+ @"|in bed with|mak(e|es|ing)[ -]?out|made out|nud(e|es|ity|ist|ists)|naked\w*|undress\w*|erotic\w*|sensual\w*|lewd\w*"
			+ @"|lust|lust(s|ed|ing|ful|fully)|horny|arous\w*|seduc\w*|intimacy|intimate(ly)?|orgasm\w*|masturbat\w*|copulat\w*"
			+ @"|fornicat\w*|rap(e|es|ed|ing|ist|ists)|molest\w*|porn\w*|fetish\w*|bdsm|kink(s|y)?|genital\w*|penis\w*|vagina\w*"
			+ @"|breasts?|nipples?|(blow|hand)[ -]?jobs?|cum|cumming|condoms?|virgin(s|ity)?|prostitut\w*|brothels?|strip[ -]?tease)\b", Options);

		/// <summary>Only for what an interaction is called: people also talk about dates and proposals.</summary>
		private static readonly Regex Romance = new Regex(@"\b(romanc\w*|romantic\w*|flirt\w*|dat(e|es|ed|ing)|marri\w*|marry\w*"
			+ @"|propos(e|es|ed|ing|al|als)|(break|breaks|breaking|broke)[ -]?ups?|kiss\w*|lovers?|courtship|courting|crush(es)?"
			+ @"|woo(s|ed|ing)?|polyamor\w*)\b", Options);

		private static readonly Regex Flirting = new Regex(@"\b(romanc(e|es|ed|ing)|romantic\w*|flirt\w*|woo(s|ed|ing)?|on a date)\b",
			Options);

		private static readonly Regex Small = new Regex(@"\b(chit|small)[ -]?(chat|talk)\w*", Options);

		private static readonly Regex Seams = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[_.]+", RegexOptions.CultureInvariant);

		/// <summary>The words of a name in the game's files: "RCP_InviteLovin".</summary>
		public static string WordsOf(string name) => Seams.Replace(name ?? "", " ");

		/// <param name="what">What it is called, or what the log says about it.</param>
		public static bool IsSex(string what) => Sex.IsMatch(what);

		/// <param name="name">What it is called.</param>
		/// <param name="text">What the log says about it.</param>
		public static bool IsRomance(string name, string text) => Romance.IsMatch(name) || Flirting.IsMatch(text);

		public static bool IsSmallTalk(string name) => Small.IsMatch(name);
	}
}
