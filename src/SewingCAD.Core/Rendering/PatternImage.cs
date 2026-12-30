using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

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
        // in the language of the project, which an agent often edits with the application set to another one
        var options = new RenderOptions { ShowPointNames = true, Title = ev.Source.Name, Language = LanguageOf(ev.Source) };
        var room = Enumerable.Range(0, 20).Select(i => 60 * Math.Pow(1.15, i)).MaxBy(Scale);
        options.PackWidth = room;
        var drawing = PatternRenderer.Render(ev, options);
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

        // the lines of a label keep the distance their smallest readable size needs
        var label = new List<TextPrimitive>();
        void FlushLabel()
        {
            if (label.Count == 0) return;
            var upright = Math.Abs(label[0].Rotation) > 45;
            var heights = label.Select(t => Math.Max(7, t.Size * scale * 0.75)).ToList();
            var start = P(label[0].At);
            var (minor, major) = (0.0, 0.0);
            for (var i = 0; i < label.Count; i++)
            {
                var from = P(label[i].At);
                minor = i == 0 ? 0 : Math.Max(minor + heights[i] * 1.6, upright ? from.X - start.X : from.Y - start.Y);
                Write(label[i], start + (upright ? new Vec2(minor, major) : new Vec2(major, minor)), heights[i]);
            }
            label.Clear();
        }
        void Write(TextPrimitive t, Vec2 at, double h)
        {
            var tw = StrokeFont.MeasureWidth(t.Text, h);
            var x = t.Anchor switch { TextAnchor.Middle => -tw / 2, TextAnchor.End => -tw, _ => 0 };
            var a = t.Rotation * Math.PI / 180;
            var (sin, cos) = (Math.Sin(a), Math.Cos(a));
            Vec2 Turn(Vec2 p) => at + new Vec2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
            // all of it on the picture
            var ends = Rect.FromPoints([Turn(new Vec2(x, -h)), Turn(new Vec2(x + tw, 0))]);
            var shift = new Vec2(Math.Max(0, 2 - ends.X) - Math.Max(0, ends.Right - width + 2), Math.Max(0, 2 - ends.Y) - Math.Max(0, ends.Bottom - height + 2));
            foreach (var stroke in StrokeFont.LayoutPoints(t.Text, x, -h, h))
                img.Polyline(stroke.Select(p => Turn(p) + shift).ToList(), false, Math.Max(1, h * 0.12), Rgb.FromHex(t.Color));
        }

        foreach (var item in drawing.Items)
        {
            if (item is TextPrimitive { IsLabel: true } line && (label.Count == 0 || line.Size <= label[^1].Size + 1e-9))
            {
                label.Add(line);
                continue;
            }
            FlushLabel();
            if (item is TextPrimitive { IsLabel: true } next)
            {
                label.Add(next);
                continue;
            }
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
                    Write(t, P(t.At), Math.Max(7, t.Size * scale * 0.75));
                    break;
            }
        }
        FlushLabel();
        return img;
    }

    /// <summary>Polish when the names in the project are; else the language of the application.</summary>
    private static string? LanguageOf(Project project)
    {
        var text = project.Name + string.Concat(project.Pieces.Select(p => p.Name)) + string.Concat(project.Measurements.Select(m => m.Name + m.Description));
        return text.Any(c => "ąćęłńśźżĄĆĘŁŃŚŹŻ".Contains(c)) ? "pl" : null;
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
