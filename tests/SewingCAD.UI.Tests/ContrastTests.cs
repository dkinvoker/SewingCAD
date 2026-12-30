using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using SewingCAD.App.Controls;

namespace SewingCAD.UI.Tests;

/// <summary>WCAG 2 contrast of the colours the theme puts on top of each other.</summary>
public class ContrastTests
{
    private const double Text = 4.5;
    private const double Graphic = 3;

    private static Color Resource(string key, ThemeVariant theme)
    {
        Assert.True(Application.Current!.TryGetResource(key, theme, out var value), $"no resource {key}");
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(value);
        return brush.Color;
    }

    private static Color Over(Color top, Color under, double opacity = 1)
    {
        var a = top.A / 255.0 * opacity;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    private static double Ratio(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Channel(byte v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }
        var (hi, lo) = (Luminance(a), Luminance(b));
        if (hi < lo) (hi, lo) = (lo, hi);
        return (hi + 0.05) / (lo + 0.05);
    }

    [AvaloniaFact]
    public void TextIsReadableInBothThemes()
    {
        var bad = new List<string>();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var surface = Resource("SurfaceBrush", theme);
            Color C(string key) => key == "White" ? Colors.White : Over(Resource(key, theme), surface);
            void Check(string fg, string bg, double min)
            {
                var ratio = Ratio(Over(Resource2(fg), C(bg)), C(bg));
                if (ratio < min) bad.Add($"{theme}: {fg} on {bg} {ratio:0.00} < {min}");
            }
            Color Resource2(string key) => key == "White" ? Colors.White : Resource(key, theme);

            foreach (var bg in new[] { "SurfaceBrush", "BackgroundBrush" })
            {
                Check("TextStrongBrush", bg, Text);
                Check("TextMutedBrush", bg, Text);
                Check("AccentTextBrush", bg, Text);
                Check("ErrorBrush", bg, Text);
                Check("FocusRingBrush", bg, Graphic);
            }
            Check("ReferenceBrush", "SurfaceBrush", Text);
            Check("AccentTextBrush", "AccentSoftBrush", Text);
            Check("TextStrongBrush", "HintBackgroundBrush", Text);
            Check("CanvasHintTextBrush", "CanvasHintBackgroundBrush", Text);
            Check("White", "AccentBrush", Text);
            Check("White", "AccentHoverBrush", Text);
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
            {
                Check("ButtonForeground" + state, "ButtonBackground" + state, Text);
                Check("AccentButtonForeground" + state, "AccentButtonBackground" + state, Text);
                Check("ToggleButtonForegroundChecked" + state, "ToggleButtonBackgroundChecked" + state, Text);
                Check("TabItemHeaderForegroundSelected" + state, "TabItemHeaderBackgroundSelected" + state, Text);
            }
            Check("TextControlForeground", "TextControlBackground", Text);
            Check("TextControlPlaceholderForeground", "TextControlBackground", Text);
            Check("ComboBoxForeground", "ComboBoxBackground", Text);
            Check("TabItemHeaderForegroundUnselected", "SurfaceBrush", Text);
            Check("TabItemHeaderForegroundUnselected", "BackgroundBrush", Text);

            var canvas = theme == ThemeVariant.Light ? CanvasPalette.Light : CanvasPalette.Dark;
            static Color Of(IBrush brush) => ((ISolidColorBrush)brush).Color;
            var paper = Of(canvas.Background);
            foreach (var (name, brush, min) in new[]
            {
                ("Ink", canvas.Ink, Text), ("InkMuted", canvas.InkMuted, Text), ("PointLabel", canvas.PointLabel, Text),
                ("PatternPoint", canvas.PatternPoint, Graphic), ("ConstructionPoint", canvas.ConstructionPoint, Graphic), ("Accent", canvas.Accent, Graphic),
            })
                if (Ratio(Of(brush), paper) < min) bad.Add($"{theme}: canvas {name} {Ratio(Of(brush), paper):0.00} < {min}");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
