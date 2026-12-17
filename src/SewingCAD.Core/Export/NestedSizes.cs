using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>One size of a nested (multi-size) pattern.</summary>
public sealed record SizeVariant(string Name, EvaluatedProject Project);

/// <summary>
/// Nested pattern: every measurement profile ("size") of the project drawn on top of each other, like the pattern
/// sheets in sewing magazines. Each size has its own colour and line style (readable on a black-and-white printer
/// too). The pieces share the origin of their coordinates, so the sizes grow from the same reference point.
/// </summary>
public static class NestedSizes
{
    /// <summary>Colour + dash per size; the order repeats with a heavier line after the sixth size.</summary>
    public static readonly (string Color, double[]? Dash)[] Styles =
    [
        ("#1D4ED8", null),
        ("#DC2626", [4, 1.5]),
        ("#15803D", [6, 1.5, 1, 1.5]),
        ("#9333EA", [1.2, 1.2]),
        ("#EA580C", [8, 2, 1, 2, 1, 2]),
        ("#0F766E", [3, 3]),
    ];

    public static (string Color, double[]? Dash) StyleOf(int index) => Styles[index % Styles.Length];

    /// <summary>True when the colour is one of the size colours (used to find outlines in a drawing).</summary>
    public static bool IsSizeColor(string color) => Styles.Any(s => s.Color == color);

    /// <summary>Evaluates the project once per measurement profile, in the order the profiles are listed.</summary>
    public static List<SizeVariant> Evaluate(Project project, IEnumerable<string>? profiles = null)
    {
        var names = (profiles ?? project.Profiles.Select(p => p.Name)).ToList();
        var result = new List<SizeVariant>();
        foreach (var name in names)
        {
            if (project.FindProfile(name) == null) continue;
            var clone = ProjectSerializer.Clone(project);
            clone.ActiveProfile = name;
            result.Add(new SizeVariant(name, ProjectEvaluator.Evaluate(clone)));
        }
        return result;
    }

    /// <summary>1:1 drawing of all sizes nested: cut lines per size, grainline, notches and labels of the middle size.</summary>
    public static Drawing Render(IReadOnlyList<SizeVariant> sizes, RenderOptions? options = null)
    {
        options ??= new RenderOptions();
        if (sizes.Count == 0) throw new ArgumentException("No sizes to nest.", nameof(sizes));
        var drawing = new Drawing();
        var middle = sizes[sizes.Count / 2].Project;
        var pieceIds = middle.Pieces.Where(p => p.SeamLine.Count >= 3)
            .Where(p => options.PieceIds == null || options.PieceIds.Contains(p.Source.Id))
            .Select(p => p.Source.Id).ToList();

        // pack by the union of all sizes, so the biggest size never runs into a neighbour
        var unions = pieceIds.ToDictionary(id => id, id => Rect.FromPoints(sizes
            .Select(s => s.Project.Piece(id)).Where(p => p != null && p.CutLine.Count >= 3).SelectMany(p => p!.CutLine)));
        var offsets = Pack(pieceIds, unions, options);

        var y0 = 0.0;
        if (!string.IsNullOrEmpty(options.Title))
        {
            drawing.Text(new Vec2(0, 1.2), options.Title, 1.0, "#000000");
            if (!string.IsNullOrEmpty(options.Subtitle)) drawing.Text(new Vec2(0, 2.2), options.Subtitle, 0.5, "#444444");
            y0 = 3.5;
        }
        // legend: one line sample per size
        for (var i = 0; i < sizes.Count; i++)
        {
            var (color, dash) = StyleOf(i);
            var x = i * 6.0;
            drawing.Line([new Vec2(x, y0 + 0.5), new Vec2(x + 3, y0 + 0.5)], false, color, 0.5, dash);
            drawing.Text(new Vec2(x + 3.4, y0 + 0.7), sizes[i].Name, 0.5, color);
        }
        y0 += 2;

        foreach (var id in pieceIds)
        {
            var offset = offsets[id] + new Vec2(0, y0);
            for (var i = 0; i < sizes.Count; i++)
            {
                var piece = sizes[i].Project.Piece(id);
                if (piece == null || piece.CutLine.Count < 3) continue;
                var (color, dash) = StyleOf(i);
                var width = i >= Styles.Length ? 0.6 : 0.4;
                var cut = piece.CutLine.Select(p => p + offset).ToList();
                drawing.Line(cut, true, color, width, dash);
                // size name at the lowest point of its cut line (the sizes spread most at the hem)
                var low = cut.MaxBy(p => p.Y);
                drawing.Text(low + new Vec2(0.2, -0.15), sizes[i].Name, 0.35, color);
                foreach (var n in piece.Source.Notches)
                {
                    if (!piece.Points.TryGetValue(n, out var np)) continue;
                    var (c, normal) = PatternRenderer.ClosestOnPolygon(piece.SeamLine, np);
                    var allowance = piece.Edges.Count == 0 ? 1 : piece.Edges.Max(e => e.SeamAllowance);
                    var o = c + normal * allowance + offset;
                    drawing.Line([o, o - normal * 0.6], false, color, 0.4);
                }
            }
            // grainline and label from the middle size
            var mid = middle.Piece(id)!;
            var labelOptions = new RenderOptions { ShowCutLine = false, ShowSeamLine = false, ShowLabels = options.ShowLabels };
            var trimmed = new EvaluatedPiece { Source = mid.Source };
            // notches are drawn per size above, so leave their points out here
            foreach (var kv in mid.Points.Where(kv => !mid.Source.Notches.Contains(kv.Key) || mid.Source.Grainline.Contains(kv.Key)))
                trimmed.Points[kv.Key] = kv.Value;
            trimmed.SeamLine = mid.SeamLine;
            trimmed.Edges.AddRange(mid.Edges.Where(e => e.Source.IsFold));
            var sub = new Drawing();
            PatternRenderer.DrawPiece(sub, middle.Source, trimmed, offset, labelOptions);
            foreach (var item in sub.Items) drawing.Items.Add(item);
        }
        drawing.Bounds = drawing.ComputeBounds();
        return drawing;
    }

    private static Dictionary<string, Vec2> Pack(List<string> ids, Dictionary<string, Rect> bounds, RenderOptions options)
    {
        var result = new Dictionary<string, Vec2>();
        var width = Math.Max(options.PackWidth, ids.Count == 0 ? 0 : ids.Max(id => bounds[id].Width) + options.Gap);
        double x = 0, y = 0, rowH = 0;
        foreach (var id in ids.OrderByDescending(id => bounds[id].Height))
        {
            var b = bounds[id];
            if (x > 0 && x + b.Width > width)
            {
                x = 0;
                y += rowH + options.Gap;
                rowH = 0;
            }
            result[id] = new Vec2(x - b.X, y - b.Y);
            x += b.Width + options.Gap;
            rowH = Math.Max(rowH, b.Height);
        }
        return result;
    }
}
