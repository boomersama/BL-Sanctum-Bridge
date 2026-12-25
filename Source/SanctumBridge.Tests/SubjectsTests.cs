using Xunit;

namespace SanctumBridge.Tests
{
	public class SubjectsTests
	{
		[Theory]
		[InlineData("RCP_InviteLovin", "Lovin' invitation", "Kit suggested some time alone to Vera.")]
		[InlineData("RCP_CasualLovinAccepted", "", "Kit asked Vera for lovin' with no strings attached. Vera said yes.")]
		[InlineData("TriedHookupWith", "tried hookup", "Kit tried to hook up with Vera.")]
		[InlineData("Some_Chat", "chat", "Kit told Vera a story about sex.")]
		[InlineData("Some_Chat", "chat", "Kit asked if Vera wanted to sleep with him.")]
		[InlineData("Some_Seduction", "", "Kit smiled at Vera.")]
		[InlineData("Some_Chat", "chat", "They made out in the rec room.")]
		[InlineData("Some_Chat", "chat", "Kit slept with a trader.")]
		[InlineData("Some_Chat", "chat", "Kit looked at Vera with lust.")]
		[InlineData("Some_Chat", "chat", "Kit told Vera about the rape.")]
		public void KnowsWhatIsAboutSex(string name, string label, string text) =>
			Assert.True(Subjects.IsSex(Subjects.WordsOf(name + " " + label)) || Subjects.IsSex(text));

		[Theory]
		[InlineData("AskedForDate", "asked for date", "Kit asked Vera to spend the evening together.")]
		[InlineData("Some_Chat", "chat", "Kit flirted with Vera.")]
		[InlineData("InteractionWorker_RomanceAttemptPlus", "", "")]
		[InlineData("BreakUp", "", "")]
		[InlineData("InterrogateIdentity", "", "Vera confronted Tim regarding his romantic history.")]
		[InlineData("RimTalkInteraction", "rimtalk", "Vera, I've had a crush on you since the harvest. Will you be my girlfriend?")]
		[InlineData("RimTalkInteraction", "rimtalk", "Come here and kiss me before the others get back.")]
		[InlineData("RimTalkInteraction", "rimtalk", "I love you, Vera. Marry me.")]
		[InlineData("Insult", "insult", "Vera insulted Tim's lovers.")]
		[InlineData("RimTalkInteraction", "rimtalk", "I'm in love with the doctor.")]
		[InlineData("RimTalkInteraction", "rimtalk", "He kissed me on the cheek!")]
		public void KnowsRomance(string name, string label, string text) =>
			Assert.True(Subjects.IsRomance(Subjects.WordsOf(name + " " + label), text));

		/// <summary>This is what a child does all day.</summary>
		[Theory]
		[InlineData("Rimpsyche_Smalltalk", "smalltalk", "Kit and Tim made small talk about the weather.")]
		[InlineData("Rimpsyche_Conversation", "conversation", "Tim and Vera talked about marriage, and whether her proposal for the new barn makes sense.")]
		[InlineData("AskedForHangout", "asked for hangout", "Kit asked Tim to hang out.")]
		[InlineData("Some_UpdateNews", "news", "Tim updated Vera on the sextant, the drapes, and a farmer in Middlesex called Sexton.")]
		[InlineData("Some_Hug", "hug", "Tim gave Vera a loving hug and told her about his candidate for the harvest.")]
		[InlineData("Chitchat", "chitchat", "Tim and Kit chatted about dates, grapes and rapids.")]
		[InlineData("RimTalkInteraction", "rimtalk", "Can you make out that ship on the horizon? With the naked eye!")]
		[InlineData("RimTalkInteraction", "rimtalk", "I slept with the lights on again. Mom, I love you.")]
		[InlineData("RimTalkInteraction", "rimtalk", "We work out the kinks in the cooler, and then it's chicken breast for dinner!")]
		[InlineData("Insult", "insult", "Vera insulted Tim's hygiene habits, body hair and boots made out of plasteel.")]
		[InlineData("RimTalkInteraction", "rimtalk", "Mom kissed me goodnight. I'm in love with these puppies!")]
		[InlineData("RimTalkInteraction", "rimtalk", "I read a book about the Romans.")]
		// Other languages have words like these for other things.
		[InlineData("Chitchat", "chitchat", "Tim en Vera kletsten over het verleden en over lichaamshaar.")]
		[InlineData("Chitchat", "chitchat", "Tim seksen tane sedum gördü. Inimeseks olemine.")]
		[InlineData("Chitchat", "chitchat", "Tim ve Kit seksek oynadı. Sevgili anneme selam.")]
		[InlineData("Chitchat", "chitchat", "Jeg er seks år gammel og har seksten høns. Jag är sex år.")]
		[InlineData("Chitchat", "chitchat", "Hast du Lust, mit mir zu spielen?")]
		[InlineData("Chitchat", "chitchat", "Kit e Tim hanno parlato di rape.")]
		[InlineData("Chitchat", "chitchat", "Tim a povestit cum a crescut porumbul.")]
		[InlineData("Chitchat", "chitchat", "Tim et Kit ont parlé de romans.")]
		[InlineData("Nuzzle", "nuzzle", "Rex a frotté amoureusement son museau contre le bras de Tim.")]
		[InlineData("Chitchat", "chitchat", "Тим рассказал о секстанте.")]
		[InlineData("Insult", "insult", "Kit ha deriso il genitore di Tim. I suoi genitori ridono.")]
		[InlineData("DisturbingChat", "disturbing chat", "Kit molestó a Tim sobre las molestias de la vida.")]
		[InlineData("Chitchat", "chitchat", "小明和女性朋友聊了聊男性的性格、可能性和重要性。")]
		[InlineData("Chitchat", "chitchat", "这只狗有攻击性行为，但它天性爱玩。她叫做爱莎，我们一起做爱心便当。热情人们")]
		[InlineData("Chitchat", "chitchat", "Timは個性的な絵について話した。慢性的な問題、女性について。")]
		[InlineData("Chitchat", "chitchat", "철수와 영희는 학교 성적에 대해 이야기했다.")]
		[InlineData("Chitchat", "chitchat", "Tim은 보호막 생성기와 확성기를 고쳤다. 자연인, 우연인가.")]
		[InlineData("DeepTalk", "deep talk", "Kit이 Tim과 정부의 음모, 외계인의 음모, 종교적 음모에 대해 이야기함.")]
		[InlineData("SparkJailbreak", "spark jailbreak", "Kit이 Tim에게 탈출을 유혹함.")]
		public void TheRestIsForEveryone(string name, string label, string text)
		{
			string words = Subjects.WordsOf(name + " " + label + " InteractionWorker");
			Assert.False(Subjects.IsSex(words) || Subjects.IsSex(text) || Subjects.IsRomance(words, text));
		}

