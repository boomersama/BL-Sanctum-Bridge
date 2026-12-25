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
		public void KnowsWhatIsAboutSex(string name, string label, string text) =>
			Assert.True(Subjects.IsSex(Subjects.WordsOf(name + " " + label)) || Subjects.IsSex(text));

		[Theory]
		[InlineData("AskedForDate", "asked for date", "Kit asked Vera to spend the evening together.")]
		[InlineData("Some_Chat", "chat", "Kit flirted with Vera.")]
		[InlineData("InteractionWorker_RomanceAttemptPlus", "", "")]
		[InlineData("BreakUp", "", "")]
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
		public void TheRestIsForEveryone(string name, string label, string text)
		{
			string words = Subjects.WordsOf(name + " " + label + " InteractionWorker");
			Assert.False(Subjects.IsSex(words) || Subjects.IsSex(text) || Subjects.IsRomance(words, text));
		}

		[Theory]
		[InlineData("Rimpsyche_Smalltalk", true)]
		[InlineData("Some_ChitChat", true)]
		[InlineData("small talk", true)]
		[InlineData("DeepTalk", false)]
		[InlineData("Rimpsyche_Conversation", false)]
		public void KnowsSmallTalk(string name, bool small) => Assert.Equal(small, Subjects.IsSmallTalk(Subjects.WordsOf(name)));
	}
}
