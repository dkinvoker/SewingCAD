using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

public sealed class RenderOptions
{
    public bool ShowSeamLine { get; set; } = true;
    public bool ShowCutLine { get; set; } = true;
    public bool ShowPointNames { get; set; }
    public bool ShowConstruction { get; set; }
    public bool ShowLabels { get; set; } = true;
    /// <summary>Use piece layout positions; otherwise pieces are packed automatically.</summary>
    public bool UseLayoutPositions { get; set; }
    /// <summary>Width used for automatic packing (cm).</summary>
    public double PackWidth { get; set; } = 90;
    public double Gap { get; set; } = 2;
    /// <summary>Only these piece ids (null = all).</summary>
    public ICollection<string>? PieceIds { get; set; }
    /// <summary>Duplicate pieces according to cut count (useful for cutting layouts).</summary>
    public bool ExpandCutCount { get; set; }
    public string? Title { get; set; }
    public string? Subtitle { get; set; }
    /// <summary>"pl" or "en" for the texts written on the pieces; null = the language of the application.</summary>
    public string? Language { get; set; }
}

/// <summary>Turns an evaluated project into a 1:1 vector drawing of all pattern pieces.</summary>
public static class PatternRenderer
{
    public const string CutColor = "#000000";
    public const string SeamColor = "#5A6270";
    public const string InternalColor = "#1E5AA8";

    public static Drawing Render(EvaluatedProject project, RenderOptions? options = null)
    {
        options ??= new RenderOptions();
        var drawing = new Drawing();
        var pieces = project.Pieces.Where(p => p.SeamLine.Count >= 3)
            .Where(p => options.PieceIds == null || options.PieceIds.Contains(p.Source.Id))
            .ToList();

        var offsets = options.UseLayoutPositions
            ? pieces.ToDictionary(p => p, p => new Vec2(p.Source.LayoutX, p.Source.LayoutY))
            : Pack(pieces, options);

        var y0 = 0.0;
        if (!string.IsNullOrEmpty(options.Title))
        {
            drawing.Text(new Vec2(0, 1.2), options.Title, 1.0, "#000000");
            if (!string.IsNullOrEmpty(options.Subtitle)) drawing.Text(new Vec2(0, 2.2), options.Subtitle, 0.5, "#444444");
            y0 = 3.5;
        }

        foreach (var piece in pieces)
        {
            var offset = offsets[piece] + new Vec2(0, y0);
            DrawPiece(drawing, project.Source, piece, offset, options);
        }
        drawing.Bounds = drawing.ComputeBounds();
        return drawing;
    }

    /// <summary>Shelf packing of piece bounds into rows of <see cref="RenderOptions.PackWidth"/>.</summary>
    public static Dictionary<EvaluatedPiece, Vec2> Pack(IReadOnlyList<EvaluatedPiece> pieces, RenderOptions options)
    {
        var result = new Dictionary<EvaluatedPiece, Vec2>();
        var width = Math.Max(options.PackWidth, pieces.Count == 0 ? 0 : pieces.Max(p => p.Bounds.Width) + options.Gap);
        double x = 0, y = 0, rowH = 0;
        foreach (var p in pieces.OrderByDescending(p => p.Bounds.Height))
        {
            var b = p.Bounds;
            if (x > 0 && x + b.Width > width)
            {
                x = 0;
                y += rowH + options.Gap;
                rowH = 0;
            }
            result[p] = new Vec2(x - b.X, y - b.Y);
            x += b.Width + options.Gap;
            rowH = Math.Max(rowH, b.Height);
        }
        return result;
    }

    public static void DrawPiece(Drawing d, Project project, EvaluatedPiece piece, Vec2 offset, RenderOptions options)
    {
        List<Vec2> Tr(IEnumerable<Vec2> pts) => pts.Select(p => p + offset).ToList();

        if (options.ShowCutLine && piece.CutLine.Count >= 3)
            d.Line(Tr(piece.CutLine), true, CutColor, 0.5);
        if (options.ShowSeamLine && piece.SeamLine.Count >= 3)
            d.Line(Tr(piece.SeamLine), true, SeamColor, 0.25, [3, 1.5]);

        var pl = (options.Language ?? CoreText.Language) == "pl";
        foreach (var e in piece.Edges.Where(e => e.Source.IsFold && e.Points.Count > 1))
        {
            d.Line(Tr(e.Points), false, CutColor, 0.6, [8, 2, 1, 2]);
            FoldText(d, piece, e, offset, pl);
        }

        foreach (var line in piece.InternalLines)
            d.Line(Tr(line.Points), false, InternalColor, 0.35);

        // notches: short line perpendicular to the cut line at the point
        foreach (var n in piece.Source.Notches)
        {
            if (NotchLine(piece, n) is var (from, to)) d.Line([from + offset, to + offset], false, CutColor, 0.5);
        }

        if (piece.Source.Grainline.Count == 2 &&
            piece.Points.TryGetValue(piece.Source.Grainline[0], out var g1) &&
            piece.Points.TryGetValue(piece.Source.Grainline[1], out var g2))
        {
            g1 += offset;
            g2 += offset;
            d.Line([g1, g2], false, CutColor, 0.35);
            Arrow(d, g2, g1);
            Arrow(d, g1, g2);
        }

        if (options.ShowConstruction || options.ShowPointNames)
        {
            foreach (var pp in piece.Source.Points)
            {
                if (!piece.Points.TryGetValue(pp.Name, out var p)) continue;
                if (pp.IsHidden || pp.IsConstruction && !options.ShowConstruction) continue;
                d.Circle(p + offset, 0.12, pp.IsConstruction ? "#E67E22" : "#C0392B", 0.2, pp.IsConstruction ? null : "#C0392B");
                if (options.ShowPointNames) d.Text(p + offset + new Vec2(0.25, -0.2), pp.Name, 0.35, "#C0392B");
            }
        }

        if (options.ShowLabels && piece.SeamLine.Count >= 3) Label(d, project, piece, offset, pl);
    }

