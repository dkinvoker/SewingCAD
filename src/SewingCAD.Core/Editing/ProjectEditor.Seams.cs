using SewingCAD.Core.Expressions;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Seams of several edges, and keeping seams and drawings attached to their edges while an outline is edited.</summary>
public static partial class ProjectEditor
{
    /// <summary>Adds another edge to side A or B of a seam.</summary>
    public static void AddSeamEdge(Project p, string seamId, bool sideA, string pieceIdOrName, int edge)
    {
        var seam = GetSeam(p, seamId);
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, edge);
        if (seam.AllEdges().Contains((piece.Id, edge)))
            throw new EditException(CoreText.F("Edge {0} of {1} already belongs to this seam", edge + 1, piece.Name));
        (sideA ? seam.MoreA : seam.MoreB).Add(new SeamEdge { Piece = piece.Id, Edge = edge });
    }

    /// <summary>
    /// Refuses edges that another seam already sews. The editor lets a duplicate exist while the user is still picking edges
    /// (the pattern check lists it), so <see cref="AddSeam"/> itself does not call this.
    /// </summary>
    public static void RequireUnsewnEdges(Project p, Seam seam)
    {
        foreach (var (first, second, pieceId, edge) in EdgesSewnTwice(p))
            if (first == seam || second == seam)
                throw new EditException(CoreText.F("Edge {0} of {1} is already sewn by the seam '{2}'", edge, GetPiece(p, pieceId).Name, (first == seam ? second : first).Name));
    }

    /// <summary>Pairs of seams that sew the same edge.</summary>
    public static IEnumerable<(Seam First, Seam Second, string Piece, int Edge)> EdgesSewnTwice(Project p)
    {
        var owner = new Dictionary<(string Piece, int Edge), Seam>();
        foreach (var seam in p.Seams)
        foreach (var edge in seam.AllEdges().Distinct())
            if (!owner.TryAdd(edge, seam)) yield return (owner[edge], seam, edge.Piece, edge.Edge);
    }

    /// <summary>Sets the intended length difference of a seam ("3", "stand*2", "-15%"; empty = none).</summary>
    public static void SetSeamEase(Project p, string seamId, string? ease)
    {
        var seam = GetSeam(p, seamId);
        if (string.IsNullOrWhiteSpace(ease))
        {
            seam.Ease = null;
            return;
        }
        ease = ease.Trim();
        RequireFormula(ease.EndsWith('%') ? ease[..^1] : ease, "ease");
        seam.Ease = ease;
    }

    public static Seam GetSeam(Project p, string idOrName) =>
        p.Seams.FirstOrDefault(s => s.Id == idOrName) ?? p.Seams.FirstOrDefault(s => s.Name == idOrName)
        ?? throw new EditException(CoreText.F("No seam '{0}'", idOrName));

    private static void RequireEdge(Piece piece, int edge)
    {
        if (edge < 0 || edge >= piece.Outline.Count) throw new EditException(CoreText.F("Edge {0} out of range for {1}", edge, piece.Name));
    }

    /// <summary>
    /// Changes the outline of a piece and re-points everything that refers to its edges by number (seams, step drawings).
    /// Edges are followed by object; <paramref name="mutate"/> may return, for an edge that was split, the edges replacing it.
    /// Seams that lose all edges of a side are removed.
    /// </summary>
    public static void EditOutline(Project p, Piece piece, Func<Dictionary<Segment, Segment[]>?> mutate)
    {
        var before = piece.Outline.ToList();
        var replaced = mutate() ?? [];
        var map = new List<int[]>();
        foreach (var old in before)
        {
            var now = replaced.TryGetValue(old, out var parts) ? parts : [old];
            map.Add(now.Select(s => piece.Outline.IndexOf(s)).Where(i => i >= 0).ToArray());
        }
        if (before.Count == piece.Outline.Count && map.Select((m, i) => m.Length == 1 && m[0] == i).All(x => x)) return;

        IEnumerable<int> Map(int edge) => edge >= 0 && edge < map.Count ? map[edge] : [];

        List<(string, int)> Side(IEnumerable<(string Piece, int Edge)> side) =>
            side.SelectMany(e => e.Piece == piece.Id ? Map(e.Edge).Select(i => (e.Piece, i)) : [e]).Distinct().ToList();
        foreach (var seam in p.Seams.Where(s => s.AllEdges().Any(e => e.Piece == piece.Id)).ToList())
        {
            // a centre seam joins each edge to its own mirror image: one seam per part, not one seam of all parts
            if (seam.IsSelfSeam() && Map(seam.EdgeA).Count() > 1)
            {
                var parts = Map(seam.EdgeA).ToList();
                seam.EdgeA = seam.EdgeB = parts[0];
                foreach (var part in parts.Skip(1))
                {
                    var extra = Serialization.CloneObject(seam);
                    extra.Id = Guid.NewGuid().ToString("N")[..8];
                    extra.EdgeA = extra.EdgeB = part;
                    p.Seams.Insert(p.Seams.IndexOf(seam) + 1, extra);
                    foreach (var step in p.Instructions.Where(s => s.Seams.Contains(seam.Id))) step.Seams.Add(extra.Id);
                }
            }
            else if (!seam.SetEdges(Side(seam.SideA()), Side(seam.SideB()))) RemoveSeam(p, seam);
        }

        foreach (var fig in p.Instructions.SelectMany(s => s.Figures))
        {
            foreach (var st in fig.Stitches.Where(s => s.PieceId == piece.Id).ToList())
            {
                var to = Map(st.Edge).ToList();
                if (to.Count == 0)
                {
                    fig.Stitches.Remove(st);
                    continue;
                }
                st.Edge = to[0];
                foreach (var e in to.Skip(1))
                    fig.Stitches.Add(new FigureStitch { PieceId = st.PieceId, Edge = e, Offset = st.Offset, Style = st.Style });
            }
            foreach (var fp in fig.Pieces)
            {
                if (fp.PieceId == piece.Id && fp.AlignTo != null)
                {
                    if (Map(fp.Edge).Any()) fp.Edge = Map(fp.Edge).First();
                    else fp.AlignTo = null;
                }
                var parts = fp.AlignTo?.Split(':');
                if (parts is [var pid, var es] && pid == piece.Id && int.TryParse(es, out var ae))
                    fp.AlignTo = Map(ae).Any() ? $"{pid}:{Map(ae).First()}" : null;
            }
        }
    }

    /// <summary>
    /// A seam whose two sides are the same several edges (the whole crotch in one seam) means that each edge is sewn to its mirror
    /// image: it becomes one seam per edge. Returns the seams it consists of now.
    /// </summary>
    public static List<Seam> SplitMirrorSeam(Project p, Seam seam)
    {
        var edges = seam.SideA().Distinct().ToList();
        if (edges.Count < 2 || !edges.ToHashSet().SetEquals(seam.SideB())) return [seam];
        var (result, name) = (new List<Seam> { seam }, seam.Name);
        seam.SetEdges([edges[0]], [edges[0]]);
        foreach (var edge in edges.Skip(1))
        {
            var extra = Serialization.CloneObject(seam);
            extra.Id = Guid.NewGuid().ToString("N")[..8];
            extra.SetEdges([edge], [edge]);
            p.Seams.Insert(p.Seams.IndexOf(result[^1]) + 1, extra);
            foreach (var step in p.Instructions.Where(s => s.Seams.Contains(seam.Id))) step.Seams.Add(extra.Id);
            result.Add(extra);
        }
        // front and back get a name each, so that the seams can be told apart
        if (result.Select(x => x.PieceA).Distinct().Count() > 1)
            foreach (var s in result) s.Name = $"{name} – {p.FindPiece(s.PieceA)?.Name}";
        return result;
    }

    public static void RemoveSeam(Project p, Seam seam)
    {
        p.Seams.Remove(seam);
        foreach (var step in p.Instructions) step.Seams.Remove(seam.Id);
    }
}
