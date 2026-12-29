using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace SewingCAD.App.Controls;

/// <summary>
/// Lightweight Markdown renderer: headings, paragraphs, bullet/numbered lists, block quotes, code blocks,
/// horizontal rules, simple tables and inline **bold**, *italic*, `code` and [links](url).
/// </summary>
public sealed partial class MarkdownView : UserControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

    private readonly StackPanel _panel = new() { Spacing = 6, Margin = new Thickness(4) };

    public MarkdownView() => Content = _panel;

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkdownProperty) Rebuild();
    }

    /// <summary>Binds a brush property to a theme resource, so the text follows the light/dark theme.</summary>
    private static T Themed<T>(T element, AvaloniaProperty property, string key) where T : StyledElement
    {
        element.Bind(property, element.GetResourceObservable(key));
        return element;
    }
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, monospace");

    private void Rebuild()
    {
        _panel.Children.Clear();
        foreach (var block in Parse(Markdown ?? "")) _panel.Children.Add(block);
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"(\*\*[^*]+\*\*|__[^_]+__|\*[^*]+\*|_[^_]+_|`[^`]+`|\[[^\]]+\]\([^)]+\))")]
    private static partial Regex InlineToken();

    public static List<Control> Parse(string markdown)
    {
        var blocks = new List<Control>();
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var para = new List<string>();

        void FlushPara()
        {
            if (para.Count == 0) return;
            blocks.Add(Text(string.Join(" ", para.Select(l => l.Trim())), 14));
            para.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                FlushPara();
                continue;
            }
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                FlushPara();
                var code = new List<string>();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal); i++) code.Add(lines[i]);
                blocks.Add(Themed(new Border
                {
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(10),
                    Child = new SelectableTextBlock { Text = string.Join("\n", code), FontFamily = Mono, FontSize = 12 },
                }, Border.BackgroundProperty, "CodeBackgroundBrush"));
                continue;
            }
            if (Heading().Match(line) is { Success: true } h)
            {
                FlushPara();
                var level = h.Groups[1].Value.Length;
                var size = level switch { 1 => 24, 2 => 20, 3 => 17, _ => 15 };
                var tb = Text(h.Groups[2].Value, size);
                tb.FontWeight = FontWeight.SemiBold;
                tb.Margin = new Thickness(0, level <= 2 ? 10 : 6, 0, 2);
                blocks.Add(tb);
                continue;
            }
            if (line.Trim() is "---" or "***" or "___")
            {
                FlushPara();
                blocks.Add(Themed(new Border { Height = 1, Margin = new Thickness(0, 6) }, Border.BackgroundProperty, "RuleBrush"));
                continue;
            }
            if (line.TrimStart().StartsWith('>'))
            {
                FlushPara();
                var quote = new List<string>();
                for (; i < lines.Length && lines[i].TrimStart().StartsWith('>'); i++) quote.Add(lines[i].TrimStart()[1..].Trim());
                i--;
                var qb = new Border
                {
                    BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 4),
                    Child = Text(string.Join(" ", quote), 14),
                };
                Themed(qb, Border.BorderBrushProperty, "AccentTextBrush");
                blocks.Add(Themed(qb, Border.BackgroundProperty, "QuoteBackgroundBrush"));
                continue;
            }
            if (line.TrimStart().StartsWith('|') && i + 1 < lines.Length && lines[i + 1].Contains("---"))
            {
                FlushPara();
                var rows = new List<string[]>();
                for (; i < lines.Length && lines[i].TrimStart().StartsWith('|'); i++)
                {
                    if (lines[i].Contains("---")) continue;
                    rows.Add(lines[i].Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray());
                }
                i--;
                blocks.Add(Table(rows));
                continue;
            }
            if (ListItem().Match(line) is { Success: true } li)
            {
                FlushPara();
                var indent = li.Groups[1].Value.Length / 2;
                var marker = li.Groups[2].Value;
                var bullet = char.IsDigit(marker[0]) ? marker.TrimEnd(')', '.') + "." : "•";
                var row = new DockPanel { Margin = new Thickness(8 + indent * 18, 0, 0, 0) };
                var b = Themed(new TextBlock { Text = bullet, Width = 22, FontSize = 14 }, TextBlock.ForegroundProperty, "AccentTextBrush");
                DockPanel.SetDock(b, Dock.Left);
                row.Children.Add(b);
                // indented lines below the marker continue the item
                var item = new List<string> { li.Groups[3].Value.Trim() };
                while (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[i + 1]) && char.IsWhiteSpace(lines[i + 1][0])
                       && lines[i + 1].TrimStart()[0] is not ('>' or '|' or '`') && !ListItem().IsMatch(lines[i + 1]))
                    item.Add(lines[++i].Trim());
                row.Children.Add(Text(string.Join(" ", item), 14));
                blocks.Add(row);
                continue;
            }
            para.Add(line);
        }
        FlushPara();
        return blocks;
    }

    private static Grid Table(List<string[]> rows)
    {
        var cols = rows.Count == 0 ? 0 : rows.Max(r => r.Length);
        var grid = new Grid { Margin = new Thickness(0, 4) };
        // columns share the width by the length of their longest cell, so that a table never runs off a narrow page
        for (var c = 0; c < cols; c++)
        {
            var longest = rows.Max(r => c < r.Length ? r[c].Length : 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition(Math.Clamp(longest, 6, 30), GridUnitType.Star));
        }
        for (var r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < rows[r].Length; c++)
            {
                var cell = Themed(new Border
                {
                    BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 4), Child = Text(rows[r][c], 13),
                }, Border.BorderBrushProperty, "RuleBrush");
                if (r == 0) Themed(cell, Border.BackgroundProperty, "CodeBackgroundBrush");
                if (r == 0 && cell.Child is TextBlock t) t.FontWeight = FontWeight.SemiBold;
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static SelectableTextBlock Text(string text, double size)
    {
        var tb = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = size, LineHeight = size * 1.45 };
        tb.Inlines = [.. Inlines(text)];
        return tb;
    }

    private static IEnumerable<Inline> Inlines(string text)
    {
        var last = 0;
        foreach (Match m in InlineToken().Matches(text))
        {
            if (m.Index > last) yield return new Run(text[last..m.Index]);
            var t = m.Value;
            if (t.StartsWith("**") || t.StartsWith("__")) yield return new Run(t[2..^2]) { FontWeight = FontWeight.Bold };
            else if (t.StartsWith('`')) yield return Themed(new Run(t[1..^1]) { FontFamily = Mono }, TextElement.BackgroundProperty, "CodeBackgroundBrush");
            else if (t.StartsWith('['))
            {
                var close = t.IndexOf(']');
                yield return Themed(new Run(t[1..close]) { TextDecorations = TextDecorations.Underline }, TextElement.ForegroundProperty, "AccentTextBrush");
            }
            else yield return new Run(t[1..^1]) { FontStyle = FontStyle.Italic };
            last = m.Index + m.Length;
        }
        if (last < text.Length) yield return new Run(text[last..]);
    }
}
