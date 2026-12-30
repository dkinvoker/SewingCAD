using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>Rasterises the 2D pattern (all pieces, point names) to a PNG — used by MCP agents to "see" their drafts.</summary>
public static class PatternImage
{
    /// <summary>The renderer puts the pieces below the title.</summary>
    private static readonly Vec2 Below = new(0, 3.5);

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
        Rgb Fill(EvaluatedPiece piece) => Rgb.Lerp(Rgb.FromHex(ev.Source.FindMaterial(piece.Source.MaterialId)?.Color ?? "#DDDDDD"), new Rgb(1, 1, 1), 0.45f);
        var offsets = PatternRenderer.Pack(ev.Pieces.Where(p => p.SeamLine.Count >= 3).ToList(), new RenderOptions { PackWidth = room });
        foreach (var (piece, off) in offsets)
        {
            img.FillPolygon(piece.CutLine.Select(p => P(p + off + Below)).ToList(), Fill(piece));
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
            var places = new List<Vec2>();
            for (var i = 0; i < label.Count; i++)
            {
                var from = P(label[i].At);
                minor = i == 0 ? 0 : Math.Max(minor + heights[i] * 1.6, upright ? from.X - start.X : from.Y - start.Y);
                places.Add(start + (upright ? new Vec2(minor, major) : new Vec2(major, minor)));
            }
            var aside = OffTheGrain(label, places, heights, upright);
            for (var i = 0; i < label.Count; i++) Write(label[i], places[i] + aside, heights[i]);
            label.Clear();
        }
        // the letters of this picture are wider than those of the print, for which the renderer chose the place: the label moves
        // off the grain line, or where the piece has no room for that the line is interrupted behind the text
        Vec2 OffTheGrain(List<TextPrimitive> lines, List<Vec2> places, List<double> heights, bool upright)
        {
            if (offsets.Where(o => Polygon.Contains(o.Key.CutLine, lines[0].At - o.Value - Below)).Select(o => o.Key).FirstOrDefault() is not { } piece
                || piece.Source.Grainline.Count != 2 || !piece.Points.TryGetValue(piece.Source.Grainline[0], out var g1) || !piece.Points.TryGetValue(piece.Source.Grainline[1], out var g2)) return default;
            var shape = piece.SeamLine.Select(p => P(p + offsets[piece] + Below)).ToList();
            var (a, b) = (P(g1 + offsets[piece] + Below), P(g2 + offsets[piece] + Below));
            var boxes = lines.Select((t, i) =>
            {
                var half = StrokeFont.MeasureWidth(t.Text, heights[i]) / 2 + 2;
                return upright ? new Rect(places[i].X - heights[i] - 2, places[i].Y - half, heights[i] + 4, 2 * half) : new Rect(places[i].X - half, places[i].Y - heights[i] - 2, 2 * half, heights[i] + 4);
            }).ToList();
            var block = Rect.FromPoints(boxes.SelectMany(r => new[] { new Vec2(r.X, r.Y), new Vec2(r.Right, r.Bottom) }));
            // the inner part of the line: where it leaves a box again
            (double From, double To)? Behind(Rect r)
            {
                var (from, to) = (0.0, 1.0);
                foreach (var (p, d, low, high) in new[] { (a.X, b.X - a.X, r.X, r.Right), (a.Y, b.Y - a.Y, r.Y, r.Bottom) })
                {
                    if (Math.Abs(d) < 1e-9)
                    {
                        if (p < low || p > high) return null;
                        continue;
                    }
                    var (t1, t2) = ((low - p) / d, (high - p) / d);
                    (from, to) = (Math.Max(from, Math.Min(t1, t2)), Math.Min(to, Math.Max(t1, t2)));
                }
                return from < to ? (from, to) : null;
            }
            if (boxes.All(r => Behind(r) == null)) return default;

            var across = (b - a).Normalized.Perp;
            var centre = new Vec2(block.X + block.Width / 2, block.Y + block.Height / 2);
            var reach = Math.Abs(across.X) * block.Width / 2 + Math.Abs(across.Y) * block.Height / 2 + 4;
            var along = across.Perp * (Math.Abs(across.Y) * block.Width + Math.Abs(across.X) * block.Height) * 0.5;
            var moves = from side in new[] { 1, -1 } from step in Enumerable.Range(-6, 13)
                let move = across * (side * reach - Vec2.Dot(centre - a, across)) + along * step
                where Fits(new Rect(block.X + move.X, block.Y + move.Y, block.Width, block.Height))
                orderby move.Length
                select move;
            foreach (var move in moves) return move;

            var fill = Fill(piece);
            foreach (var r in boxes)
                if (Behind(r) is { } gap) img.Line(a.X + (b.X - a.X) * gap.From, a.Y + (b.Y - a.Y) * gap.From, a.X + (b.X - a.X) * gap.To, a.Y + (b.Y - a.Y) * gap.To, 4, fill);
            return default;

            bool Fits(Rect r) => Enumerable.Range(0, 9).Select(i => i / 8.0).All(t =>
                Polygon.Contains(shape, new Vec2(r.X + r.Width * t, r.Y)) && Polygon.Contains(shape, new Vec2(r.X + r.Width * t, r.Bottom))
                && Polygon.Contains(shape, new Vec2(r.X, r.Y + r.Height * t)) && Polygon.Contains(shape, new Vec2(r.Right, r.Y + r.Height * t)));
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
