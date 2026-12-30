using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Dragging points together with the curve handles that belong to them.</summary>
public static partial class ProjectEditor
{
    /// <summary>Two handles within this angle of a straight line through their point make a smooth joint.</summary>
    private const double SmoothDegrees = 1.5;

    /// <summary>Control points of the curves of a piece.</summary>
    public static HashSet<string> CurveHandles(Piece piece) =>
        piece.Outline.Concat(piece.InternalLines).Where(s => s.Kind != SegmentKind.Line)
            .SelectMany(s => new[] { s.Control1, s.Control2 }).OfType<string>().ToHashSet();

    /// <summary>
    /// The direction the points have to keep to: one end of the fold is among them and the other is not. Moved sideways it would
    /// tilt the fold, and the opened piece would get a point or a gap in the middle. Null when they may go anywhere.
    /// </summary>
    public static Vec2? FoldSlide(Piece piece, IReadOnlyDictionary<string, Vec2> points, IReadOnlyCollection<string> names)
    {
        foreach (var fold in piece.Outline.Where(s => s.IsFold && s.Kind == SegmentKind.Line && names.Contains(s.From) != names.Contains(s.To)))
            if (points.TryGetValue(fold.From, out var a) && points.TryGetValue(fold.To, out var b) && Vec2.Distance(a, b) > 1e-6) return (b - a).Normalized;
        return null;
    }

    /// <summary>
    /// Moves points the way they are dragged on the canvas: the curve handles of a moved point go with it, and at a smooth
    /// joint the handle on the other side turns with the one that is moved unless <paramref name="breakHandles"/>.
    /// </summary>
    public static void DragPoints(Project p, string pieceIdOrName, IReadOnlyCollection<string> names, double dx, double dy, bool breakHandles = false)
    {
        var piece = GetPiece(p, pieceIdOrName);
        var start = ProjectEvaluator.EvaluatePoints(p, piece);
        var opposite = breakHandles ? [] : OppositeHandles(piece, start, names);
        MovePoints(p, piece.Id, names, dx, dy);

        // a handle calculated from its point has moved already
        var now = ProjectEvaluator.EvaluatePoints(p, piece);
        foreach (var name in HandlesOf(piece, names))
        {
            if (!start.TryGetValue(name, out var from) || !now.TryGetValue(name, out var at) || piece.FindPoint(name) is not { } handle) continue;
            if (Math.Abs(at.X - from.X) < 1e-6) handle.X = FormulaMath.Shift(handle.X, dx);
            if (Math.Abs(at.Y - from.Y) < 1e-6) handle.Y = FormulaMath.Shift(handle.Y, dy);
        }

        foreach (var (moved, node, other) in opposite)
        {
            now = ProjectEvaluator.EvaluatePoints(p, piece);
            if (!now.TryGetValue(moved, out var m) || !now.TryGetValue(node, out var n) || !now.TryGetValue(other, out var o)) continue;
            var direction = (n - m).Normalized;
            if (direction.Length < 0.5) continue;
            var target = n + direction * Vec2.Distance(start[other], start[node]);
            var point = piece.FindPoint(other)!;
            point.X = FormulaMath.Shift(point.X, target.X - o.X);
            point.Y = FormulaMath.Shift(point.Y, target.Y - o.Y);
        }
    }

    /// <summary>Handles that belong to the given points and are not among them. The single handle of a quadratic curve
    /// belongs to both ends.</summary>
    private static List<string> HandlesOf(Piece piece, IReadOnlyCollection<string> names)
    {
        var result = new List<string>();
        var ends = piece.Outline.Concat(piece.InternalLines).SelectMany(s => new[] { s.From, s.To }).ToHashSet();
        foreach (var s in piece.Outline.Concat(piece.InternalLines).Where(s => s.Kind != SegmentKind.Line))
        {
            var (from, to) = (names.Contains(s.From), names.Contains(s.To));
            if (s.Kind == SegmentKind.Quadratic || s.Control2 == null || s.Control2 == s.Control1)
            {
                if (from && to && s.Control1 != null) result.Add(s.Control1);
                continue;
            }
            if (from && s.Control1 != null) result.Add(s.Control1);
            if (to) result.Add(s.Control2);
        }
        return result.Where(h => !names.Contains(h) && !ends.Contains(h)).Distinct().ToList();
    }

    /// <summary>For each moved handle at a smooth joint: the joint and the handle on its other side.</summary>
    private static List<(string Moved, string Node, string Other)> OppositeHandles(Piece piece, Dictionary<string, Vec2> at, IReadOnlyCollection<string> names)
    {
        var result = new List<(string, string, string)>();
        foreach (var line in new[] { piece.Outline, piece.InternalLines })
            foreach (var before in line.Where(IsCubic))
                foreach (var after in line.Where(s => IsCubic(s) && s != before && s.From == before.To))
                {
                    var (a, node, b) = (before.Control2!, after.From, after.Control1!);
                    if (a == b || names.Contains(node) || names.Contains(a) == names.Contains(b)) continue;
                    if (!at.TryGetValue(a, out var pa) || !at.TryGetValue(node, out var pn) || !at.TryGetValue(b, out var pb)) continue;
                    var (u, v) = ((pn - pa).Normalized, (pb - pn).Normalized);
                    if (Vec2.Dot(u, v) < Math.Cos(SmoothDegrees * Math.PI / 180)) continue;
                    result.Add(names.Contains(a) ? (a, node, b) : (b, node, a));
                }
        return result;

        static bool IsCubic(Segment s) => s is { Kind: SegmentKind.Cubic, Control1: not null, Control2: not null };
    }

    /// <summary>A project that shares everything with the original except one piece, for trying an edit out quickly.</summary>
    internal static Project CopyForPreview(Project p, string pieceId) => new()
    {
        Name = p.Name, Kind = p.Kind, Audience = p.Audience, Measurements = p.Measurements, Variables = p.Variables, Profiles = p.Profiles,
        ActiveProfile = p.ActiveProfile, Materials = p.Materials, Accessories = p.Accessories, Embroideries = p.Embroideries, Seams = p.Seams,
        Pieces = p.Pieces.Select(x => x.Id == pieceId ? Serialization.CloneObject(x) : x).ToList(),
    };

    /// <summary>Other points whose coordinates the formulas of a point use.</summary>
    public static IReadOnlyList<(string PieceId, string Point)> ReferencedPoints(Project p, Piece piece, string name)
    {
        var result = new List<(string, string)>();
        if (piece.FindPoint(name) is not { } point) return result;
        foreach (var formula in new[] { point.X, point.Y })
        {
            if (!Expression.TryParse(formula, out var e, out _)) continue;
            foreach (var parts in e!.Identifiers.Select(i => i.Split('.')))
            {
                var owner = parts.Length switch
                {
                    2 => piece,
                    3 => p.FindPiece(parts[0]) ?? p.Pieces.FirstOrDefault(x => x.Name.Replace(" ", "") == parts[0]),
                    _ => null,
                };
                if (owner?.FindPoint(parts[^2]) == null) continue;
                result.Add((owner.Id, parts[^2]));
                if (parts[^1] == "len" && owner.Outline.FirstOrDefault(s => s.From == parts[^2]) is { } edge) result.Add((owner.Id, edge.To));
            }
        }
        return result.Distinct().Where(r => r != (piece.Id, name)).ToList();
    }
}
