using Xunit;

namespace SanctumBridge.Tests
{
	public class CardTextTests
	{
		[Theory]
		[InlineData(null, "")]
		[InlineData("  a\r\nb\rc  ", "a\nb\nc")]
		[InlineData("a\u0000b\u0007c\ue000d\u007f", "abcd")]
		[InlineData("whole \ud83d\ude00", "whole \ud83d\ude00")]
		public void Tidies(string text, string expected) => Assert.Equal(expected, CardText.Tidy(text));

		[Fact]
		public void MendsHalvesOfCharacters() =>
			Assert.Equal("half \ufffd done", CardText.Tidy("half \ud83d done"));

		[Theory]
		[InlineData("{{user}}", "user")]
		[InlineData("{{char::description}}\n{% raw %} {# x #} \\{", "char::description\n% raw % # x # \\")]
		[InlineData("{\u0001{char}\ue004}", "char")]
		public void ValuesNeverRun(string text, string expected) => Assert.Equal(expected, CardText.Plain(text));

		[Fact]
		public void LabelsHaveNoBracesAndNoLineBreaks() =>
			Assert.Equal("Vera setvar::a::b Doc", CardText.Label(" Vera\n{{setvar::a::b}}\tDoc "));
	}
}
