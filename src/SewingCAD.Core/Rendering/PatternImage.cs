using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Rendering;

/// <summary>Rasterises the 2D pattern (all pieces, point names) to a PNG — used by MCP agents to "see" their drafts.</summary>
public static class PatternImage
{
    public static RasterImage Render(EvaluatedProject ev, int width, int height)
    {
        // rows as wide as the picture has room for: the width at which the pieces come out largest
        var pieces = ev.Pieces.Where(p => p.SeamLine.Count >= 3).ToList();
        double Scale(double packWidth)
        {
            var packed = PatternRenderer.Pack(pieces, new RenderOptions { PackWidth = packWidth });
            var bounds = Rect.FromPoints(packed.SelectMany(x => new[] { new Vec2(x.Key.Bounds.X, x.Key.Bounds.Y) + x.Value, new Vec2(x.Key.Bounds.Right, x.Key.Bounds.Bottom) + x.Value }));
            return Math.Min(width / Math.Max(1, bounds.Width + 4), height / Math.Max(1, bounds.Height + 8));
        }
        var room = Enumerable.Range(0, 20).Select(i => 60 * Math.Pow(1.15, i)).MaxBy(Scale);
        var drawing = PatternRenderer.Render(ev, new RenderOptions { ShowPointNames = true, ShowConstruction = true, Title = ev.Source.Name, PackWidth = room });
        var img = new RasterImage(width, height);
        img.Clear(new Rgb(1, 1, 1));
        var b = drawing.Bounds.Inflate(2);
        var scale = Math.Min(width / Math.Max(1, b.Width), height / Math.Max(1, b.Height));
        Vec2 P(Vec2 v) => new((v.X - b.X) * scale, (v.Y - b.Y) * scale);

        // grid every 10 cm
        for (var x = Math.Ceiling(b.X / 10) * 10; x <= b.Right; x += 10)
            img.Line((x - b.X) * scale, 0, (x - b.X) * scale, height, 1, new Rgb(0.9f, 0.91f, 0.94f));
        for (var y = Math.Ceiling(b.Y / 10) * 10; y <= b.Bottom; y += 10)
            img.Line(0, (y - b.Y) * scale, width, (y - b.Y) * scale, 1, new Rgb(0.9f, 0.91f, 0.94f));

        // piece fills in material colour
        var offsets = PatternRenderer.Pack(ev.Pieces.Where(p => p.SeamLine.Count >= 3).ToList(), new RenderOptions { PackWidth = room });
        foreach (var (piece, off) in offsets)
        {
            var col = Rgb.FromHex(ev.Source.FindMaterial(piece.Source.MaterialId)?.Color ?? "#DDDDDD");
            img.FillPolygon(piece.CutLine.Select(p => P(p + off + new Vec2(0, 3.5))).ToList(), Rgb.Lerp(col, new Rgb(1, 1, 1), 0.45f));
        }

        foreach (var item in drawing.Items)
        {
            switch (item)
            {
                case PolylinePrimitive pl:
                {
                    var c = Rgb.FromHex(pl.Color);
                    var w = Math.Max(1, pl.WidthMm / 10 * scale * 0.6);
                    var pts = pl.Points.Select(P).ToList();
                    if (pl.DashMm is { Length: > 0 }) Dashed(img, pts, pl.Closed, w, c, pl.DashMm[0] / 10 * scale);
                    else img.Polyline(pts, pl.Closed, w, c);
                    break;
                }
                case CirclePrimitive ci:
                {
                    var c = P(ci.Center);
                    img.FillCircle(c.X, c.Y, Math.Max(2, ci.Radius * scale), Rgb.FromHex(ci.Fill ?? ci.Color));
                    break;
                }
                case TextPrimitive t:
                {
                    var h = Math.Max(7, t.Size * scale * 0.75);
                    var at = P(t.At);
                    var tw = StrokeFont.MeasureWidth(t.Text, h);
                    var x = t.Anchor switch { TextAnchor.Middle => at.X - tw / 2, TextAnchor.End => at.X - tw, _ => at.X };
                    foreach (var stroke in StrokeFont.LayoutPoints(t.Text, x, at.Y - h, h))
                        img.Polyline(stroke, false, Math.Max(1, h * 0.12), Rgb.FromHex(t.Color));
                    break;
                }
            }
        }
        return img;
    }

    private static void Dashed(RasterImage img, List<Vec2> pts, bool closed, double w, Rgb c, double dash)
    {
        if (closed && pts.Count > 0) pts = [.. pts, pts[0]];
        dash = Math.Max(3, dash);
        double acc = 0;
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            var len = Vec2.Distance(pts[i], pts[i + 1]);
            var n = Math.Max(1, (int)(len / 2));
            for (var k = 0; k < n; k++)
            {
                var a = Vec2.Lerp(pts[i], pts[i + 1], k / (double)n);
                var b = Vec2.Lerp(pts[i], pts[i + 1], (k + 1) / (double)n);
                if ((int)(acc / dash) % 2 == 0) img.Line(a.X, a.Y, b.X, b.Y, w, c);
                acc += len / n;
            }
        }
    }

    public static byte[] RenderPng(EvaluatedProject ev, int width, int height) => Render(ev, width, height).ToPng();
}
