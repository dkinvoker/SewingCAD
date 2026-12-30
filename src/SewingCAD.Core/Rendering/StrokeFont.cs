using System.Globalization;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// Minimal single-stroke (Hershey-like) font used for embroidered lettering and for labels in rendered images.
/// Glyphs are defined on a 4×6 grid (y down). Lower-case letters render as small capitals. Polish diacritics are supported.
/// </summary>
public static class StrokeFont
{
    private static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = "0,6 2,0 4,6|0.7,4 3.3,4",
        ['B'] = "0,6 0,0 3,0 4,1 4,2 3,3 0,3|3,3 4,4 4,5 3,6 0,6",
        ['C'] = "4,1 3,0 1,0 0,1 0,5 1,6 3,6 4,5",
        ['D'] = "0,0 0,6 3,6 4,5 4,1 3,0 0,0",
        ['E'] = "4,0 0,0 0,6 4,6|0,3 3,3",
        ['F'] = "4,0 0,0 0,6|0,3 3,3",
        ['G'] = "4,1 3,0 1,0 0,1 0,5 1,6 3,6 4,5 4,3.5 2.5,3.5",
        ['H'] = "0,0 0,6|4,0 4,6|0,3 4,3",
        ['I'] = "1,0 3,0|2,0 2,6|1,6 3,6",
        ['J'] = "4,0 4,5 3,6 1,6 0,5",
        ['K'] = "0,0 0,6|4,0 0,3.5|1.3,2.6 4,6",
        ['L'] = "0,0 0,6 4,6",
        ['M'] = "0,6 0,0 2,3 4,0 4,6",
        ['N'] = "0,6 0,0 4,6 4,0",
        ['O'] = "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0",
        ['P'] = "0,6 0,0 3,0 4,1 4,2 3,3 0,3",
        ['Q'] = "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0|2.5,4.5 4,6.3",
        ['R'] = "0,6 0,0 3,0 4,1 4,2 3,3 0,3|2,3 4,6",
        ['S'] = "4,1 3,0 1,0 0,1 0,2 1,3 3,3 4,4 4,5 3,6 1,6 0,5",
        ['T'] = "0,0 4,0|2,0 2,6",
        ['U'] = "0,0 0,5 1,6 3,6 4,5 4,0",
        ['V'] = "0,0 2,6 4,0",
        ['W'] = "0,0 1,6 2,2.5 3,6 4,0",
        ['X'] = "0,0 4,6|4,0 0,6",
        ['Y'] = "0,0 2,3 4,0|2,3 2,6",
        ['Z'] = "0,0 4,0 0,6 4,6",
        ['0'] = "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0|0.5,5.5 3.5,0.5",
        ['1'] = "1,1 2,0 2,6|1,6 3,6",
        ['2'] = "0,1 1,0 3,0 4,1 4,2 0,6 4,6",
        ['3'] = "0,1 1,0 3,0 4,1 4,2 3,3 1.5,3|3,3 4,4 4,5 3,6 1,6 0,5",
        ['4'] = "3,6 3,0 0,4 4,4",
        ['5'] = "4,0 0,0 0,3 3,3 4,4 4,5 3,6 0,6",
        ['6'] = "3,0 1,0 0,1 0,5 1,6 3,6 4,5 4,4 3,3 0,3",
        ['7'] = "0,0 4,0 1.5,6",
        ['8'] = "1,0 3,0 4,1 4,2 3,3 1,3 0,2 0,1 1,0|1,3 0,4 0,5 1,6 3,6 4,5 4,4 3,3",
        ['9'] = "4,3 1,3 0,2 0,1 1,0 3,0 4,1 4,5 3,6 1,6",
        ['.'] = "1.8,5.6 2.2,5.6 2.2,6 1.8,6 1.8,5.6",
        [','] = "2.2,5.4 2.2,6 1.6,7",
        ['-'] = "0.8,3 3.2,3",
        ['–'] = "0,3 4,3",
        ['—'] = "-0.4,3 4.4,3",
        ['−'] = "0.8,3 3.2,3",
        ['='] = "0.8,2.2 3.2,2.2|0.8,3.8 3.2,3.8",
        ['_'] = "0,6 4,6",
        ['·'] = "1.8,2.8 2.2,2.8 2.2,3.2 1.8,3.2 1.8,2.8",
        ['°'] = "1.5,0 2.5,0 3,0.7 2.5,1.4 1.5,1.4 1,0.7 1.5,0",
        ['²'] = "1.2,0.3 1.7,0 2.4,0 2.8,0.5 1.2,2 2.8,2",
        ['%'] = "0,6 4,0|0.6,0.3 1.4,0.3 1.4,1.5 0.6,1.5 0.6,0.3|2.6,4.5 3.4,4.5 3.4,5.7 2.6,5.7 2.6,4.5",
        [';'] = "2,1.8 2,2.2|2.2,5.4 2.2,6 1.6,7",
        ['„'] = "1.6,5.2 1.2,6.6|2.8,5.2 2.4,6.6",
        ['”'] = "1.6,0 1.2,1.4|2.8,0 2.4,1.4",
        ['“'] = "1.2,0 1.6,1.4|2.4,0 2.8,1.4",
        ['’'] = "2.2,0 1.8,1.4",
        ['…'] = "0.4,5.8 0.4,6|2,5.8 2,6|3.6,5.8 3.6,6",
        ['+'] = "0.8,3 3.2,3|2,1.8 2,4.2",
        ['!'] = "2,0 2,4.2|2,5.6 2,6",
        ['?'] = "0,1 1,0 3,0 4,1 4,2 2,3.5 2,4.4|2,5.6 2,6",
        ['\''] = "2,0 2,1.5",
        ['"'] = "1.3,0 1.3,1.5|2.7,0 2.7,1.5",
        [':'] = "2,1.8 2,2.2|2,5.6 2,6",
        ['/'] = "0,6 4,0",
        ['('] = "2.8,0 1.6,1.5 1.6,4.5 2.8,6",
        [')'] = "1.2,0 2.4,1.5 2.4,4.5 1.2,6",
        ['&'] = "4,6 1,2 1,1 2,0 3,1 3,2 0,4 0,5 1,6 2.5,6 4,4",
        ['#'] = "1.3,0.5 1,5.5|3,0.5 2.7,5.5|0.3,2 3.8,2|0.2,4 3.7,4",
        ['♥'] = "2,6 0,3 0,1 1,0 2,1 3,0 4,1 4,3 2,6",
        ['*'] = "2,1 2,5|0.5,2 3.5,4|3.5,2 0.5,4",
        ['×'] = "0.8,1.8 3.2,4.2|3.2,1.8 0.8,4.2",
    };

    private const string Acute = "|1.8,-0.6 3,-1.6";
    private const string Ogonek = "|3.2,6 2.8,6.8 3.6,7.4";
    private const string DotAbove = "|1.8,-1.2 2.2,-1.2 2.2,-0.8 1.8,-0.8 1.8,-1.2";

    static StrokeFont()
    {
        Glyphs['Ą'] = Glyphs['A'] + Ogonek;
        Glyphs['Ę'] = Glyphs['E'] + Ogonek;
        Glyphs['Ć'] = Glyphs['C'] + Acute;
        Glyphs['Ń'] = Glyphs['N'] + Acute;
        Glyphs['Ó'] = Glyphs['O'] + Acute;
        Glyphs['Ś'] = Glyphs['S'] + Acute;
        Glyphs['Ź'] = Glyphs['Z'] + Acute;
        Glyphs['Ż'] = Glyphs['Z'] + DotAbove;
        Glyphs['Ł'] = Glyphs['L'] + "|-0.4,4 1.8,2.4";
    }

    public const double Advance = 5.2; // in glyph units (height 6)

    private static readonly Dictionary<char, List<List<Vec2>>> Parsed = [];

    private static List<List<Vec2>>? Glyph(char c)
    {
        lock (Parsed)
        {
            if (Parsed.TryGetValue(c, out var g)) return g;
            if (!Glyphs.TryGetValue(c, out var def)) return null;
            g = def.Split('|').Select(stroke => stroke.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(pt =>
            {
                var xy = pt.Split(',');
                return new Vec2(double.Parse(xy[0], CultureInfo.InvariantCulture), double.Parse(xy[1], CultureInfo.InvariantCulture));
            }).ToList()).ToList();
            Parsed[c] = g;
            return g;
        }
    }

    /// <summary>Measures text width for a given cap height.</summary>
    public static double MeasureWidth(string text, double height) => text.Length == 0 ? 0 : (text.Length * Advance - 1.2) * height / 6;

    /// <summary>
    /// Lays out text as polylines. Returns each stroke as a flat coordinate list (x0,y0,x1,y1,...) — the embroidery format.
    /// (x, y) is the top-left of the first capital.
    /// </summary>
    public static List<List<double>> Layout(string text, double x, double y, double height)
    {
        var result = new List<List<double>>();
        foreach (var stroke in LayoutPoints(text, x, y, height))
            result.Add(stroke.SelectMany(p => new[] { Math.Round(p.X, 3), Math.Round(p.Y, 3) }).ToList());
        return result;
    }

    public static List<List<Vec2>> LayoutPoints(string text, double x, double y, double height)
    {
        var s = height / 6;
        var result = new List<List<Vec2>>();
        var cx = x;
        foreach (var raw in text)
        {
            var upper = char.ToUpperInvariant(raw);
            var small = raw != upper; // lower case → small caps
            var k = small ? 0.78 : 1.0;
            var g = Glyph(upper);
            if (g != null)
            {
                foreach (var stroke in g)
                    result.Add(stroke.Select(p => new Vec2(cx + p.X * s * k, y + (6 - (6 - p.Y) * k) * s)).ToList());
            }
            cx += Advance * s * (small ? 0.85 : 1);
        }
        return result;
    }
}
