using System.Text.RegularExpressions;

namespace RepeatOffender.Core;

// Guesses whether copied text is Markdown, so the preview can show it formatted.
// Plain text stays plain: rendering it would eat its asterisks and join its lines.
public static partial class MarkdownDetector
{
    // Any one of these is enough: a heading, a code fence, a quote or a table divider.
    [GeneratedRegex(@"^(#{1,6} \S|```|~~~|> \S|\|? *:?-{3,}:? *\|)", RegexOptions.Multiline)]
    private static partial Regex StrongSign();

    // These turn up in plain text too, so it takes two of them.
    [GeneratedRegex(@"^ *([-*+]|\d{1,3}[.)]) \S|\*\*[^*\n]+\*\*|`[^`\n]+`|\[[^\]\n]+\]\([^)\s]+\)", RegexOptions.Multiline)]
    private static partial Regex WeakSign();

    public static bool LooksLikeMarkdown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (StrongSign().IsMatch(text)) return true;
        return WeakSign().Matches(text).Count >= 2;
    }
}