    /// <summary>"Cut 2 (mirrored pair)" – how many times and how a piece is cut.</summary>
    public static string CutText(Piece piece, bool pl)
    {
        var n = Math.Max(1, piece.CutCount);
        var text = pl ? $"Wytnij {n} szt." : $"Cut {n}";
        if (piece.CutOnFold) text += pl ? " na złożeniu" : " on the fold";
        if (piece.MirroredPair) text += pl ? (n > 2 ? " (lustrzane pary)" : " (lustrzane)") : (n > 2 ? " (mirrored pairs)" : " (mirrored pair)");
        return text;
    }

    private static void FoldText(Drawing d, EvaluatedPiece piece, EvaluatedSegment edge, Vec2 offset, bool pl)
    {
        var mid = edge.Points.Count == 2 ? Vec2.Lerp(edge.Points[0], edge.Points[1], 0.5) : edge.Points[edge.Points.Count / 2];
        var along = (edge.Points[^1] - edge.Points[0]).Normalized;
        // written along the fold, read from the left or from the bottom
        if (along.X < -1e-6 || Math.Abs(along.X) <= 1e-6 && along.Y > 0) along *= -1;
        var up = new Vec2(along.Y, -along.X);
        var inward = Polygon.Contains(piece.SeamLine, mid + up * 0.3) ? up : up * -1;
        var at = mid + inward * (inward == up ? 0.2 : 0.55);
        d.Text(at + offset, pl ? "NA ZŁOŻENIU" : "PLACE ON FOLD", 0.4, CutColor, TextAnchor.Middle,
            Math.Atan2(along.Y, along.X) * 180 / Math.PI);
    }

    /// <summary>Name, how to cut and material, sized to fit the piece; written along a narrow upright piece.</summary>
    private static void Label(Drawing d, Project project, EvaluatedPiece piece, Vec2 offset, bool pl)
    {
        var at = LabelPoint(piece) + offset;
        var box = piece.Bounds;
        var upright = box.Height > box.Width * 2 && box.Width < 12;
        var (length, across) = upright ? (box.Height, box.Width) : (box.Width, box.Height);
        var material = project.FindMaterial(piece.Source.MaterialId)?.Name;
        var lines = new List<(string Text, double Scale, string Color)>
        {
            (piece.Source.Name, 1, "#000000"),
            (CutText(piece.Source, pl), 0.65, "#000000"),
        };
        if (!string.IsNullOrEmpty(material)) lines.Add((material, 0.55, "#333333"));
        lines.Add((project.Name, 0.45, "#555555"));
        // a strip has room for one line only
        if (across < 6) lines = [(string.Join(" · ", lines.Take(2).Select(l => l.Text)), 0.65, "#000000")];

        var widest = lines.Max(l => PdfText.MeasureWidth(l.Text, l.Scale));
        var size = Math.Clamp(Math.Min(across / 12, length * 0.85 / widest), 0.35, 1.0);
        at = BesideGrain(piece, offset, at, widest * size, lines.Count * size * 0.9, upright);
        var (sin, cos) = upright ? (-1.0, 0.0) : (0.0, 1.0);
        var down = lines.Count == 1 ? size * 0.2 : 0.0;
        foreach (var (text, scale, color) in lines)
        {
            // never smaller than what can be read
            var s = Math.Max(0.28, size * scale);
            d.Text(at + new Vec2(-sin * down, cos * down), text, s, color, TextAnchor.Middle, upright ? -90 : 0);
            d.Items[^1] = (TextPrimitive)d.Items[^1] with { IsLabel = true };
            down += size * (scale == 1 ? 1.1 : 0.8);
        }
    }

