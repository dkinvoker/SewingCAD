using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Evaluation;

/// <summary>A tape measure between two places of a piece (cm).</summary>
/// <param name="Along">Shortest way along the outline, null when an end is not on it.</param>
/// <param name="AlongOther">The other way round a closed outline.</param>
public sealed record MeasuredDistance(double Straight, double Dx, double Dy, double? Along, double? AlongOther);

public static class PatternMeasure
{
    /// <summary>How far from the outline a place still counts as lying on it (cm).</summary>
    private const double OnOutline = 0.05;

    public static MeasuredDistance Between(EvaluatedPiece piece, Vec2 a, Vec2 b)
    {
        double? along = null, other = null;
        if (Position(piece, a) is { } pa && Position(piece, b) is { } pb)
        {
            var total = piece.Edges.Sum(e => e.Length);
            var direct = Math.Abs(pa - pb);
            var closed = piece.SeamLine.Count >= 3;
            along = closed ? Math.Min(direct, total - direct) : direct;
            if (closed) other = Math.Max(direct, total - direct);
        }
        return new MeasuredDistance(Vec2.Distance(a, b), b.X - a.X, b.Y - a.Y, along, other);
    }

    /// <summary>Distance from the start of the outline to the place on it closest to <paramref name="p"/>, null when it is not on the outline.</summary>
    private static double? Position(EvaluatedPiece piece, Vec2 p)
    {
        double walked = 0, bestDistance = OnOutline;
        double? best = null;
        foreach (var edge in piece.Edges)
            for (var i = 0; i + 1 < edge.Points.Count; i++)
            {
                var (a, b) = (edge.Points[i], edge.Points[i + 1]);
                var length = Vec2.Distance(a, b);
                var t = length < 1e-9 ? 0 : Math.Clamp(Vec2.Dot(p - a, b - a) / (length * length), 0, 1);
                var d = Vec2.Distance(p, a + (b - a) * t);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = walked + length * t;
                }
                walked += length;
            }
        return best;
    }
}
