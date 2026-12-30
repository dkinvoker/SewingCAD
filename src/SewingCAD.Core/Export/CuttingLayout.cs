using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>
/// One piece copy placed on the fabric (cm, origin at the top-left corner of the fabric). <see cref="Box"/> is the
/// bounding box of the placed outline; <see cref="Rotated"/> turns the piece by 180° inside that box (the grain stays
/// parallel to the selvedge).
/// </summary>
public sealed record PlacedPiece(EvaluatedPiece Piece, int Copy, Vec2 Offset, bool Mirrored, bool Unfolded, Rect Box, bool Rotated = false)
{
    /// <summary>How many pieces this place cuts: 2 through both layers of folded fabric.</summary>
    public int Yields { get; init; } = 1;
    /// <summary>Lies with its fold edge on a fold of the fabric.</summary>
    public bool OnFabricFold { get; init; }
    /// <summary>Lies in the right half of a fabric folded with both selvedges to the middle; its fold is at half the width.</summary>
    public bool AtRightFold { get; init; }

    private WholePiece? _whole;

    /// <summary>The piece as it is cut, opened when it is drawn on the fold.</summary>
    public WholePiece Whole => _whole ??= WholePiece.Of(Piece, Unfolded);

    /// <summary>Turns a place of the <see cref="Whole"/> piece into fabric coordinates.</summary>
    public Vec2 Place(Vec2 p)
    {
        var b = Whole.Bounds;
        var x = Mirrored ? b.Right - p.X : p.X - b.X;
        var y = p.Y - b.Y;
        return Rotated ? new Vec2(Offset.X + b.Width - x, Offset.Y + b.Height - y) : new Vec2(Offset.X + x, Offset.Y + y);
    }

    /// <summary>Cut outline(s) in fabric coordinates.</summary>
    public List<List<Vec2>> Outlines() => Whole.Cut.Select(o => o.Select(Place).ToList()).ToList();

    /// <summary>Middle of the piece (for its label): the centre of the box, moved inside the outline when needed.</summary>
    public Vec2 LabelPoint
    {
        get
        {
            var c = new Vec2(Box.X + Box.Width / 2, Box.Y + Box.Height / 2);
            var outlines = Outlines();
            if (outlines.Any(o => Polygon.Contains(o, c))) return c;
            var sum = outlines[0].Aggregate(new Vec2(0, 0), (a, p) => a + p);
            return sum / outlines[0].Count;
        }
    }
}

public sealed record MaterialLayout(Material Material, double FabricWidth, double Length, IReadOnlyList<PlacedPiece> Pieces)
{
    /// <summary>Fabric length to buy: enough to be left with <see cref="Length"/> after it shrinks, rounded up to 10 cm.</summary>
    public double BuyLength => Math.Ceiling(Length / (1 - Math.Clamp(Material.Shrinkage, 0, MaxShrinkage) / 100) / 10) * 10;

    public const double MaxShrinkage = 20;

    /// <summary>The fabric starts folded lengthwise and lies at half its width: x = 0 is a fold.</summary>
    public bool Folded { get; init; }
    /// <summary>
    /// Both selvedges are folded in and meet at this place (cm from the left fold), so that there is a second fold at half the
    /// width. Null: folded once, the selvedges lie together opposite the fold.
    /// </summary>
    public double? SelvedgesMeetAt { get; init; }
    /// <summary>The same pieces cut from the fabric opened flat, when that takes less fabric to buy; null when it does not.</summary>
    public double? FlatBuyLength => Flat?.Value is { } flat && flat < BuyLength - 0.1 ? flat : null;
    /// <summary>Worked out only when somebody asks: it takes as long as the layout itself.</summary>
    internal Lazy<double>? Flat { get; init; }
    /// <summary>Length of the folded part; past it the fabric is opened to one layer.</summary>
    public double FoldedLength { get; init; }
    /// <summary>Width of the fabric as it lies on the table at length <paramref name="y"/>.</summary>
    public double WidthAt(double y) => Folded && y < FoldedLength - 1e-6 ? FabricWidth / 2 : FabricWidth;

    /// <summary>The name written on a piece of the plan: "×2" where two layers are cut at once.</summary>
    public static string Name(PlacedPiece p, bool pl) =>
        p.Piece.Source.Name + (p.Yields > 1 ? " ×" + p.Yields : "") + (p.Mirrored && !p.OnFabricFold && p.Yields == 1 ? pl ? " (lustro)" : " (mirror)" : "");

