using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>Finds the crotch of a trouser leg from its shape, so that the inseam is not taken for the side seam.</summary>
public static class LegOutline
{
    /// <summary>
    /// The edges that leave the crotch point: up to the waist (centre front or back) and down to the hem (inseam).
    /// Null when the piece is not a leg or has no crotch point (a side panel).
    /// </summary>
    /// <param name="shallow">Take the clearest outermost corner also when it turns by little, as in a front drawn with straight lines.</param>
    public static (IReadOnlySet<int> Centre, IReadOnlySet<int> Inseam)? Of(EvaluatedPiece piece, bool shallow = false)
    {
        if (!piece.Source.Placement.Region.StartsWith("leg", StringComparison.Ordinal) || piece.Edges.Count != piece.Source.Outline.Count || piece.Edges.Count < 4) return null;
        double left = piece.SeamLine.Min(q => q.X), right = piece.SeamLine.Max(q => q.X);
        var n = piece.Edges.Count;
        foreach (var i in shallow ? Enumerable.Range(0, n).Where(i => Turn(piece, i) > 12).OrderByDescending(i => Turn(piece, i)) : Enumerable.Range(0, n))
        {
            // the outermost corner between an edge that goes up and one that goes down
            var (before, after) = (piece.Edges[(i + n - 1) % n].Points, piece.Edges[i].Points);
            var at = after[0];
            if (Math.Min(at.X - left, right - at.X) > 0.5 || !shallow && !IsCorner(piece, i)) continue;
            double one = before[0].Y - at.Y, two = after[^1].Y - at.Y;
            if (Math.Min(one, two) > -4 || Math.Max(one, two) < 0.5) continue;
            var forwardIsUp = two < 0;
            return (Run(i, forwardIsUp), Run(i, !forwardIsUp));
        }
        return null;

        HashSet<int> Run(int vertex, bool forward)
        {
            var edges = new HashSet<int>();
            for (var k = 0; k < n - 2; k++)
            {
                edges.Add(((forward ? vertex + k : vertex - 1 - k) % n + n) % n);
                if (IsCorner(piece, ((forward ? vertex + k + 1 : vertex - 1 - k) % n + n) % n)) break;
            }
            return edges;
        }
    }

    /// <summary>The seam joins a front to a back above the crotch point, where front belongs to front and back to back.</summary>
    public static bool JoinsFrontToBackAtTheCentre(EvaluatedProject ev, Seam seam)
    {
        bool AllCentre(IEnumerable<(string Piece, int Edge)> side, string region) => side.All(e =>
            ev.Piece(e.Piece) is { IsValid: true } p && p.Source.Placement.Region == region && Of(p) is { } leg && leg.Centre.Contains(e.Edge));
        var (a, b) = (seam.SideA().ToList(), seam.SideB().ToList());
        return AllCentre(a, "leg-front") && AllCentre(b, "leg-back") || AllCentre(a, "leg-back") && AllCentre(b, "leg-front");
    }

    /// <summary>The outline turns clearly at the start of an edge (seen 3 cm along both edges, so the end of a curve counts).</summary>
    private static bool IsCorner(EvaluatedPiece piece, int edge) => Turn(piece, edge) > 50;

    /// <summary>By how many degrees the outline turns at the start of an edge.</summary>
    private static double Turn(EvaluatedPiece piece, int edge)
    {
        var n = piece.Edges.Count;
        var after = piece.Edges[edge].Points;
        var before = Enumerable.Reverse(piece.Edges[(edge + n - 1) % n].Points).ToList();
        return 180 - Math.Acos(Math.Clamp(Vec2.Dot((Along(after) - after[0]).Normalized, (Along(before) - before[0]).Normalized), -1, 1)) * 180 / Math.PI;
    }

    private static Vec2 Along(List<Vec2> line, double distance = 3)
    {
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var step = Vec2.Distance(line[i], line[i + 1]);
            if (step >= distance) return Vec2.Lerp(line[i], line[i + 1], distance / step);
            distance -= step;
        }
        return line[^1];
    }
}
