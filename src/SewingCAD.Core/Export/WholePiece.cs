using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>
/// A piece as it is cut from a single layer of fabric: pieces drawn as a half on the fold are opened to their full shape.
/// Coordinates are those of the piece (cm, y down).
/// </summary>
public sealed class WholePiece
{
    public required EvaluatedPiece Piece { get; init; }
    /// <summary>Closed cutting outline; two halves when the fold is not a straight side of the piece.</summary>
    public List<List<Vec2>> Cut { get; } = [];
    /// <summary>Closed stitching outline(s).</summary>
    public List<List<Vec2>> Seam { get; } = [];
    public List<List<Vec2>> InternalLines { get; } = [];
    /// <summary>Short cuts from the cutting line into the allowance; the ends of the fold get one each (centre marks).</summary>
    public List<(Vec2 From, Vec2 To)> Notches { get; } = [];
    public (Vec2 From, Vec2 To)? Grainline { get; private set; }
    public Rect Bounds { get; private set; }

    public static WholePiece Of(EvaluatedPiece piece) => Of(piece, piece.Source.CutOnFold);

    public static WholePiece Of(EvaluatedPiece piece, bool unfold)
    {
        const double notch = 0.6;
        var whole = new WholePiece { Piece = piece };
        var internals = piece.InternalLines.Select(l => l.Points.ToList()).ToList();
        var notches = new List<(Vec2, Vec2)>();
        foreach (var n in piece.Source.Notches)
            if (PatternRenderer.NotchLine(piece, n) is { } line) notches.Add(line);
        if (piece.Source.Grainline.Count == 2 && piece.Points.TryGetValue(piece.Source.Grainline[0], out var g1) &&
            piece.Points.TryGetValue(piece.Source.Grainline[1], out var g2)) whole.Grainline = (g1, g2);

        whole.InternalLines.AddRange(internals);
        whole.Notches.AddRange(notches);
        if (!unfold)
        {
            whole.Cut.Add(piece.CutLine.ToList());
            if (piece.SeamLine.Count >= 3) whole.Seam.Add(piece.SeamLine.ToList());
        }
        else
        {
            // without a fold edge the left side of the piece lies on the fold
            var b = Rect.FromPoints(piece.CutLine);
            var origin = new Vec2(b.X, b.Y);
            var along = new Vec2(0, 1);
            if (piece.Edges.FirstOrDefault(e => e.Source.IsFold && e.Points.Count > 1) is { } fold && Vec2.Distance(fold.Points[0], fold.Points[^1]) > 0.1)
            {
                origin = fold.Points[0];
                along = (fold.Points[^1] - fold.Points[0]).Normalized;
            }
            Vec2 Reflect(Vec2 p)
            {
                var d = p - origin;
                return origin + along * (2 * Vec2.Dot(d, along)) - d;
            }
            Open(piece.CutLine, origin, along, Reflect, whole.Cut);
            if (piece.SeamLine.Count >= 3) Open(piece.SeamLine, origin, along, Reflect, whole.Seam);
            whole.InternalLines.AddRange(internals.Select(l => l.Select(Reflect).ToList()));
            whole.Notches.AddRange(notches.Select(n => (Reflect(n.Item1), Reflect(n.Item2))));
            if (whole.Cut.Count == 1)
            {
                var ends = piece.CutLine.Where(p => OnLine(p, origin, along)).OrderBy(p => Vec2.Dot(p - origin, along)).ToList();
                whole.Notches.Add((ends[0], ends[0] + along * notch));
                whole.Notches.Add((ends[^1], ends[^1] - along * notch));
            }
        }
        whole.Bounds = Rect.FromPoints(whole.Cut.SelectMany(o => o));
        return whole;
    }

    private static bool OnLine(Vec2 p, Vec2 origin, Vec2 along) => Math.Abs(Vec2.Dot(p - origin, along.Perp)) < 0.02;

    /// <summary>Joins an outline with its mirror image across the fold into one outline.</summary>
    private static void Open(List<Vec2> outline, Vec2 origin, Vec2 along, Func<Vec2, Vec2> reflect, List<List<Vec2>> result)
    {
        var n = outline.Count;
        var on = outline.Select(p => OnLine(p, origin, along)).ToArray();
        var starts = Enumerable.Range(0, n).Where(i => on[i] && !on[(i + 1) % n]).ToList();
        if (starts.Count != 1)
        {
            result.Add(outline.ToList());
            result.Add(outline.Select(reflect).ToList());
            return;
        }
        var path = new List<Vec2> { outline[starts[0]] };
        for (var i = starts[0] + 1; ; i++)
        {
            path.Add(outline[i % n]);
            if (on[i % n]) break;
        }
        result.Add([.. path, .. path.Skip(1).Take(path.Count - 2).Reverse().Select(reflect)]);
    }
}