    /// <summary>Share of the used fabric (width × length) covered by pieces, 0–1.</summary>
    public double Efficiency =>
        Length <= 0 ? 0 : Pieces.Sum(p => p.Outlines().Sum(o => Math.Abs(Polygon.Area(o))) * Math.Max(p.Yields, p.OnFabricFold ? 2 : 1)) / (FabricWidth * Length);
}

/// <summary>
/// Cutting layout ("marker") of all cut pieces (every copy) on the fabric width, used to estimate how much fabric to
/// buy and printed as a cutting plan. The pieces are nested by their real outlines, not their bounding boxes: each
/// outline is rasterised on a 0.5 cm grid (grown by half the gap on every side) and placed at the lowest free spot,
/// trying it as drawn and turned by 180° (not for napped fabrics, whose pile must run one way).
/// </summary>
public static class CuttingLayout
{
    public const double Gap = 1.0;
    public const double Selvedge = 1.5;
    private const double Cell = 0.5;

    /// <param name="allowFold">Lay materials marked <see cref="Material.CutFolded"/> folded; false for a single layer (projector).</param>
    public static List<MaterialLayout> Compute(EvaluatedProject project, bool allowFold = true)
    {
        var result = new List<MaterialLayout>();
        foreach (var material in project.Source.Materials)
        {
            var pieces = project.Pieces.Where(p => p.Source.MaterialId == material.Id && p.CutLine.Count >= 3).ToList();
            if (pieces.Count == 0) continue;
            var width = material.Width > 20 ? material.Width : 150;
            var allowRotation = material.Fabric is not (FabricTypes.Corduroy or FabricTypes.Fleece);
            if (allowFold && material.CutFolded)
            {
                result.Add(Folded(material, width, pieces, allowRotation));
                continue;
            }
            result.Add(Opened(material, width, pieces, allowRotation));
        }
        return result;
    }

    private static MaterialLayout Opened(Material material, double width, List<EvaluatedPiece> pieces, bool allowRotation)
    {
        var items = new List<(EvaluatedPiece Piece, int Copy, bool Mirror, bool Unfold, double Area)>();
        foreach (var p in pieces)
        {
            var b = Rect.FromPoints(p.CutLine);
            var copies = Math.Max(1, p.Source.CutCount);
            for (var c = 0; c < copies; c++)
                items.Add((p, c, p.Source.MirroredPair && c % 2 == 1, p.Source.CutOnFold, b.Width * b.Height * (p.Source.CutOnFold ? 2 : 1)));
        }
        var (placed, length) = Best(items, [width], width, allowRotation, Selvedge - Gap / 2);
        return new MaterialLayout(material, width, length, placed);
    }

    /// <summary>Folded once or with both selvedges to the middle: what needs less fabric, unless the material says which.</summary>
    private static MaterialLayout Folded(Material material, double width, List<EvaluatedPiece> pieces, bool allowRotation)
    {
        var ways = new List<double[]>();
        if (material.FoldLayout != FoldLayouts.Middle) ways.Add([width / 2]);
        if (material.FoldLayout != FoldLayouts.Half) ways.Add([width / 4, width / 4]);
        // the simpler way when both take the same; a way in which nothing fits on a fold is no way to fold the fabric
        var best = ways.Select(lanes => Folded(material, width, pieces, allowRotation, lanes)).OrderBy(l => l.FoldedLength == 0).ThenBy(l => l.BuyLength).First();
        return best with { Flat = new Lazy<double>(() => Opened(material, width, pieces, allowRotation).BuyLength) };
    }

