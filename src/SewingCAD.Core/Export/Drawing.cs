using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>Device independent vector drawing in centimetres (y down).</summary>
public sealed class Drawing
{
    public List<Primitive> Items { get; } = [];
    public Rect Bounds { get; set; }
    /// <summary>
    /// Printed centimetres per drawing centimetre. Line widths and dashes are in printed millimetres, so a viewer
    /// that scales the drawing to another size scales them by (its scale / PaperScale).
    /// </summary>
    public double PaperScale { get; set; } = 1;

    public void Line(IReadOnlyList<Vec2> pts, bool closed, string color, double widthMm, double[]? dashMm = null, string? fill = null) =>
        Items.Add(new PolylinePrimitive([.. pts], closed, color, widthMm, dashMm, fill));

    public void Text(Vec2 at, string text, double sizeCm, string color = "#000000", TextAnchor anchor = TextAnchor.Start, double rotationDeg = 0) =>
        Items.Add(new TextPrimitive(at, text, sizeCm, color, anchor, rotationDeg));

    public void Circle(Vec2 center, double radiusCm, string color, double widthMm, string? fill = null) =>
        Items.Add(new CirclePrimitive(center, radiusCm, color, widthMm, fill));

    public Rect ComputeBounds()
    {
        var pts = new List<Vec2>();
        foreach (var item in Items)
        {
            switch (item)
            {
                case PolylinePrimitive p: pts.AddRange(p.Points); break;
                case CirclePrimitive c:
                    pts.Add(c.Center - new Vec2(c.Radius, c.Radius));
                    pts.Add(c.Center + new Vec2(c.Radius, c.Radius));
                    break;
                case TextPrimitive t:
                {
                    // approximate extent (average glyph ≈ 0.55 em), baseline at At
                    var w = t.Text.Length * t.Size * 0.55;
                    var x0 = t.Anchor switch { TextAnchor.Middle => t.At.X - w / 2, TextAnchor.End => t.At.X - w, _ => t.At.X };
                    if (Math.Abs(t.Rotation) > 0.01)
                    {
                        pts.Add(t.At);
                        break;
                    }
                    pts.Add(new Vec2(x0, t.At.Y - t.Size * 0.8));
                    pts.Add(new Vec2(x0 + w, t.At.Y + t.Size * 0.25));
                    break;
                }
            }
        }
        return Rect.FromPoints(pts);
    }
}

public enum TextAnchor { Start, Middle, End }

public abstract record Primitive;

public sealed record PolylinePrimitive(List<Vec2> Points, bool Closed, string Color, double WidthMm, double[]? DashMm, string? Fill) : Primitive;

public sealed record TextPrimitive(Vec2 At, string Text, double Size, string Color, TextAnchor Anchor, double Rotation) : Primitive
{
    /// <summary>Part of the label of a piece: may be moved within the piece.</summary>
    public bool IsLabel { get; init; }
}

public sealed record CirclePrimitive(Vec2 Center, double Radius, string Color, double WidthMm, string? Fill) : Primitive;

public static class ColorUtil
{
    public static (double R, double G, double B) Parse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return (0, 0, 0);
        var h = hex.TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => $"{c}{c}"));
        if (h.Length == 8) h = h[2..]; // ARGB
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out var v)) return (0, 0, 0);
        return (((v >> 16) & 255) / 255.0, ((v >> 8) & 255) / 255.0, (v & 255) / 255.0);
    }

    public static string Normalize(string? hex)
    {
        var (r, g, b) = Parse(hex);
        return $"#{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}";
    }

    /// <summary>Blends colour a towards b (t = 0 → a, 1 → b).</summary>
    public static string Mix(string a, string b, double t)
    {
        var (r1, g1, b1) = Parse(a);
        var (r2, g2, b2) = Parse(b);
        static int C(double x, double y, double t) => (int)Math.Round((x + (y - x) * t) * 255);
        return $"#{C(r1, r2, t):X2}{C(g1, g2, t):X2}{C(b1, b2, t):X2}";
    }

    /// <summary>Relative luminance 0..1.</summary>
    public static double Luminance(string hex)
    {
        var (r, g, b) = Parse(hex);
        return 0.299 * r + 0.587 * g + 0.114 * b;
    }

    public static bool IsValid(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var h = hex.TrimStart('#');
        return h.Length is 3 or 6 && h.All(Uri.IsHexDigit);
    }
}
