using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Evaluation;

/// <summary>Finds the waist of a skirt or trouser panel: an edge along its top, or the inner arc of a circle skirt.</summary>
public static class WaistEdge
{
    /// <summary>A panel that hangs from the waist, not a bodice.</summary>
    public static bool IsPanel(EvaluatedPiece piece) => piece.IsValid && piece.Source.Outline.Count >= 4 && piece.Edges.Count == piece.Source.Outline.Count
        && piece.Source.Placement is { Top: > 15, Region: "front" or "back" or "leg-front" or "leg-back" };

    /// <summary>The waist edges of a panel (several when a pocket or a seam divides the waist); none on other pieces.</summary>
    public static IReadOnlyList<int> Of(EvaluatedPiece piece) =>
        IsPanel(piece) ? Enumerable.Range(0, piece.Edges.Count).Where(i => Is(piece, i)).ToList() : [];

    public static bool Is(EvaluatedPiece piece, int edge)
    {
        if (!IsPanel(piece) || edge < 0 || edge >= piece.Edges.Count || piece.Edges[edge].Source.IsFold) return false;
        var line = piece.Edges[edge].Points;
        if (line.Count < 2) return false;
        // the waist of a full circle falls as far as it runs across
        if (FitReport.Ring(piece) is { Angle: > 0.3 } ring) return line.All(q => Math.Abs(Vec2.Distance(q, ring.Centre) - ring.Radius) < 0.1 * ring.Radius + 0.5);
        return Math.Abs(line[^1].X - line[0].X) > Math.Abs(line[^1].Y - line[0].Y) && line.Average(q => q.Y) < piece.SeamLine.Min(q => q.Y) + 5;
    }

    /// <summary>How far below the top of its piece a place lies; on a circle skirt measured straight away from the waist.</summary>
    public static double Depth(EvaluatedPiece piece, Vec2 at) =>
        FitReport.Ring(piece) is { Angle: > 0.3 } ring ? Vec2.Distance(at, ring.Centre) - ring.Radius : at.Y - piece.SeamLine.Min(q => q.Y);

    /// <summary>The place lies nearer to the centre line than to the side; pieces are drawn with the centre at x = 0.</summary>
    internal static bool IsNearCentre(EvaluatedPiece piece, Vec2 at) => FitReport.Ring(piece) is { Angle: > 0.3 } ring
        ? Math.Atan2(Math.Abs(at.X - ring.Centre.X), at.Y - ring.Centre.Y) < 0.4 * ring.Angle
        : Math.Abs(at.X) < 0.4 * piece.SeamLine.Max(q => Math.Abs(q.X));
}
