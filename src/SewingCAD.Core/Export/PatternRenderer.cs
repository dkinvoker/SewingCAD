using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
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

        foreach (var e in piece.Edges.Where(e => e.Source.IsFold))
        {
            d.Line(Tr(e.Points), false, CutColor, 0.6, [8, 2, 1, 2]);
            var mid = e.Points[e.Points.Count / 2] + offset;
            d.Text(mid + new Vec2(0.3, -0.3), "FOLD / ZAGIĘCIE", 0.35, CutColor);
        }

        foreach (var line in piece.InternalLines)
            d.Line(Tr(line.Points), false, InternalColor, 0.35);

        // notches: short line perpendicular to the cut line at the point
        foreach (var n in piece.Source.Notches)
        {
            if (!piece.Points.TryGetValue(n, out var p)) continue;
            var (closest, normal) = ClosestOnPolygon(piece.SeamLine, p);
            // notch: a short cut from the cutting line into the seam allowance
            var outPt = closest + normal * MaxAllowance(piece) + offset;
            d.Line([outPt, outPt - normal * 0.6], false, CutColor, 0.5);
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

        if (options.ShowLabels && piece.SeamLine.Count >= 3)
        {
            var c = LabelPoint(piece) + offset;
            var material = project.FindMaterial(piece.Source.MaterialId);
            var cut = $"{piece.Source.CutCount}x" + (piece.Source.CutOnFold ? " (fold)" : "") + (piece.Source.MirroredPair ? " (pair)" : "");
            var size = Math.Clamp(Math.Min(piece.Bounds.Width, piece.Bounds.Height) / 12, 0.35, 1.0);
            d.Text(c, piece.Source.Name, size, "#000000", TextAnchor.Middle);
            d.Text(c + new Vec2(0, size * 1.1), $"{project.Name} • {cut}", size * 0.55, "#333333", TextAnchor.Middle);
            if (material != null)
                d.Text(c + new Vec2(0, size * 1.9), material.Name, size * 0.55, "#333333", TextAnchor.Middle);
        }
    }

    private static double MaxAllowance(EvaluatedPiece piece) =>
        piece.Edges.Count == 0 ? 1 : piece.Edges.Max(e => e.SeamAllowance);

    private static void Arrow(Drawing d, Vec2 from, Vec2 tip)
    {
        var dir = (tip - from).Normalized;
        var perp = dir.Perp;
        d.Line([tip - dir * 0.8 + perp * 0.35, tip, tip - dir * 0.8 - perp * 0.35], false, CutColor, 0.35);
    }

    /// <summary>A point well inside the polygon for the label (centroid, or fallback to centre of bounds).</summary>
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
        return Polygon.Contains(poly, c) ? c : Rect.FromPoints(poly).Center;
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