    /// <summary>
    /// The folded part first (pieces on the fold and pairs, two layers at once), then what is left over is cut from the
    /// fabric opened to one layer. A piece wider than the folded fabric is cut from the single layer too.
    /// </summary>
    /// <param name="lanes">Distance from each fold to the selvedge in front of it: one fold or two.</param>
    private static MaterialLayout Folded(Material material, double width, List<EvaluatedPiece> pieces, bool allowRotation, double[] lanes)
    {
        var widest = lanes.Max();
        var folded = new List<(EvaluatedPiece Piece, int Copy, bool Mirror, bool Unfold, double Area)>();
        var foldRight = new List<bool?>(); // per folded item: on the fold (side of the fold edge) or a pair (null)
        var single = new List<(EvaluatedPiece Piece, int Copy, bool Mirror, bool Unfold, double Area)>();
        foreach (var p in pieces)
        {
            var b = Rect.FromPoints(p.CutLine);
            var copies = Math.Max(1, p.Source.CutCount);
            var fits = b.Width <= widest - Selvedge;
            var fold = p.Edges.FirstOrDefault(e => e.Source.IsFold && e.Points.Count > 1);
            var straight = fold != null && Math.Abs(fold.Points[0].X - fold.Points[^1].X) < 0.05;
            if (p.Source.CutOnFold && fits && straight)
            {
                var right = fold!.Points[0].X > b.Center.X;
                for (var c = 0; c < copies; c++)
                {
                    folded.Add((p, c, false, false, b.Width * b.Height));
                    foldRight.Add(right);
                }
                continue;
            }
            var pairs = !p.Source.CutOnFold && fits ? copies / 2 : 0;
            for (var c = 0; c < pairs; c++)
            {
                folded.Add((p, 2 * c, false, false, b.Width * b.Height));
                foldRight.Add(null);
            }
            for (var c = 2 * pairs; c < copies; c++)
                single.Add((p, c, p.Source.MirroredPair && c % 2 == 1, p.Source.CutOnFold, b.Width * b.Height * (p.Source.CutOnFold ? 2 : 1)));
        }
        var placed = new List<PlacedPiece>();
        double foldedLength = 0, length = 0;
        if (folded.Count > 0)
        {
            var (inFold, l) = Best(folded, lanes, width, allowRotation, -Gap / 2, foldRight);
            placed.AddRange(inFold);
            foldedLength = length = l;
        }
        if (single.Count > 0)
        {
            var (flat, l) = Best(single, [width], width, allowRotation, Selvedge - Gap / 2);
            placed.AddRange(flat.Select(p => p with { Offset = p.Offset + new Vec2(0, foldedLength), Box = new Rect(p.Box.X, p.Box.Y + foldedLength, p.Box.Width, p.Box.Height) }));
            length = foldedLength + l;
        }
        return new MaterialLayout(material, width, length, placed)
        {
            Folded = true, FoldedLength = foldedLength, SelvedgesMeetAt = lanes.Length > 1 ? lanes[0] : null,
        };
    }

    /// <summary>Several greedy orders (biggest, tallest, widest first); the shortest marker wins.</summary>
    private static (List<PlacedPiece> Placed, double Length) Best(List<(EvaluatedPiece Piece, int Copy, bool Mirror, bool Unfold, double Area)> items,
        double[] lanes, double width, bool allowRotation, double left, List<bool?>? foldRight = null)
    {
            var masks = new Dictionary<(int, bool), (PlacedPiece Probe, Mask Mask)>();
            (PlacedPiece Probe, Mask Mask) MaskFor(int index, bool rotated)
            {
                if (!masks.TryGetValue((index, rotated), out var m))
                {
                    var it = items[index];
                    // a piece on the fold keeps its fold edge on the left: mirrored, or turned by 180° (which swaps the sides)
                    var side = foldRight?[index];
                    var mirror = side is { } right ? right != rotated : it.Mirror;
                    var probe = new PlacedPiece(it.Piece, it.Copy, new Vec2(0, 0), mirror, it.Unfold, default, rotated)
                    {
                        Yields = foldRight != null && side == null ? 2 : 1,
                        OnFabricFold = side != null,
                    };
                    masks[(index, rotated)] = m = (probe, Mask.Of(probe.Outlines(), Gap / 2));
                }
                return m;
            }
            var orders = new List<int[]>
            {
                Enumerable.Range(0, items.Count).OrderByDescending(i => items[i].Area).ToArray(),
                Enumerable.Range(0, items.Count).OrderByDescending(i => MaskFor(i, false).Mask.Height).ThenByDescending(i => items[i].Area).ToArray(),
                Enumerable.Range(0, items.Count).OrderByDescending(i => MaskFor(i, false).Mask.Width).ThenByDescending(i => items[i].Area).ToArray(),
            };
            List<PlacedPiece>? placed = null;
            double length = double.MaxValue;
            foreach (var order in orders)
            {
                // pieces on the fold have only the fold to lie on, so they go first
                var fold = foldRight == null ? order : order.OrderBy(i => foldRight[i] == null).ToArray();
                var (p, l) = Pack(fold, lanes, foldRight != null, width, allowRotation, MaskFor, left);
                if (l < length - 1e-6) (placed, length) = (p, l);
            }
            // What sticks out at the end of the shortest marker goes in earlier, as long as that makes it shorter. Without this a smaller
            // size can need more fabric than the next one, only because its pieces happened to be laid in a worse order.
            for (var pass = 0; pass < items.Count; pass++)
            {
                var bottom = length - Gap - 1e-6;
                int Index(PlacedPiece p) => items.FindIndex(it => it.Piece == p.Piece && it.Copy == p.Copy);
                var order = placed!.Where(p => p.Box.Bottom >= bottom).Concat(placed!.Where(p => p.Box.Bottom < bottom)).Select(Index).ToArray();
                if (foldRight != null) order = order.OrderBy(i => foldRight[i] == null).ToArray();
                var (p, l) = Pack(order, lanes, foldRight != null, width, allowRotation, MaskFor, left);
                if (l >= length - 1e-6) break;
                (placed, length) = (p, l);
            }
            return (placed!.OrderBy(p => p.Box.Y).ThenBy(p => p.Box.X).ToList(), length);
    }

