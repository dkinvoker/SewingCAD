using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Moving and aligning several points at once without breaking their formulas.</summary>
public static partial class ProjectEditor
{
    [GeneratedRegex(@"(?<![\p{L}\p{Nd}_.])(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\.(?<axis>x|y|len)\b")]
    private static partial Regex PointReference();

    /// <summary>
    /// Moves points of a piece by (dx, dy) cm. A point whose formula refers to another moved point is not moved twice:
    /// formulas change only where the point would not follow by itself.
    /// </summary>
    public static void MovePoints(Project p, string pieceIdOrName, IReadOnlyCollection<string> names, double dx, double dy)
    {
        var piece = GetPiece(p, pieceIdOrName);
        var points = RequirePoints(piece, names);
        var start = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!.Points;
        // depth in the reference graph, separately for x and y (A.x may use B.x while B.y uses A.y)
        var depth = new Dictionary<(string, char), int>();
        int Depth(string name, char axis)
        {
            if (depth.TryGetValue((name, axis), out var d)) return d;
            depth[(name, axis)] = 0; // circular references end here
            var formula = piece.FindPoint(name) is { } pt ? (axis == 'x' ? pt.X : pt.Y) : "";
            d = 0;
            foreach (Match m in PointReference().Matches(formula))
            {
                var other = m.Groups["name"].Value;
                if (m.Groups["axis"].Value != "y") d = Math.Max(d, Depth(other, 'x') + 1);
                if (m.Groups["axis"].Value != "x") d = Math.Max(d, Depth(other, 'y') + 1);
            }
            return depth[(name, axis)] = d;
        }

        foreach (var level in points.SelectMany(pt => new[] { (Point: pt, Axis: 'x'), (Point: pt, Axis: 'y') })
                     .GroupBy(c => Depth(c.Point.Name, c.Axis)).OrderBy(g => g.Key))
        {
            var now = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!.Points;
            foreach (var (pt, axis) in level)
            {
                if (!start.TryGetValue(pt.Name, out var from) || !now.TryGetValue(pt.Name, out var at)) continue;
                if (axis == 'x') pt.X = FormulaMath.Shift(pt.X, from.X + dx - at.X);
                else pt.Y = FormulaMath.Shift(pt.Y, from.Y + dy - at.Y);
            }
        }
    }

    /// <summary>Lines points up with <paramref name="reference"/>: one below another (vertical, same x) or side by side
    /// (same y). They get the formula of a reference to it, so they stay aligned in every size.</summary>
    public static void AlignPoints(Project p, string pieceIdOrName, IReadOnlyCollection<string> names, string reference, bool vertical)
    {
        var piece = GetPiece(p, pieceIdOrName);
        var points = RequirePoints(piece, names);
        var target = RequirePoints(piece, [reference])[0];
        foreach (var pt in points.Where(x => x != target))
        {
            var link = $"{target.Name}.{(vertical ? "x" : "y")}";
            if (vertical) pt.X = link;
            else pt.Y = link;
            var ev = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
            if (!ev.Points.ContainsKey(pt.Name) || !ev.Points.ContainsKey(target.Name))
                throw new EditException(CoreText.F("Point '{0}' is calculated from '{1}': align to '{1}' instead (select it last)", target.Name, pt.Name));
        }
    }

    private static List<PatternPoint> RequirePoints(Piece piece, IEnumerable<string> names) =>
        names.Distinct().Select(n => piece.FindPoint(n) ?? throw new EditException(CoreText.F("No point '{0}' in {1}", n, piece.Name))).ToList();
}