		/// <summary>What the game's own insults, compliments and talks can be about, at any age.</summary>
		[Theory]
		[InlineData("genitals")]
		[InlineData("pubic hair")]
		[InlineData("sexual prowess")]
		[InlineData("sexual preferences")]
		[InlineData("sexual experience")]
		[InlineData("sex")]
		[InlineData("the art of seduction")]
		[InlineData("animal sexuality")]
		[InlineData("sexual fetishes")]
		[InlineData("seksuele ervaring")]
		[InlineData("schaamhaar")]
		[InlineData("genitaliën")]
		[InlineData("verleiding")]
		[InlineData("seks")]
		[InlineData("owłosienie łonowe")]
		[InlineData("sprawność seksualna")]
		[InlineData("sztuka uwodzenia")]
		[InlineData("pèl púbic")]
		[InlineData("sexe")]
		[InlineData("sexo")]
		[InlineData("vello púbico")]
		[InlineData("pelo pubiano")]
		[InlineData("sedução")]
		[InlineData("la seducción")]
		[InlineData("cinsel yeterliliği")]
		[InlineData("kasık kılları")]
		[InlineData("baştan çıkarma")]
		[InlineData("геніталії")]
		[InlineData("волосся на лобку")]
		[InlineData("сексуальна вправність")]
		[InlineData("спокуса")]
		[InlineData("성기")]
		[InlineData("음모")]
		[InlineData("성적 테크닉")]
		[InlineData("성경험")]
		[InlineData("섹스")]
		[InlineData("유혹")]
		[InlineData("生殖器")]
		[InlineData("阴毛")]
		[InlineData("性能力")]
		[InlineData("性取向")]
		[InlineData("性经验")]
		[InlineData("性诱惑")]
		[InlineData("动物的性行为")]
		[InlineData("恋物癖")]
		[InlineData("性与爱")]
		[InlineData("性技术")]
		[InlineData("性癖")]
		[InlineData("性欲")]
		[InlineData("誘惑")]
		[InlineData("動物的性慾")]
		[InlineData("性與愛")]
		[InlineData("性高潮方式")]
		[InlineData("戀物癖")]
		[InlineData("陰毛")]
		[InlineData("性器")]
		[InlineData("性的能力")]
		[InlineData("性的嗜好")]
		[InlineData("動物の性的欲求")]
		[InlineData("動物の性欲")]
		[InlineData("エッチの力量")]
		[InlineData("セックス")]
		[InlineData("성도덕")]
		[InlineData("동물적인 성생활")]
		[InlineData("organes génitaux")]
		[InlineData("toison pubienne")]
		[InlineData("la séduction")]
		[InlineData("genitali")]
		[InlineData("sesso")]
		[InlineData("la seduzione")]
		[InlineData("fare l’amore")]
		[InlineData("Schamhaare")]
		[InlineData("Verführung")]
		[InlineData("Sexualerfahrung")]
		[InlineData("лобковые волосы")]
		[InlineData("гениталии")]
		[InlineData("о сексе")]
		[InlineData("genitálie")]
		[InlineData("svádění")]
		[InlineData("nemiség")]
		[InlineData("nemi szervek")]
		[InlineData("genitale")]
		[InlineData("seducție")]
		[InlineData("aşk yapmak")]
		[InlineData("bộ phận sinh dục")]
		[InlineData("lông mu")]
		[InlineData("tính dục ở động vật")]
		public void KnowsWhatTheGameItselfSays(string about) => Assert.True(Subjects.IsSex("Vera, Tim: " + about + "."));