    /// <summary>
    /// Every lane is packed from its fold (or selvedge) at the left; the lane of a second fold is turned over at the end, which puts
    /// its fold at the right.
    /// </summary>
    private static (List<PlacedPiece> Placed, double Length) Pack(int[] order, double[] lanes, bool folded, double width, bool allowRotation,
        Func<int, bool, (PlacedPiece Probe, Mask Mask)> maskFor, double left)
    {
        var fabric = lanes.Select(lane => new FabricGrid((int)Math.Floor((lane - (folded ? 1 : 2) * Selvedge + Gap) / Cell))).ToList();
        var placed = new List<PlacedPiece>();
        double length = 0;
        foreach (var index in order)
        {
            (PlacedPiece Piece, int Lane, int X, int Y, Mask Mask)? best = null;
            for (var lane = 0; lane < lanes.Length; lane++)
                foreach (var rotated in allowRotation ? new[] { false, true } : [false])
                {
                    var (probe, mask) = maskFor(index, rotated);
                    var bounds = Rect.FromPoints(probe.Outlines().SelectMany(o => o));
                    if (lanes.Length > 1 && bounds.Width > lanes[lane] - Selvedge) continue;
                    var (x, y) = fabric[lane].Find(mask, probe.OnFabricFold);
                    // lowest bottom edge wins, then the leftmost spot
                    if (best is { } b0 && (y + mask.Height > b0.Y + b0.Mask.Height || (y + mask.Height == b0.Y + b0.Mask.Height && x >= b0.X))) continue;
                    var offset = new Vec2(left + x * Cell - mask.OriginX, Gap / 2 + y * Cell - mask.OriginY);
                    best = (probe with { Offset = offset, Box = new Rect(offset.X + bounds.X, offset.Y + bounds.Y, bounds.Width, bounds.Height) }, lane, x, y, mask);
                }
            var (pp, bl, bx, by, bm) = best!.Value;
            fabric[bl].Add(bm, bx, by);
            placed.Add(bl == 0 ? pp : TurnedOver(pp, width / 2));
            length = Math.Max(length, pp.Box.Bottom + Gap);
        }
        return (placed, length);
    }

    /// <summary>The place seen in a mirror: what lay at the left fold lies at the fold at <paramref name="right"/>.</summary>
    private static PlacedPiece TurnedOver(PlacedPiece p, double right) => p with
    {
        Mirrored = !p.Mirrored,
        AtRightFold = true,
        Offset = new Vec2(right - p.Offset.X - p.Whole.Bounds.Width, p.Offset.Y),
        Box = new Rect(right - p.Box.Right, p.Box.Y, p.Box.Width, p.Box.Height),
    };

    /// <summary>Raster of one outline: per grid row the occupied cells as a bit set.</summary>
    internal sealed class Mask
    {
        public required ulong[][] Rows;
        public int Width;
        public int Height => Rows.Length;
        /// <summary>Position (cm, in outline coordinates) of the mask's top-left cell corner.</summary>
        public double OriginX, OriginY;

