using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Drape;

/// <summary>
/// Initial placement for sewn objects (bags, pouches, pillows, toys, blankets): no mannequin. The pieces start as a
/// flat stack standing on the floor, the way they lie on the table before sewing: a piece cut twice (or on the fold)
/// gives a front copy and a back copy right behind it, so that their outlines match; other pieces stand next to them.
/// The cloth simulation then sews the project's seams, fills the shape and lets it settle on the floor.
/// </summary>
public static class ObjectLayout
{
    /// <summary>Half the distance between the front and the back copy at the start (cm).</summary>
    public const double Gap = 1.2;
    /// <summary>Height of the lowest point above the floor at the start (cm).</summary>
    public const double Lift = 1.0;

    public static bool IsShown(Piece p) => !p.Placement.Hidden && p.Placement.Region is not ("flat" or "strap");

    public static List<PieceInstance> BuildInstances(Project project, EvaluatedProject ev, IReadOnlyCollection<string>? onlyPieces = null)
    {
        var pieces = ev.Pieces.Where(p => p.IsValid && IsShown(p.Source)).ToList();
        if (onlyPieces is { Count: > 0 }) pieces = pieces.Where(p => onlyPieces.Contains(p.Source.Id)).ToList();
        var result = new List<PieceInstance>();
        if (pieces.Count == 0) return result;

        // pieces sewn to nothing (a blanket, a placemat, a loose lining) lie flat on the floor in front of the rest
        var sewn = project.Seams.SelectMany(s => s.AllEdges().Select(e => e.Piece)).ToHashSet();
        var loose = pieces.Where(p => !sewn.Contains(p.Source.Id) && !p.Source.CutOnFold).ToList();
        pieces = pieces.Except(loose).ToList();
        var flatX = 0.0;
        foreach (var piece in loose)
        {
            var b = piece.Bounds;
            var cx = b.X + b.Width / 2;
            var cy = b.Y + b.Height / 2;
            var x0 = flatX;
            var material = project.FindMaterial(piece.Source.MaterialId);
            (Vec3, Vec3)? Map(double u, double v) => (new Vec3(x0 + u - cx, 0.4, v - cy + (pieces.Count > 0 ? 40 : 0)), new Vec3(0, 1, 0));
            result.Add(new PieceInstance { Piece = piece, Side = 1, Primary = true, Region = "flat-lying", Map = Map, Material = material, Index = result.Count });
            flatX += b.Width + 6;
        }
        if (pieces.Count == 0) return result;

        // the biggest piece stands in the middle, the others to its right
        var ordered = pieces.OrderByDescending(p => p.Bounds.Width * p.Bounds.Height).ToList();
        var main = ordered[0].Bounds;
        var x = main.Width / 2 + 6;
        foreach (var piece in ordered)
        {
            var b = piece.Bounds;
            double centerX;
            var raise = 0.0;
            if (piece == ordered[0]) centerX = 0;
            else if (BesideSeam(project, ordered[0], piece) is { } shift)
            {
                // sewn along an outer edge of the main piece (a cuff, a gusset): start right at that edge
                centerX = shift.X + b.X + b.Width / 2 - (main.X + main.Width / 2);
                raise = main.Bottom - (shift.Y + b.Bottom);
            }
            else
            {
                centerX = x + b.Width / 2;
                x += b.Width + 6;
            }
            var twoSided = piece.Source.CutCount >= 2 || piece.Source.CutOnFold || piece.Source.MirroredPair;
            var sides = twoSided ? new[] { 1, -1 } : [1];
            var material = project.FindMaterial(piece.Source.MaterialId);
            var first = true;
            foreach (var side in sides)
            {
                var cx = b.X + b.Width / 2;
                var bottom = b.Bottom;
                var z = twoSided ? side * Gap : 0;
                var normal = new Vec3(0, 0, side);
                (Vec3, Vec3)? Map(double u, double v) => (new Vec3(centerX + u - cx, Lift + raise + bottom - v, z), normal);
                result.Add(new PieceInstance
                {
                    Piece = piece, Side = side, Primary = first, Region = "object", Map = Map, Material = material, Index = result.Count,
                });
                first = false;
            }
        }
        return result;
    }

    /// <summary>
    /// Translation (in the flat coordinates of the main piece) that lays the sewn edge of a piece on the edge of the main
    /// piece, or null when they are not sewn or the piece would then cover the main piece (a pocket, a flap).
    /// </summary>
    private static Vec2? BesideSeam(Project project, EvaluatedPiece main, EvaluatedPiece piece)
    {
        foreach (var s in project.Seams)
        {
            var (edge, mainEdge) = s.PieceA == piece.Source.Id && s.PieceB == main.Source.Id ? (s.EdgeA, s.EdgeB)
                : s.PieceB == piece.Source.Id && s.PieceA == main.Source.Id ? (s.EdgeB, s.EdgeA) : (-1, -1);
            if (edge < 0 || edge >= piece.Edges.Count || mainEdge < 0 || mainEdge >= main.Edges.Count) continue;
            var pe = piece.Edges[edge].Points;
            var me = main.Edges[mainEdge].Points;
            var shift = (me[0] + me[^1]) / 2 - (pe[0] + pe[^1]) / 2;
            var dir = me[^1] - me[0];
            var mid = (me[0] + me[^1]) / 2;
            Vec2 Centre(EvaluatedPiece p) => new(p.Bounds.X + p.Bounds.Width / 2, p.Bounds.Y + p.Bounds.Height / 2);
            // the two pieces must lie on opposite sides of the seam
            if (Vec2.Cross(dir, Centre(main) - mid) * Vec2.Cross(dir, Centre(piece) + shift - mid) < 0) return shift;
        }
        return null;
    }
}
