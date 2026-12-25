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

		private const string Parts = @"genital\w*|penis\w*|vagina\w*|vulva\w*|clitor\w*|testic\w*|scrotum\w*|anus(es)?"
			+ @"|(?<!\b(chicken|turkey|duck) )breasts?|nipples?";

		/// <summary>After the number, as in someone's age.</summary>
		private const string NotSix = @"(?! (år|åring|månader|måneder|dagar|dager|dage|veckor|uker|uger|timmar|timer|gånger|ganger|gange)\b)";

		/// <summary>
		/// Some of these are ordinary words in another language: "rape" are turnips in Italian, "Lust"
		/// is what German children have to play, "cum" is how in Romanian, and "sex" is six in Swedish.
		/// </summary>
		private static readonly Regex Sex = new Regex(@"\b(lovin|love ?making|(make|made|making) love|sex" + NotSix + @"|sexual\w*|sexy"
			+ @"|sexting|(hook|hooks|hooked|hooking)[ -]?ups?|one[ -]night stands?|no strings attached"
			+ @"|(sleep|sleeps|slept|sleeping) with(?! (the|my|his|her|their|one|both) (lights?|lamps?|doors?|windows?|eyes?)\b)"
			+ @"|in bed with|mak(e|es|ing)[ -]?out(?! (the|that|a|an|any|anything|what|who)\b)|made out(?! of\b)"
			+ @"|nud(e|es|ity|ist|ists)|naked(?! (eyes?|truth)\b)\w*|undress\w*|erotic\w*|sensual\w*|lewd\w*"
			+ @"|(?-i:lust)|lust(s|ed|ing|ful|fully)|horny|arous\w*|seduc\w*|intimacy|intimate(ly)?|orgasm\w*|masturbat\w*"
			+ @"|copulat\w*|fornicat\w*|(?<!\b(di|le|delle|con|mangiare|cucinare|coltivare) )rap(e|es|ed|ing|ist|ists)"
			+ @"|molest(s|ed|ing|er|ers|ation)?|porn\w*|fetish\w*|bdsm|kinky|kinks?(?! (in|out)\b)|pub(ic|es)"
			+ @"|(blow|hand)[ -]?jobs?|(?<=\b(to|of|my|your|his|her|their|the|some|you|with|made) )cum|cumming|condoms?"
			+ @"|virgin(s|ity)?|prostitut\w*|brothels?|strip[ -]?tease|" + Parts + @")\b", Options);

		/// <summary>Chinese and Japanese have no spaces. This is where a word starts there, near enough.</summary>
		private const string Han = @"\p{IsCJKUnifiedIdeographs}",
			Start = "(?<![" + Han + "-[的了到于於论論谈談聊就在对對和與与及起乏]])";

		/// <summary>
		/// The same for what the game says in its other languages. There is no end to those, so this has
		/// what its own lines are made of.
		/// </summary>
		private static readonly Regex SexAbroad = new Regex(@"\b(seks(?!en|ek|ta|te)" + NotSix + @"|sex[ueoá]|szex(?!t)|sess(o|ual)|секс(?!т)|сэкс|σεξ"
			+ @"|g[eé]nit[aá]|геніт|генитал|γεννητικ|p[úu]bi|лобк|schaamha|schamha|łonow|cinsel|kasık kıl|fetis|fetiş|fetysz|fétich"
			+ @"|фетиш|sedu[cçz]|sédu|uwodz|uwiedz|verleid|verführ|sváděn|спокус|соблазн|baştan çıkar|k[öø]nsorgan|kjønnsorgan"
			+ @"|nemi(ség| szerv)|szemérem|sukupuolieli|häpykarv|(tình|sinh|tính) dục|lông mu\b|fare l.amore|aşk yap)"
			// Korean
			+ @"|섹스|(?<![가-힣])성(기(?!사)|경험|생활|관계|도덕)|성적 (테크닉|취향|매력|능력|경험)"
			+ @"|(?<!(정부|외계인)의 |종교적 )음모(?!론)|(?<!탈출을 )유혹"
			// Japanese
			+ @"|セックス|エッチ(?!ング)|誘惑|(?<![" + Han + @"])性(的(?!少数)|(?=について|と))"
			// Chinese, and some Japanese
			+ @"|生殖器|[阴陰]毛|[恋戀]物癖|(?<!叫)做[爱愛](?![心好国國])|" + Start + @"性(器|能力|取向|经验|經驗|経験|行为|行為|诱惑|生活|关系|關係"
			+ @"|癖|交|高潮|[欲慾爱愛]|[与與和][爱愛]|技[巧术術])"
			+ @"|(关于|關於|[论論谈談聊到了就在])性(?=$|\W|的[话話問问][题題])", Options);

		/// <summary>Only for what an interaction is called: people also talk about dates and proposals.</summary>
		private static readonly Regex Romance = new Regex(@"\b(romanc\w*|romantic\w*|flirt\w*|dat(e|es|ed|ing)|marri\w*|marry\w*"
			+ @"|propos(e|es|ed|ing|al|als)|(break|breaks|breaking|broke)[ -]?ups?|kiss\w*|lovers?|courtship|courting|crush(es)?"
			+ @"|woo(s|ed|ing)?|polyamor\w*)\b", Options);

		private static readonly Regex Flirting = new Regex(@"\b(romanc(e|es|ed|ing)|romantic\w*|flirt\w*|woo(s|ed|ing)?|on a date"
			+ @"|crush on|(girl|boy)friends?|marry me|in love with(?! (its|these|those)\b)|lovers?"
			+ @"|kiss(es|ed|ing)? (me|you|him|her|them|on the lips)(?! (good ?-?night|good-?bye|better|on the forehead)\b))\b", Options);

		/// <summary>What the game calls romance and lovers in its other languages.</summary>
		private static readonly Regex FlirtingAbroad = new Regex(@"\b(rom[aáà]nti|nawiązać romans\b|romanç|романти|liebhaber"
			+ @"|amoureu(x|ses?)\b|amant(s|e|es)?\b|innamorat|geliefden|kochank|коханц|любовник|szerelmes|aşıklar|sevgili(ler|si|m\b)|ile sevgili"
			+ @"|lãng mạn|người yêu)|[:""] ?romans\b|恋人|恋愛|(?<![가-힣])연(인|애)|(?<![热熱同爱愛感心事表])情人|浪漫", Options);

		private static readonly Regex Private = new Regex(@"\b(" + Parts + @")\b", Options);

		private static readonly Regex Small = new Regex(@"\b(chit|small)[ -]?(chat|talk)\w*", Options);

		private static readonly Regex Seams = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[_.]+", RegexOptions.CultureInvariant);

		/// <summary>The words of a name in the game's files: "RCP_InviteLovin".</summary>
		public static string WordsOf(string name) => Seams.Replace(name ?? "", " ");

		/// <summary>A text without the names in it: someone can be called Woo, or Lust.</summary>
		public static string Without(IEnumerable<string> names, string text) =>
			names.Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderByDescending(n => n.Length)
				.Aggregate(text, (t, name) => Regex.Replace(t, Whole(name), "-"));

		private const string Kana = Han + @"\p{IsHiragana}\p{IsKatakana}", Signs = Kana + "가-힣";

		/// <summary>
		/// A name, but not when it is a part of a word. Chinese and Japanese have no spaces, and Korean
		/// has its particles right behind a name. One of a single sign is in too many words to tell.
		/// </summary>
		private static string Whole(string name)
		{
			string whole = Regex.Escape(name);
			if (Regex.IsMatch(name, "^[" + Signs + "]$"))
				return @"(?<!\w)" + whole + @"(?!\w)";
			return (Regex.IsMatch(name, "^[" + Kana + "]") ? "" : Regex.IsMatch(name, "^[가-힣]") ? @"(?<!\w)"
				: @"(?<![\w-[" + Signs + "]])") + whole + (Regex.IsMatch(name, "[" + Signs + "]$") ? "" : @"(?![\w-[" + Signs + "]])");
		}

		/// <param name="what">What it is called, or what the log says about it.</param>
		public static bool IsSex(string what) => Sex.IsMatch(what) || SexAbroad.IsMatch(what);

		/// <param name="name">What it is called.</param>
		/// <param name="text">What the log says about it.</param>
		public static bool IsRomance(string name, string text) =>
			Romance.IsMatch(name) || Flirting.IsMatch(text) || FlirtingAbroad.IsMatch(text);

		/// <summary>Whether something names a private part, such as one that someone was hit in.</summary>
		public static bool IsPrivate(string what) => Private.IsMatch(what);

		public static bool IsSmallTalk(string name) => Small.IsMatch(name);
	}
}