        public static Mask Of(List<List<Vec2>> outlines, double grow)
        {
            var b = Rect.FromPoints(outlines.SelectMany(o => o));
            var ox = b.X - grow;
            var oy = b.Y - grow;
            var w = (int)Math.Ceiling((b.Width + 2 * grow) / Cell) + 1;
            var h = (int)Math.Ceiling((b.Height + 2 * grow) / Cell) + 1;
            var words = (w + 63) / 64;
            var rows = new ulong[h][];
            for (var r = 0; r < h; r++)
            {
                rows[r] = new ulong[words];
                // a cell is taken when the outline (grown by `grow`) touches it anywhere in the band of this row
                var y0 = oy + r * Cell;
                var y1 = y0 + Cell;
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var o in outlines)
                {
                    for (var k = 0; k < o.Count; k++)
                    {
                        var a = o[k];
                        var c = o[(k + 1) % o.Count];
                        // part of the edge inside the band [y0 - grow, y1 + grow]
                        var ya = y0 - grow;
                        var yb = y1 + grow;
                        if (Math.Max(a.Y, c.Y) < ya || Math.Min(a.Y, c.Y) > yb) continue;
                        double xa, xc;
                        if (Math.Abs(c.Y - a.Y) < 1e-9) { xa = a.X; xc = c.X; }
                        else
                        {
                            var t0 = Math.Clamp((ya - a.Y) / (c.Y - a.Y), 0, 1);
                            var t1 = Math.Clamp((yb - a.Y) / (c.Y - a.Y), 0, 1);
                            xa = a.X + (c.X - a.X) * t0;
                            xc = a.X + (c.X - a.X) * t1;
                        }
                        lo = Math.Min(lo, Math.Min(xa, xc));
                        hi = Math.Max(hi, Math.Max(xa, xc));
                    }
                }
                if (lo > hi) continue;
                // fill between the outermost edge crossings of the band (pieces are drawn as one solid shape)
                var c0 = Math.Max(0, (int)Math.Floor((lo - grow - ox) / Cell));
                var c1 = Math.Min(w - 1, (int)Math.Floor((hi + grow - ox) / Cell));
                for (var cc = c0; cc <= c1; cc++) rows[r][cc >> 6] |= 1UL << (cc & 63);
            }
            return new Mask { Rows = rows, Width = w, OriginX = ox, OriginY = oy };
        }
    }

    /// <summary>The fabric as rows of occupied cells, growing in length as pieces are added.</summary>
    internal sealed class FabricGrid(int columns)
    {
        private readonly List<ulong[]> _rows = [];
        private readonly int _words = (columns + 63) / 64 + 8; // slack for pieces wider than the fabric

        private ulong[] Row(int y)
        {
            while (_rows.Count <= y) _rows.Add(new ulong[_words]);
            return _rows[y];
        }

        public (int X, int Y) Find(Mask m, bool leftOnly = false)
        {
            var maxX = leftOnly ? 0 : Math.Max(0, columns - m.Width);
            for (var y = 0; ; y++)
            {
                if (y >= _rows.Count) return (0, y); // empty fabric below everything placed so far
                for (var x = 0; x <= maxX; x++)
                    if (Fits(m, x, y)) return (x, y);
            }
        }

        public bool Fits(Mask m, int x, int y)
        {
            for (var r = 0; r < m.Height; r++)
            {
                var fy = y + r;
                if (fy >= _rows.Count) return true;
                var row = _rows[fy];
                var mr = m.Rows[r];
                if (Overlaps(row, mr, x)) return false;
            }
            return true;
        }

        private static bool Overlaps(ulong[] row, ulong[] mask, int shift)
        {
            var ws = shift >> 6;
            var bs = shift & 63;
            for (var i = 0; i < mask.Length; i++)
            {
                var v = mask[i];
                if (v == 0) continue;
                if ((row[ws + i] & (v << bs)) != 0) return true;
                if (bs != 0 && (row[ws + i + 1] & (v >> (64 - bs))) != 0) return true;
            }
            return false;
        }

        public void Add(Mask m, int x, int y)
        {
            var ws = x >> 6;
            var bs = x & 63;
            for (var r = 0; r < m.Height; r++)
            {
                var row = Row(y + r);
                var mr = m.Rows[r];
                for (var i = 0; i < mr.Length; i++)
                {
                    var v = mr[i];
                    if (v == 0) continue;
                    row[ws + i] |= v << bs;
                    if (bs != 0) row[ws + i + 1] |= v >> (64 - bs);
                }
            }
        }
    }
}

