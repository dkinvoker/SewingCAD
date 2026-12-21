using SewingCAD.Core.Evaluation;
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
            if (piece == ordered[0]) centerX = 0;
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
                (Vec3, Vec3)? Map(double u, double v) => (new Vec3(centerX + u - cx, Lift + bottom - v, z), normal);
                result.Add(new PieceInstance
                {
                    Piece = piece, Side = side, Primary = first, Region = "object", Map = Map, Material = material, Index = result.Count,
                });
                first = false;
            }
        }
        return result;
    }
}
