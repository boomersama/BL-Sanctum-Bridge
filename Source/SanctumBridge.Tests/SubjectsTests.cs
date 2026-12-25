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
		[InlineData("Chitchat", "chitchat", "Tim en Vera kletsten over het verleden en over lichaamshaar.")]
		[InlineData("Chitchat", "chitchat", "Tim seksen tane sedum gördü. Inimeseks olemine.")]
		[InlineData("Chitchat", "chitchat", "小明和女性朋友聊了聊男性的性格、可能性和重要性。")]
		[InlineData("Chitchat", "chitchat", "철수와 영희는 학교 성적에 대해 이야기했다.")]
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
		public void KnowsWhatTheGameItselfSays(string about) => Assert.True(Subjects.IsSex("Vera, Tim: " + about + "."));

		[Fact]
		public void ATalkAboutSexInChinese() => Assert.True(Subjects.IsSex("在性的问题上，小明和小红交换想法。"));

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

		[Theory]
		[InlineData("RCP_Penis", true)]
		[InlineData("RCP_Testicles", true)]
		[InlineData("Genitals", true)]
		[InlineData("RCP_Breast", true)]
		[InlineData("Kit beat Tim in the left nipple.", true)]
		[InlineData("Torso", false)]
		[InlineData("Kit beat Tim in the chest, the pelvis and the left leg.", false)]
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
