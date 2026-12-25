using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SanctumBridge
{
	/// <summary>
	/// What an interaction is about, going by its words. Mods add all kinds of them, and nothing in
	/// the game says which are about sex or romance. Even the game's own small talk can be. It rather
	/// takes one too many for that: then a child's log goes without a line. Knows nothing of the game.
	/// </summary>
	internal static class Subjects
	{
		private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

		private const string Parts = @"genital\w*|penis\w*|vagina\w*|vulva\w*|clitor\w*|testic\w*|scrotum\w*|anus\w*"
			+ @"|(?<!\b(chicken|turkey|duck) )breasts?|nipples?";

		private static readonly Regex Sex = new Regex(@"\b(lovin|love ?making|(make|made|making) love|sex|sexual\w*|sexy|sexting"
			+ @"|(hook|hooks|hooked|hooking)[ -]?ups?|one[ -]night stands?|no strings attached"
			+ @"|(sleep|sleeps|slept|sleeping) with(?! (the|my|his|her|their|one|both) (lights?|lamps?|doors?|windows?|eyes?)\b)"
			+ @"|in bed with|mak(e|es|ing)[ -]?out(?! (the|that|a|an|any|anything|what|who)\b)|made out(?! of\b)"
			+ @"|nud(e|es|ity|ist|ists)|naked(?! (eyes?|truth)\b)\w*|undress\w*|erotic\w*|sensual\w*|lewd\w*"
			+ @"|lust|lust(s|ed|ing|ful|fully)|horny|arous\w*|seduc\w*|intimacy|intimate(ly)?|orgasm\w*|masturbat\w*|copulat\w*"
			+ @"|fornicat\w*|rap(e|es|ed|ing|ist|ists)|molest\w*|porn\w*|fetish\w*|bdsm|kinky|kinks?(?! (in|out)\b)|pub(ic|es)"
			+ @"|(blow|hand)[ -]?jobs?|cum|cumming|condoms?|virgin(s|ity)?|prostitut\w*|brothels?|strip[ -]?tease|" + Parts + @")\b",
			Options);

		/// <summary>
		/// The same for what the game says in its other languages. There is no end to those, so this has
		/// what its own lines are made of.
		/// </summary>
		private static readonly Regex SexAbroad = new Regex(@"\b(seks(?!en\b)|sex[ueoá]|szex|sess(o|ual)|секс|сэкс|σεξ|genit|геніт|генит"
			+ @"|γεννητικ|p[úu]bi|лобк|schaamha|schamha|łonow|cinsel|kasık kıl|fetis|fetiş|fetysz|fétich|фетиш|sedu[cçz]|sédu|uwodz"
			+ @"|uwiedz|verleid|verführ|спокус|соблазн|baştan çıkar|k[öø]nsorgan|kjønnsorgan|nemi szerv|szemérem|sukupuolieli"
			+ @"|häpykarv|tình dục)|섹스|성기(?!사)|성경험|성생활|성관계|성적 (테크닉|취향|매력|능력|경험)|음모|유혹|セックス|性的な"
			+ @"|生殖器|[阴陰]毛|(?<![男女])性(器|能力|取向|经验|經驗|経験|行为|行為|诱惑|誘惑|生活|关系|關係|癖|爱|愛|技巧|交)|[恋戀]物癖|做[爱愛]"
			+ @"|(关于|關於|[论論谈談聊到了就在])性(?=$|\W|的[话話问問][题題])", Options);

		/// <summary>Only for what an interaction is called: people also talk about dates and proposals.</summary>
		private static readonly Regex Romance = new Regex(@"\b(romanc\w*|romantic\w*|flirt\w*|dat(e|es|ed|ing)|marri\w*|marry\w*"
			+ @"|propos(e|es|ed|ing|al|als)|(break|breaks|breaking|broke)[ -]?ups?|kiss\w*|lovers?|courtship|courting|crush(es)?"
			+ @"|woo(s|ed|ing)?|polyamor\w*)\b", Options);

		private static readonly Regex Flirting = new Regex(@"\b(romanc(e|es|ed|ing)|romantic\w*|flirt\w*|woo(s|ed|ing)?|on a date"
			+ @"|crush on|(girl|boy)friends?|marry me|in love with|lovers?|kiss(es|ed|ing)? (me|you|him|her|them|on the lips))\b", Options);

		private static readonly Regex Private = new Regex(@"\b(" + Parts + @")\b", Options);

		private static readonly Regex Small = new Regex(@"\b(chit|small)[ -]?(chat|talk)\w*", Options);

		private static readonly Regex Seams = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[_.]+", RegexOptions.CultureInvariant);

		/// <summary>The words of a name in the game's files: "RCP_InviteLovin".</summary>
		public static string WordsOf(string name) => Seams.Replace(name ?? "", " ");

		/// <summary>A text without the names in it: someone can be called Woo, or Lust.</summary>
		public static string Without(IEnumerable<string> names, string text) =>
			names.Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderByDescending(n => n.Length)
				.Aggregate(text, (t, name) => Regex.Replace(t, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", "-"));

		/// <param name="what">What it is called, or what the log says about it.</param>
		public static bool IsSex(string what) => Sex.IsMatch(what) || SexAbroad.IsMatch(what);

		/// <param name="name">What it is called.</param>
		/// <param name="text">What the log says about it.</param>
		public static bool IsRomance(string name, string text) => Romance.IsMatch(name) || Flirting.IsMatch(text);

		/// <summary>Whether something names a private part, such as one that someone was hit in.</summary>
		public static bool IsPrivate(string what) => Private.IsMatch(what);

		public static bool IsSmallTalk(string name) => Small.IsMatch(name);
	}
}
