using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>One piece copy placed on the fabric (cm, origin at the top-left corner of the fabric).</summary>
public sealed record PlacedPiece(EvaluatedPiece Piece, int Copy, Vec2 Offset, bool Mirrored, bool Unfolded, Rect Box)
{
    /// <summary>Cut outline(s) in fabric coordinates (two mirrored halves for pieces cut on the fold).</summary>
    public List<List<Vec2>> Outlines()
    {
        var src = Piece.CutLine;
        var b = Rect.FromPoints(src);
        var shift = Unfolded ? b.Width : 0;
        var main = src.Select(p => new Vec2(Offset.X + shift + (Mirrored ? b.Right - p.X : p.X - b.X), Offset.Y + p.Y - b.Y)).ToList();
        var result = new List<List<Vec2>> { main };
        if (Unfolded) result.Add(src.Select(p => new Vec2(Offset.X + (b.Right - p.X), Offset.Y + p.Y - b.Y)).ToList());
        return result;
    }
}

public sealed record MaterialLayout(Material Material, double FabricWidth, double Length, IReadOnlyList<PlacedPiece> Pieces)
{
    /// <summary>Fabric length to buy, rounded up to 10 cm.</summary>
    public double BuyLength => Math.Ceiling(Length / 10) * 10;
}

/// <summary>
/// Greedy shelf layout of all cut pieces (every copy) on the fabric width – a quick "marker" used to estimate how much
/// fabric to buy and printed as a cutting plan.
/// </summary>
public static class CuttingLayout
{
    public const double Gap = 1.0;
    public const double Selvedge = 1.5;

    public static List<MaterialLayout> Compute(EvaluatedProject project)
    {
        var result = new List<MaterialLayout>();
        foreach (var material in project.Source.Materials)
        {
            var pieces = project.Pieces.Where(p => p.Source.MaterialId == material.Id && p.CutLine.Count >= 3).ToList();
            if (pieces.Count == 0) continue;
            var width = material.Width > 20 ? material.Width : 150;
            var usable = width - 2 * Selvedge;
            var items = new List<(EvaluatedPiece Piece, int Copy, bool Mirror, bool Unfold, double W, double H)>();
            foreach (var p in pieces)
            {
                var b = Rect.FromPoints(p.CutLine);
                var unfold = p.Source.CutOnFold;
                var w = unfold ? b.Width * 2 : b.Width;
                var copies = Math.Max(1, p.Source.CutCount);
                for (var c = 0; c < copies; c++)
                    items.Add((p, c, p.Source.MirroredPair && c % 2 == 1, unfold, w, b.Height));
            }
            // tallest first, then widest
            items.Sort((a, b) => b.H != a.H ? b.H.CompareTo(a.H) : b.W.CompareTo(a.W));
            var placed = new List<PlacedPiece>();
            double x = Selvedge, y = Gap, shelfH = 0, length = 0;
            foreach (var it in items)
            {
                var w = Math.Min(it.W, usable);
                if (x > Selvedge && x + w > width - Selvedge)
                {
                    x = Selvedge;
                    y += shelfH + Gap;
                    shelfH = 0;
                }
                var box = new Rect(x, y, it.W, it.H);
                placed.Add(new PlacedPiece(it.Piece, it.Copy, new Vec2(x, y), it.Mirror, it.Unfold, box));
                x += it.W + Gap;
                shelfH = Math.Max(shelfH, it.H);
                length = Math.Max(length, y + it.H + Gap);
            }
            result.Add(new MaterialLayout(material, width, length, placed));
        }
        return result;
    }
}

/// <summary>A shopping list: fabrics (from the cutting layout), notions, threads.</summary>
public sealed record BillOfMaterials(
    IReadOnlyList<(Material Material, double AreaM2, double LengthCm)> Fabrics,
    IReadOnlyList<(string Type, string Name, string Color, string Finish, double Size, int Quantity)> Notions,
    IReadOnlyList<string> ThreadColors)
{
    public static BillOfMaterials Compute(EvaluatedProject project)
    {
        var areas = project.FabricAreaByMaterial();
        var fabrics = CuttingLayout.Compute(project)
            .Select(l => (l.Material, areas.GetValueOrDefault(l.Material.Id) / 10000, l.BuyLength))
            .ToList();
        var notions = project.Source.Accessories
            .GroupBy(a => (a.Type, a.Name, a.Color, a.Finish, a.Size))
            .Select(g => (g.Key.Type, g.Key.Name, g.Key.Color, g.Key.Finish, g.Key.Size, g.Sum(a => Math.Max(1, a.Count))))
            .ToList();
        var threads = new[] { project.Source.ThreadColor }
            .Concat(project.Source.Seams.Select(s => s.ThreadColor))
            .Concat(project.Source.Embroideries.SelectMany(e => e.Strokes.Select(s => s.Color)))
            .Where(c => !string.IsNullOrEmpty(c))
            .Select(c => c.ToUpperInvariant())
            .Distinct()
            .ToList();
        return new BillOfMaterials(fabrics, notions, threads);
    }
}
