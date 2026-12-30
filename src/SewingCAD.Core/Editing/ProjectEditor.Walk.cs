using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Matching notches on both sides of a seam.</summary>
public static partial class ProjectEditor
{
    /// <summary>
    /// Marks the places that touch <paramref name="at"/> cm from the start of the walk with a notch on both pieces. The distance is
    /// a share of the first edge, and both notches lie at it: they meet in every size. A notch that is there already is used.
    /// Returns the two points.
    /// </summary>
    public static (string OnA, string OnB) AddSeamNotches(Project p, string seamIdOrName, double at, bool fromOtherEnd = false, bool turned = false)
    {
        var seam = GetSeam(p, seamIdOrName);
        var (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, fromOtherEnd, turned);
        if (walk == null) throw new EditException(problem!);
        var least = Math.Min(walk.LengthA, walk.Eased ? walk.LengthA : walk.LengthB);
        if (!(at > 0.3) || at > least - 0.3)
            throw new EditException(CoreText.F("A notch must lie at least 0.3 cm from both ends of the seam ({0:0.0} cm)", least));

        var (a, b) = (walk.Spot(true, at), walk.Spot(false, at));
        var (pieceA, pieceB) = (walk.A.Source, walk.B.Source);
        static string N(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        string Share(Piece owner, Segment edge, double distance, double length, Piece target) =>
            $"{(owner == target ? "" : ReadableName(p, owner) + ".")}{edge.From}.len*{N(distance / length)}";
        // edges that start together share the distance; otherwise, and when ease is spread, each keeps its own proportion
        var together = !walk.Eased && Math.Abs(a.Distance - b.Distance) < 0.005;
        var onA = Existing(walk.NotchesA, at) ?? NotchAt(p, pieceA, a.Edge, Share(pieceA, a.Edge, a.Distance, a.Length, pieceA), a.FromEnd);
        var onB = Existing(walk.NotchesB, walk.Partner(at)) ?? NotchAt(p, pieceB, b.Edge,
            together ? Share(pieceA, a.Edge, a.Distance, a.Length, pieceB) : Share(pieceB, b.Edge, b.Distance, b.Length, pieceB), b.FromEnd);
        return (onA, onB);

        static string? Existing(IReadOnlyList<WalkNotch> notches, double place) => notches.Where(n => Math.Abs(n.At - place) < 0.1).Select(n => n.Name).FirstOrDefault();
    }

    /// <summary>A notch at a distance (formula) along an edge, on the curve in every size.</summary>
    private static string NotchAt(Project p, Piece piece, Segment edge, string distance, bool fromEnd)
    {
        RequireRoom(p, piece, edge, distance, 0.05);
        var cut = CutEdge(piece, edge, piece, distance, fromEnd, "N");
        foreach (var handle in cut.Near.Handles().Concat(cut.Rest.Handles())) HideUnusedPoint(p, piece, handle);
        piece.FindPoint(cut.Point)!.IsConstruction = true;
        piece.Notches.Add(cut.Point);
        return cut.Point;
    }
}
