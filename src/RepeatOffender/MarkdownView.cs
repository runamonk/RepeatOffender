using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace RepeatOffender;

// Turns Markdown into plain Avalonia controls for the preview: headings, lists, code, quotes, tables,
// and bold, italic, code and links inside text. Read-only, so there's no editor or HTML involved.
internal static class MarkdownView
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseEmphasisExtras().UseAutoLinks().Build();

    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, monospace");

    internal static Control Build(string markdown, double fontSize)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var block in Markdown.Parse(markdown.Replace("\r\n", "\n"), Pipeline))
            if (Block(block, fontSize) is { } control) panel.Children.Add(control);
        return panel;
    }

    private static Control? Block(Block block, double fontSize)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var title = Text(heading.Inline, fontSize * heading.Level switch { 1 => 1.5, 2 => 1.3, 3 => 1.15, _ => 1 });
                title.FontWeight = FontWeight.SemiBold;
                return title;
            case ParagraphBlock paragraph:
                return Text(paragraph.Inline, fontSize);
            case ListBlock list:
                return List(list, fontSize);
            case CodeBlock code:
                return Code(code, fontSize);
            case QuoteBlock quote:
                return new Border
                {
                    BorderBrush = Brush("AppAccentBrush"), BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 0, 0, 0), Opacity = 0.85, Child = Blocks(quote, fontSize)
                };
            case ThematicBreakBlock:
                return new Border { Height = 1, Background = Brush("AppLineBrush"), Margin = new Thickness(0, 4) };
            case Table table:
                return Table(table, fontSize);
            case LinkReferenceDefinitionGroup:
                return null;
            case ContainerBlock container:
                return Blocks(container, fontSize);
            case LeafBlock leaf:
                // Raw HTML and anything else: shown as it was written.
                return new TextBlock { Text = leaf.Lines.ToString(), TextWrapping = TextWrapping.Wrap, FontSize = fontSize, Opacity = 0.75 };
            default:
                return null;
        }
    }

    private static StackPanel Blocks(ContainerBlock container, double fontSize)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var child in container)
            if (Block(child, fontSize) is { } control) panel.Children.Add(control);
        return panel;
    }

    private static Control List(ListBlock list, double fontSize)
    {
        var panel = new StackPanel { Spacing = 4 };
        var number = int.TryParse(list.OrderedStart, out var start) ? start : 1;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            // A task's box stands in for the bullet, as on GitHub.
            var task = item.FirstOrDefault() is ParagraphBlock { Inline.FirstChild: TaskList };
            row.Children.Add(new TextBlock
            {
                Text = list.IsOrdered ? $"{number++}." : task ? "" : "•", FontSize = fontSize, Margin = new Thickness(4, 0, task ? 0 : 8, 0),
                Foreground = Brush("AppAccentBrush")
            });
            var body = Blocks(item, fontSize);
            Grid.SetColumn(body, 1);
            row.Children.Add(body);
            panel.Children.Add(row);
        }
        return panel;
    }

    private static Control Code(CodeBlock code, double fontSize)
    {
        var panel = new StackPanel { Spacing = 4 };
        // The language after the fence, if any, as a small label.
        if (code is FencedCodeBlock { Info: { Length: > 0 } language })
            panel.Children.Add(new TextBlock { Text = language, FontSize = fontSize * 0.8, Opacity = 0.6 });
        panel.Children.Add(new TextBlock
        {
            Text = code.Lines.ToString().TrimEnd('\n'), FontFamily = Mono, FontSize = fontSize * 0.9, TextWrapping = TextWrapping.Wrap
        });
        return new Border
        {
            Background = Brush("AppSurfaceBrush"), BorderBrush = Brush("AppLineBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8), Child = panel
        };
    }

    private static Control Table(Table table, double fontSize)
    {
        var rows = table.OfType<TableRow>().ToList();
        var columns = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        var grid = new Grid();
        for (var c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < rows[r].Count; c++)
            {
                var content = Blocks((TableCell)rows[r][c], fontSize);
                if (rows[r].IsHeader)
                    foreach (var text in content.Children.OfType<TextBlock>()) text.FontWeight = FontWeight.SemiBold;
                var cell = new Border
                {
                    BorderBrush = Brush("AppLineBrush"), Padding = new Thickness(6, 4), Child = content,
                    BorderThickness = new Thickness(0, 0, 0, rows[r].IsHeader ? 2 : 1)
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static TextBlock Text(ContainerInline? inlines, double fontSize)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = fontSize };
        var collection = new InlineCollection();
        Add(collection, inlines);
        text.Inlines = collection;
        return text;
    }

    private static void Add(InlineCollection into, ContainerInline? container)
    {
        if (container == null) return;
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    into.Add(new Run(literal.Content.ToString()));
                    break;
                case EmphasisInline emphasis:
                    Span span = emphasis.DelimiterChar == '~' ? new Span { TextDecorations = TextDecorations.Strikethrough }
                        : emphasis.DelimiterCount >= 2 ? new Bold() : new Italic();
                    Add(span.Inlines, emphasis);
                    into.Add(span);
                    break;
                case CodeInline code:
                    into.Add(new Run(code.Content) { FontFamily = Mono, Background = Brush("AppSurfaceBrush") });
                    break;
                case LinkInline { IsImage: true } image:
                    into.Add(new Run("[image] ") { Foreground = Brush("AppLinkBrush") });
                    Add(into, image);
                    break;
                case LinkInline link:
                    var linked = new Span { Foreground = Brush("AppLinkBrush"), TextDecorations = TextDecorations.Underline };
                    Add(linked.Inlines, link);
                    into.Add(linked);
                    break;
                case AutolinkInline autolink:
                    into.Add(new Run(autolink.Url) { Foreground = Brush("AppLinkBrush"), TextDecorations = TextDecorations.Underline });
                    break;
                case TaskList task:
                    into.Add(new Run(task.Checked ? "☑ " : "☐ "));
                    break;
                // Single line breaks are kept, as GitHub does in comments; copied text means them.
                case LineBreakInline:
                    into.Add(new LineBreak());
                    break;
                case HtmlEntityInline entity:
                    into.Add(new Run(entity.Transcoded.ToString()));
                    break;
                case HtmlInline html:
                    into.Add(new Run(html.Tag) { Foreground = Brush("AppLinkBrush") });
                    break;
                case ContainerInline other:
                    Add(into, other);
                    break;
            }
        }
    }

    // The theme's brushes; the preview is rebuilt each time, so a theme change is picked up next time.
    private static IBrush? Brush(string key) =>
        Application.Current?.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) == true ? value as IBrush : null;
}
