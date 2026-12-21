namespace SewingCAD.Core.Model;

/// <summary>Uniform access to all edges of a seam (the first edge of each side plus the additional ones).</summary>
public static class SeamEdges
{
    public static IEnumerable<(string Piece, int Edge)> SideA(this Seam s) =>
        new[] { (s.PieceA, s.EdgeA) }.Concat((s.MoreA ?? []).Select(e => (e.Piece, e.Edge)));

    public static IEnumerable<(string Piece, int Edge)> SideB(this Seam s) =>
        new[] { (s.PieceB, s.EdgeB) }.Concat((s.MoreB ?? []).Select(e => (e.Piece, e.Edge)));

    public static IEnumerable<(string Piece, int Edge)> AllEdges(this Seam s) => s.SideA().Concat(s.SideB());

    /// <summary>True when the seam joins the two copies of one edge (centre back of a mirrored pair, crotch).</summary>
    public static bool IsSelfSeam(this Seam s) =>
        s.PieceA == s.PieceB && s.EdgeA == s.EdgeB && s.MoreA is not { Count: > 0 } && s.MoreB is not { Count: > 0 };

    /// <summary>Replaces the edges of both sides. Returns false (and changes nothing) when a side would be empty.</summary>
    public static bool SetEdges(this Seam s, IReadOnlyList<(string Piece, int Edge)> a, IReadOnlyList<(string Piece, int Edge)> b)
    {
        if (a.Count == 0 || b.Count == 0) return false;
        (s.PieceA, s.EdgeA) = a[0];
        (s.PieceB, s.EdgeB) = b[0];
        s.MoreA = a.Skip(1).Select(e => new SeamEdge { Piece = e.Piece, Edge = e.Edge }).ToList();
        s.MoreB = b.Skip(1).Select(e => new SeamEdge { Piece = e.Piece, Edge = e.Edge }).ToList();
        return true;
    }
}