    /// <summary>Moves the label off the grain line when the line would run through it and the piece has room.</summary>
    public static Vec2 BesideGrain(EvaluatedPiece piece, Vec2 offset, Vec2 at, double length, double height, bool upright)
    {
        if (piece.Source.Grainline.Count != 2 || !piece.Points.TryGetValue(piece.Source.Grainline[0], out var a) ||
            !piece.Points.TryGetValue(piece.Source.Grainline[1], out var b)) return at;
        a += offset;
        b += offset;
        // across and down the text block, around its first baseline
        var (w, h) = upright ? (height, length) : (length, height);
        var middle = upright ? new Vec2(height * 0.3, 0) : new Vec2(0, height * 0.3);
        var centre = at + middle;
        var grain = Rect.FromPoints([a, b]);
        if (grain.X > centre.X + w / 2 || grain.Right < centre.X - w / 2 || grain.Y > centre.Y + h / 2 || grain.Bottom < centre.Y - h / 2) return at;
        var sideways = grain.Width < grain.Height;
        foreach (var side in new[] { 1, -1 })
        {
            var moved = sideways ? new Vec2((grain.X + grain.Right) / 2 + side * (w / 2 + 0.6), centre.Y) : new Vec2(centre.X, (grain.Y + grain.Bottom) / 2 + side * (h / 2 + 0.6));
            var fits = new[] { new Vec2(-w / 2, 0), new Vec2(w / 2, 0), new Vec2(0, -h / 2), new Vec2(0, h / 2) }
                .All(d => Polygon.Contains(piece.SeamLine, moved + d - offset));
            if (fits) return moved - middle;
        }
        return at;
    }

    /// <summary>A notch: a short cut (6 mm) from the cutting line towards its point on the seam line; null when the point is missing.</summary>
    public static (Vec2 From, Vec2 To)? NotchLine(EvaluatedPiece piece, string point)
    {
        if (!piece.Points.TryGetValue(point, out var p) || piece.SeamLine.Count < 3 || piece.CutLine.Count < 3) return null;
        var (onSeam, normal) = ClosestOnPolygon(piece.SeamLine, p);
        // straight out from the edge the point is on: where another edge has a wider allowance (a casing), the
        // nearest cutting line can belong to the neighbouring edge
        var onCut = FirstCrossing(piece.CutLine, onSeam, normal.Normalized) ?? ClosestOnPolygon(piece.CutLine, onSeam).Point;
        var inward = Vec2.Distance(onCut, onSeam) > 0.05 ? (onSeam - onCut).Normalized : normal * -1;
        return (onCut, onCut + inward * 0.6);
    }

    private static Vec2? FirstCrossing(IReadOnlyList<Vec2> poly, Vec2 from, Vec2 dir)
    {
        static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        double? best = null;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var edge = poly[(i + 1) % poly.Count] - a;
            var den = Cross(dir, edge);
            if (Math.Abs(den) < 1e-12) continue;
            var t = Cross(a - from, edge) / den;
            var u = Cross(a - from, dir) / den;
            if (t >= -1e-6 && u is >= -1e-6 and <= 1 + 1e-6 && (best == null || t < best)) best = t;
        }
        return best is { } d ? from + dir * d : null;
    }

    private static void Arrow(Drawing d, Vec2 from, Vec2 tip)
    {
        var dir = (tip - from).Normalized;
        var perp = dir.Perp;
        d.Line([tip - dir * 0.8 + perp * 0.35, tip, tip - dir * 0.8 - perp * 0.35], false, CutColor, 0.35);
    }

    /// <summary>A point well inside the polygon for the label: the centroid, or where a ring or a bent piece is widest.</summary>
    public static Vec2 LabelPoint(EvaluatedPiece piece)
    {
        var poly = piece.SeamLine;
        double a = 0, cx = 0, cy = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var p = poly[i];
            var q = poly[(i + 1) % poly.Count];
            var cross = p.X * q.Y - q.X * p.Y;
            a += cross;
            cx += (p.X + q.X) * cross;
            cy += (p.Y + q.Y) * cross;
        }
        if (Math.Abs(a) < 1e-9) return Rect.FromPoints(poly).Center;
        var c = new Vec2(cx / (3 * a), cy / (3 * a));
        if (Polygon.Contains(poly, c)) return c;
        var box = Rect.FromPoints(poly);
        const int steps = 16;
        var inside = from y in Enumerable.Range(1, steps - 1) from x in Enumerable.Range(1, steps - 1)
            let p = new Vec2(box.X + box.Width * x / steps, box.Y + box.Height * y / steps)
            where Polygon.Contains(poly, p)
            select p;
        return inside.Select(p => (Vec2?)p).MaxBy(p => Math.Round(Vec2.Distance(p!.Value, ClosestOnPolygon(poly, p.Value).Point), 1)) ?? box.Center;
    }

    public static (Vec2 Point, Vec2 OutwardNormal) ClosestOnPolygon(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        var best = p;
        var bestD = double.MaxValue;
        var bestN = new Vec2(0, -1);
        var sign = Polygon.SignedArea(poly) > 0 ? -1.0 : 1.0;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            var ab = b - a;
            var len2 = Vec2.Dot(ab, ab);
            var t = len2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - a, ab) / len2, 0, 1);
            var q = a + ab * t;
            var dist = Vec2.Distance(p, q);
            if (dist < bestD)
            {
                bestD = dist;
                best = q;
                bestN = ab.Normalized.Perp * sign;
            }
        }
        return (best, bestN);
    }
}
