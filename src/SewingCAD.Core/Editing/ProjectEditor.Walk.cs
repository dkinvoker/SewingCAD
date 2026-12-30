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
    /// a share of the first edge, and both notches lie at it: they meet in every size. A notch that is there already is used. Where two
    /// pieces of one side meet, their corner is the mark; round a whole garment the band is also marked for the other half.
    /// Returns the two points.
    /// </summary>
    public static (string OnA, string OnB) AddSeamNotches(Project p, string seamIdOrName, double at, bool fromOtherEnd = false, bool turned = false)
    {
        var seam = GetSeam(p, seamIdOrName);
        var (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, fromOtherEnd, turned);
        if (walk == null) throw new EditException(problem!);
        var least = Math.Min(walk.LengthA, walk.Eased ? walk.LengthA : walk.LengthB);
        var place = walk.Partner(at);
        if (!(at > 0.3) || at > least - 0.3 || !walk.Spread && !(place > 0.3 && place < walk.LengthB - 0.3))
            throw new EditException(CoreText.F("A notch must lie at least 0.3 cm from both ends of the seam ({0:0.0} cm)", least));
        if (walk.PiecesB.Count > 1 || walk.Joints.Count > 0) return NotchAlongPieces(p, walk, place);

        var (a, b) = (walk.Spot(true, at), walk.Spot(false, place));
        var (pieceA, pieceB) = (walk.A.Source, walk.B.Source);
        // edges that start together share the distance; otherwise, and when ease is spread, each keeps its own proportion
        var together = !walk.Eased && Math.Abs(a.Distance - b.Distance) < 0.005;
        var onA = Existing(walk.NotchesA, at) ?? NotchAt(p, pieceA, a.Edge, Share(p, a, pieceA), a.FromEnd);
        var onB = Existing(walk.NotchesB, place) ?? NotchAt(p, pieceB, b.Edge, Share(p, together ? a : b, pieceB), b.FromEnd);
        return (onA, onB);
    }

    private static string? Existing(IReadOnlyList<WalkNotch> notches, double place) => notches.Where(n => Math.Abs(n.At - place) < 0.1).Select(n => n.Name).FirstOrDefault();

    private static string LengthIn(Project p, Piece owner, Segment edge, Piece target) => $"{(owner == target ? "" : ReadableName(p, owner) + ".")}{edge.From}.len";

    private static string Share(Project p, WalkSpot spot, Piece target) =>
        $"{LengthIn(p, spot.Piece.Source, spot.Edge, target)}*{(spot.Distance / spot.Length).ToString("0.#####", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// A notch on a piece of the second side at its share of the edge, and on the first side as far from the start as the edges in between are
    /// long: front and back grow differently, and the notches still meet.
    /// </summary>
    private static (string OnA, string OnB) NotchAlongPieces(Project p, SeamWalk walk, double place)
    {
        var joint = walk.JointNear(place);
        place = joint?.At ?? place;
        var spot = walk.Spot(false, place);
        var onB = joint?.Corner ?? Existing(walk.NotchesB, place) ?? NotchAt(p, spot.Piece.Source, spot.Edge, Share(p, spot, spot.Piece.Source), spot.FromEnd);
        var onA = Mark(place);
        // the notch is on both halves of the garment
        if (walk.Twin(place) is { } twin && Math.Abs(twin - place) > 0.3 && twin > 0.3 && twin < walk.LengthB - 0.3) Mark(twin);
        return (onA, onB);

        string Mark(double there)
        {
            var at = walk.OnFirst(there);
            if (Existing(walk.NotchesA, at) is { } old) return old;
            var (still, spots) = (walk.Spot(true, at), walk.Spot(false, there));
            var target = still.Piece.Source;
            var along = Sum([.. spots.Before.Select(e => Sewn(e, target)), Share(p, spots, target)], spots.Passed.Select(d => Width(spots.Piece.Source, d, target)));
            if (walk.Spread) along = $"({along})/({Sum(walk.Edges(false).Select(e => Sewn(e, target)), [])})*({Sum(walk.Edges(true).Select(e => Sewn(e, target)), [])})";
            else if (walk.HasOverlap && Math.Abs(walk.OnFirst(0)) > 0.001)
                along = $"({walk.Seam.Ease})*{(walk.OnFirst(0) / walk.Ease).ToString("0.###", CultureInfo.InvariantCulture)} + {along}";
            // counted on the edge itself: without the edges before it, with the darts on the way open
            along = Sum([along, .. still.Passed.Select(d => Width(target, d, target))], still.Before.Select(e => Sewn(e, target)));
            return NotchAt(p, target, still.Edge, along, still.FromEnd);
        }

        static string Sum(IEnumerable<string> plus, IEnumerable<string> minus) => string.Join(" + ", plus) + string.Concat(minus.Select(m => $" - ({m})"));
        string Sewn((EvaluatedPiece Piece, int Edge) e, Piece target) =>
            Sum([LengthIn(p, e.Piece.Source, e.Piece.Source.Outline[e.Edge], target)], Darts.Find(e.Piece).Where(d => d.Edge == e.Edge).Select(d => Width(e.Piece.Source, d, target)));
        string Width(Piece owner, Dart d, Piece target)
        {
            var of = owner == target ? "" : ReadableName(p, owner) + ".";
            return $"hypot({of}{d.LegA}.x - {of}{d.LegB}.x; {of}{d.LegA}.y - {of}{d.LegB}.y)";
        }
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
