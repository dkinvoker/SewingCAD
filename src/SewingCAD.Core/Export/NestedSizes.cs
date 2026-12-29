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
        var (legend, pieces) = Parts(sizes, options);
        var drawing = new Drawing();

        // pack by the union of all sizes, so the biggest size never runs into a neighbour
        var unions = pieces.ToDictionary(p => p.Id, p => p.Union);
        var offsets = Pack(pieces.Select(p => p.Id).ToList(), unions, options);

        var y0 = 0.0;
        if (!string.IsNullOrEmpty(options.Title))
        {
            drawing.Text(new Vec2(0, 1.2), options.Title, 1.0, "#000000");
            if (!string.IsNullOrEmpty(options.Subtitle)) drawing.Text(new Vec2(0, 2.2), options.Subtitle, 0.5, "#444444");
            y0 = 3.5;
        }
        drawing.Items.AddRange(legend.Items.Select(i => PageGrid.Move(i, new Vec2(0, y0))));
        y0 += 2;

        foreach (var (id, part, _) in pieces)
            drawing.Items.AddRange(part.Items.Select(i => PageGrid.Move(i, offsets[id] + new Vec2(0, y0))));
        drawing.Bounds = drawing.ComputeBounds();
        return drawing;
    }

    /// <summary>The legend of sizes and every piece (all its sizes on top of each other, in piece coordinates).</summary>
    internal static (Drawing Legend, List<(string Id, Drawing Drawing, Rect Union)> Pieces) Parts(IReadOnlyList<SizeVariant> sizes, RenderOptions options)
    {
        if (sizes.Count == 0) throw new ArgumentException("No sizes to nest.", nameof(sizes));
        var middle = sizes[sizes.Count / 2].Project;

        // legend: one line sample per size
        var legend = new Drawing();
        for (var i = 0; i < sizes.Count; i++)
        {
            var (color, dash) = StyleOf(i);
            var x = i * 3.0;
            legend.Line([new Vec2(x, 0.5), new Vec2(x + 1.5, 0.5)], false, color, 0.5, dash);
            legend.Text(new Vec2(x + 1.7, 0.7), sizes[i].Name, 0.5, color);
        }

        var pieces = new List<(string, Drawing, Rect)>();
        foreach (var mid in middle.Pieces.Where(p => p.SeamLine.Count >= 3)
                     .Where(p => options.PieceIds == null || options.PieceIds.Contains(p.Source.Id)))
        {
            var id = mid.Source.Id;
            var drawing = new Drawing();
            var union = Rect.FromPoints(sizes.Select(s => s.Project.Piece(id)).Where(p => p != null && p.CutLine.Count >= 3).SelectMany(p => p!.CutLine));
            for (var i = 0; i < sizes.Count; i++)
            {
                var piece = sizes[i].Project.Piece(id);
                if (piece == null || piece.CutLine.Count < 3) continue;
                var (color, dash) = StyleOf(i);
                var width = i >= Styles.Length ? 0.6 : 0.4;
                drawing.Line(piece.CutLine, true, color, width, dash);
                // size name at the lowest point of its cut line (the sizes spread most at the hem)
                var low = piece.CutLine.MaxBy(p => p.Y);
                drawing.Text(low + new Vec2(0.2, -0.15), sizes[i].Name, 0.35, color);
                foreach (var n in piece.Source.Notches)
                    if (PatternRenderer.NotchLine(piece, n) is var (from, to)) drawing.Line([from, to], false, color, 0.4);
            }
            // grainline and label from the middle size
            var labelOptions = new RenderOptions { ShowCutLine = false, ShowSeamLine = false, ShowLabels = options.ShowLabels, Language = options.Language };
            var trimmed = new EvaluatedPiece { Source = mid.Source };
            // notches are drawn per size above, so leave their points out here
            foreach (var kv in mid.Points.Where(kv => !mid.Source.Notches.Contains(kv.Key) || mid.Source.Grainline.Contains(kv.Key)))
                trimmed.Points[kv.Key] = kv.Value;
            trimmed.SeamLine = mid.SeamLine;
            trimmed.Edges.AddRange(mid.Edges.Where(e => e.Source.IsFold));
            PatternRenderer.DrawPiece(drawing, middle.Source, trimmed, new Vec2(0, 0), labelOptions);
            pieces.Add((id, drawing, union));
        }
        return (legend, pieces);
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