/// <summary>
/// A shopping list: fabrics (from the cutting layout), notions, threads. The size of a zip is its length as it is sold
/// (<see cref="ShopZipLength"/>), not the width of its teeth; the size of an elastic is the length to cut. Whatever is cut to length also
/// has its width and the length of one piece (null when it has no end, so nothing tells its length).
/// </summary>
public sealed partial record BillOfMaterials(
    IReadOnlyList<(Material Material, double AreaM2, double LengthCm)> Fabrics,
    IReadOnlyList<(string Type, string Name, string Color, string Finish, double Size, int Quantity, double Width, double? Length)> Notions,
    IReadOnlyList<string> ThreadColors)
{
    /// <summary>What goes under embroidery and is torn off afterwards, and what is washed out.</summary>
    public const string TearAway = "tear-away", WaterSoluble = "water-soluble";

    /// <summary>Stabilisers the instructions ask for: a piece for each embroidered part, 3 cm larger all round for the hoop.</summary>
    public IReadOnlyList<(string Kind, double Width, double Height, int Quantity)> Stabilisers { get; init; } = [];

    [GeneratedRegex(@"flizelin\w* zrywaln|zrywaln\w* flizelin|(zerwij|oderwij) flizelin|tear-away|tear away the stabili[sz]er", RegexOptions.IgnoreCase)]
    private static partial Regex TearAwayWords();

    [GeneratedRegex(@"(flizelin|foli)\w* rozpuszczaln|rozpuszczaln\w* (flizelin|foli)|(water-soluble|wash-away) (stabili[sz]er|film)", RegexOptions.IgnoreCase)]
    private static partial Regex WaterSolubleWords();

    private static List<(string, double, double, int)> FindStabilisers(Project p)
    {
        const double hoop = 3;
        var text = string.Join("\n", p.Instructions.SelectMany(s => new[] { s.Title, s.Body }).Append(p.Description).Select(t => Spaces().Replace(t ?? "", " ")));
        var kinds = new[] { (Kind: TearAway, Words: TearAwayWords()), (Kind: WaterSoluble, Words: WaterSolubleWords()) }.Where(k => k.Words.IsMatch(text)).ToList();
        if (kinds.Count == 0) return [];
        var sizes = p.Embroideries.Where(e => p.FindPiece(e.PieceId) != null).GroupBy(e => e.PieceId).Select(g =>
        {
            var strokes = g.SelectMany(e => e.Strokes).Where(s => s.Points.Count > 1).ToList();
            double Extent(int axis) => strokes.SelectMany(s => s.Points.Where((_, i) => i % 2 == axis)).DefaultIfEmpty().ToList() is var c ? Math.Ceiling(c.Max() - c.Min() + 2 * hoop) : 0;
            return (Width: Extent(0), Height: Extent(1));
        }).Where(s => s.Width > 2 * hoop || s.Height > 2 * hoop).ToList();
        return kinds.SelectMany(k => sizes.GroupBy(s => s).Select(g => (k.Kind, g.Key.Width, g.Key.Height, g.Count()))).ToList();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static BillOfMaterials Compute(EvaluatedProject project)
    {
        var areas = project.FabricAreaByMaterial();
        var fabrics = CuttingLayout.Compute(project)
            .Select(l => (l.Material, areas.GetValueOrDefault(l.Material.Id) / 10000, l.BuyLength))
            .ToList();
        var notions = project.Source.Accessories
            .Select(a => (Notion: a, Cut: AccessoryTypes.IsCutToLength(a.Type) ? CutLength(project, a) : null))
            .Where(x => x.Cut != 0) // made of the fabric
            .GroupBy(x => (x.Notion.Type, x.Notion.Name, x.Notion.Color, x.Notion.Finish, Size: x.Notion.Type == AccessoryTypes.Zipper && Length(project, x.Notion) is { } length ? ShopZipLength(length)
                : x.Notion.Type == AccessoryTypes.Elastic && x.Cut is { } cut ? cut : x.Notion.Size, Width: x.Notion.Size, x.Cut))
            .Select(g => (g.Key.Type, g.Key.Name, g.Key.Color, g.Key.Finish, g.Key.Size, g.Sum(x => Math.Max(1, x.Notion.Count) * Math.Max(1, x.Notion.Sets)), g.Key.Width, g.Key.Cut))
            .ToList();
        var threads = new[] { project.Source.ThreadColor }
            .Concat(project.Source.Seams.Select(s => s.ThreadColor))
            .Concat(project.Source.Embroideries.SelectMany(e => e.Strokes.Select(s => s.Color)))
            .Where(c => !string.IsNullOrEmpty(c))
            .Select(c => c.ToUpperInvariant())
            .Distinct()
            .ToList();
        return new BillOfMaterials(fabrics, notions, threads) { Stabilisers = FindStabilisers(project.Source) };
    }

    private static readonly double[] ZipLengths = [10, 12, 14, 15, 16, 18, 20, 22, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 100];

    /// <summary>
    /// The zip to buy for an opening: the next length in the shops, since a zip is easily shortened but never made longer. One that
    /// is half a centimetre shorter than the opening still does.
    /// </summary>
    public static double ShopZipLength(double opening) =>
        ZipLengths.FirstOrDefault(l => l >= opening - 0.5, Math.Ceiling(opening / 10) * 10);

    /// <summary>
    /// How big a notion is, in words: "1.1 cm", "55 cm long", "0.8 cm wide, 140 cm long", with the sum of several pieces. A width is
    /// never taken for a length. The width of a tape is left out when its name says it ("Elastic 3 cm").
    /// </summary>
    public static string SizeText(string type, string name, double size, int quantity, double width, double? length, bool pl)
    {
        string N(double v) => BookletExporter.Number(v, pl);
        if (type == AccessoryTypes.Zipper && size >= ZipLengths[0]) return pl ? $"długość {N(size)} cm" : $"{N(size)} cm long";
        if (!AccessoryTypes.IsCutToLength(type)) return $"{N(size)} cm";
        var wide = pl ? $"szerokość {N(width)} cm" : $"{N(width)} cm wide";
        if (length is not { } l) return wide;
        var cut = quantity > 1 ? pl ? $"po {N(l)} cm (razem {N(l * quantity)} cm)" : $"{N(l)} cm each ({N(l * quantity)} cm in all)"
            : pl ? $"długość {N(l)} cm" : $"{N(l)} cm long";
        return WidthInName().IsMatch(name) ? cut : $"{wide}, {cut}";
    }

    [GeneratedRegex(@"\d\s*(mm|cm)\b")]
    private static partial Regex WidthInName();

    /// <summary>The length of one piece to cut, in whole cm: as given, or from the start to the end; 0 when nothing is bought, null when nothing tells.</summary>
    private static double? CutLength(EvaluatedProject project, Accessory a)
    {
        double Whole(double v) => a.Type == AccessoryTypes.Elastic ? Math.Round(v) : Math.Ceiling(v - 0.05);
        if (string.IsNullOrWhiteSpace(a.CutLength)) return Length(project, a) is { } drawn ? Whole(drawn) : null;
        try
        {
            var given = ProjectEvaluator.EvaluateFormula(project.Source, a.CutLength, project.Source.FindPiece(a.PieceId), project.Overrides);
            return double.IsFinite(given) ? Math.Max(0, Whole(given)) : null;
        }
        catch (Expressions.ExpressionException)
        {
            return null; // the pattern check names the mistake
        }
    }

    /// <summary>Distance from the start to the end of a notion on its piece in the evaluated size; null without an end.</summary>
    private static double? Length(EvaluatedProject project, Accessory a)
    {
        if (a.X2 == null || a.Y2 == null || project.Source.FindPiece(a.PieceId) is not { } piece) return null;
        try
        {
            double At(string formula) => ProjectEvaluator.EvaluateFormula(project.Source, formula, piece, project.Overrides);
            var length = Vec2.Distance(new Vec2(At(a.X), At(a.Y)), new Vec2(At(a.X2), At(a.Y2)));
            return length > 1 && double.IsFinite(length) ? length : null;
        }
        catch (Expressions.ExpressionException)
        {
            return null; // the pattern check names the mistake
        }
    }
}
