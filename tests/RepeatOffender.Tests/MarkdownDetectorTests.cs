using RepeatOffender.Core;

namespace RepeatOffender.Tests;

public class MarkdownDetectorTests
{
    [Theory]
    [InlineData("# Repeat Offender\n\nSome text.")]
    [InlineData("Here it is:\n\n```csharp\nvar x = 1;\n```")]
    [InlineData("> quoted\nreply")]
    [InlineData("| a | b |\n|---|---|\n| 1 | 2 |")]
    [InlineData("Steps:\n- one\n- two")]
    [InlineData("Run **dotnet build** then `dotnet test`.")]
    [InlineData("See [the docs](https://example.com) and **this**.")]
    public void Spots_markdown(string text) => Assert.True(MarkdownDetector.LooksLikeMarkdown(text));

    [Theory]
    [InlineData("")]
    [InlineData("just a sentence")]
    [InlineData("https://example.com/crime-scene")]
    [InlineData("5 * 3 = 15")]
    [InlineData("- a lone dash line")]
    [InlineData("C:\\Code\\new clips\\file_name_here.txt")]
    [InlineData("#hashtag without a space")]
    public void Leaves_plain_text_alone(string text) => Assert.False(MarkdownDetector.LooksLikeMarkdown(text));
}