		/// <summary>"Sex" is a single sign there, and a part of many words.</summary>
		[Theory]
		[InlineData("在性的问题上，小明和小红交换想法。")]
		[InlineData("小明坐在雪橇犬旁边，他自言自语地说起性取向的话题。")]
		[InlineData("因为小明缺乏性能力，小红反对他。")]
		[InlineData("Timは性についてVeraと穏やかに話しあった.")]
		[InlineData("KitはTimの性的能力をけなした.")]
		public void ATalkAboutSexInChineseAndJapanese(string text) => Assert.True(Subjects.IsSex(text));

		/// <summary>Lovers and romance, which can also come up in any talk of the game's own.</summary>
		[Theory]
		[InlineData("Vera hat Tims Liebhaber beleidigt.")]
		[InlineData("die Romantik")]
		[InlineData("l'amoureux de Tim")]
		[InlineData("les amoureuses")]
		[InlineData("los amantes")]
		[InlineData("d’amants")]
		[InlineData("del romanç")]
		[InlineData("innamorati")]
		[InlineData("l'amante")]
		[InlineData("geliefden")]
		[InlineData("romantiek")]
		[InlineData("kochankowie")]
		[InlineData("Temat rozmowy: romans.")]
		[InlineData("коханці")]
		[InlineData("о любовниках")]
		[InlineData("о любви и романтике")]
		[InlineData("szerelmesek")]
		[InlineData("aşıklar")]
		[InlineData("sevgilileri")]
		[InlineData("người yêu")]
		[InlineData("lãng mạn")]
		[InlineData("연인")]
		[InlineData("연애")]
		[InlineData("恋人")]
		[InlineData("恋愛")]
		[InlineData("小明的情人")]
		[InlineData("浪漫")]
		public void KnowsWhatTheGameCallsRomance(string about) => Assert.True(Subjects.IsRomance("", "Vera, Tim: " + about + "."));

		/// <summary>People can be called anything, and the words of a line are its own.</summary>
		[Fact]
		public void NamesAreNoSubject()
		{
			string[] names = { "Woo", "Lust", "", null, "Mary Jane" };
			Assert.Equal("Tim told - and - about -.", Subjects.Without(names, "Tim told Woo and Lust about Mary Jane."));
			Assert.False(Subjects.IsRomance("", Subjects.Without(names, "Woo easily talked about the weather with Tim.")));
			Assert.True(Subjects.IsRomance("", Subjects.Without(names, "Woo tried to woo Vera.")));
			Assert.True(Subjects.IsSex(Subjects.Without(names, "Lust talked about lust.")));
		}

		/// <summary>In these languages a name has other words right next to it.</summary>
		[Fact]
		public void NamesWithoutSpaces()
		{
			string[] names = { "성기훈", "기훈", "성", "愛子", "Lust" };
			Assert.Equal("-이 -에게 날씨에 대해 한마디 함.", Subjects.Without(names, "성기훈이 Lust에게 날씨에 대해 한마디 함."));
			Assert.Equal("-は-と話した", Subjects.Without(names, "愛子はLustと話した"));
			// A family name of one sign is in half of all words.
			Assert.Equal("Tim이 -의 성기를 모욕함.", Subjects.Without(names, "Tim이 성기훈의 성기를 모욕함."));
		}

		[Theory]
		[InlineData("RCP_Penis", true)]
		[InlineData("RCP_Testicles", true)]
		[InlineData("Genitals", true)]
		[InlineData("RCP_Breast", true)]
		[InlineData("Kit beat Tim in the left nipple.", true)]
		[InlineData("Torso", false)]
		[InlineData("Kit beat Tim in the chest, the pelvis and the left leg.", false)]
		[InlineData("Anushka beat Tim in the left leg.", false)]
		public void KnowsPrivateParts(string what, bool isOne) => Assert.Equal(isOne, Subjects.IsPrivate(Subjects.WordsOf(what)));

		[Theory]
		[InlineData("Rimpsyche_Smalltalk", true)]
		[InlineData("Some_ChitChat", true)]
		[InlineData("small talk", true)]
		[InlineData("DeepTalk", false)]
		[InlineData("Rimpsyche_Conversation", false)]
		public void KnowsSmallTalk(string name, bool small) => Assert.Equal(small, Subjects.IsSmallTalk(Subjects.WordsOf(name)));
	}
}
