using System.Collections.Generic;
using Xunit;

namespace SanctumBridge.Tests
{
	public class CardTextTests
	{
		private static readonly HashSet<string> Fields = new HashSet<string> { "age", "traits" };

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
		[InlineData("{{user}}", "\\{\\{user\\}\\}")]
		[InlineData("{{char::description}} {% raw %}", "\\{\\{char::description\\}\\} \\{% raw %\\}")]
		public void ValuesNeverRun(string text, string expected) => Assert.Equal(expected, CardText.Plain(text));

		[Fact]
		public void LabelsHaveNoBracesAndNoLineBreaks() =>
			Assert.Equal("Vera setvar::a::b Doc", CardText.Label(" Vera\n{{setvar::a::b}}\tDoc "));

		[Theory]
		[InlineData("Age: {{char::age}}, {{char}} and {{user}}", "Age: {{char::age}}, {{char}} and {{user}}")]
		// A text that points at a text could point at itself.
		[InlineData("{{char::description}}", "\\{\\{char::description\\}\\}")]
		[InlineData("{{setvar::a::b}} {{char::age}} {x}", "\\{\\{setvar::a::b\\}\\} {{char::age}} \\{x\\}")]
		[InlineData("{{{char::age}}}", "\\{{{char::age}}\\}")]
		[InlineData("{{{{char}}}}", "\\{\\{{{char}}\\}\\}")]
		[InlineData("{{char::ag\u0001e}}", "{{char::age}}")]
		public void TextsKeepOnlyTheirOwnMacros(string text, string expected) =>
			Assert.Equal(expected, CardText.WithMacros(text, Fields));
	}
}
