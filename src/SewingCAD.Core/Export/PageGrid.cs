using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>
/// Arranging drawings on a grid of printer sheets: the parts (one per piece) are nested by their outlines so that they
/// need as few sheets as possible, and <see cref="HasInk"/> tells which sheets have anything on them.
/// </summary>
public static class PageGrid
{
    private const double Cell = 0.5;
    private const int Step = 2; // positions tried, in cells

    /// <summary>
    /// Places the parts on sheets with a usable area of <paramref name="sheetW"/> × <paramref name="sheetH"/> cm, keeping
    /// <paramref name="gap"/> cm between them. Parts may be turned by 90° (the grain line is drawn on each piece, so their
    /// direction on the paper does not matter). Returns one drawing; sheet (0, 0) starts at its origin.
    /// </summary>
    public static Drawing Arrange(IReadOnlyList<Drawing> parts, double sheetW, double sheetH, double gap)
    {
        var variants = parts.Select(p => new[] { new Variant(p, gap / 2), new Variant(Turn(p), gap / 2) }).ToArray();
        var widest = variants.Length == 0 ? sheetW : variants.Max(v => Math.Min(v[0].Box.Width, v[1].Box.Width)) + gap;
        var minColumns = Math.Max(1, (int)Math.Ceiling(widest / sheetW));
        var indices = Enumerable.Range(0, parts.Count).ToArray();
        var orders = new[]
        {
            indices.OrderByDescending(i => variants[i][0].Box.Width * variants[i][0].Box.Height).ToArray(),
            indices.OrderByDescending(i => Math.Max(variants[i][0].Box.Width, variants[i][0].Box.Height)).ToArray(),
            indices.OrderByDescending(i => Math.Min(variants[i][0].Box.Width, variants[i][0].Box.Height)).ToArray(),
            indices.OrderByDescending(i => variants[i][0].Box.Width + variants[i][0].Box.Height).ToArray(),
        };

        var best = Best((from columns in Enumerable.Range(minColumns, 5) from order in orders select (order, columns)).ToList())!.Value;
        // then change the best order a little, as long as that helps (always the same way: the same pattern gives the same sheets)
        var random = new Random(1);
        for (var round = 0; round < 12 && parts.Count > 2; round++)
        {
            var tries = Enumerable.Range(0, 8).Select(_ =>
            {
                var order = best.Order.ToList();
                var from = random.Next(order.Count);
                var part = order[from];
                order.RemoveAt(from);
                order.Insert(random.Next(from + 1), part);
                return (order.ToArray(), Math.Max(minColumns, best.Columns + random.Next(-1, 2)));
            }).ToList();
            if (Best(tries) is { } better && Fewer(better, best)) best = better;
        }

        var placed = new List<List<Primitive>>();
        for (var i = 0; i < parts.Count; i++)
        {
            var (v, offset) = best.Places[i];
            placed.Add(variants[i][v].Drawing.Items.Select(item => Move(item, offset)).ToList());
        }
        KeepLabelsWhole(placed, sheetW, sheetH);
        var drawing = new Drawing();
        foreach (var items in placed) drawing.Items.AddRange(items);
        drawing.Bounds = drawing.ComputeBounds();
        return drawing;

        Packing? Best(List<(int[] Order, int Columns)> tries)
        {
            var results = new Packing[tries.Count];
            Parallel.For(0, tries.Count, i => results[i] = Pack(variants, tries[i].Order, tries[i].Columns, sheetW, sheetH));
            Packing? first = null;
            foreach (var r in results)
                if (first is not { } b || Fewer(r, b)) first = r;
            return first;
        }
    }

    private static bool Fewer(Packing a, Packing b) => a.Sheets < b.Sheets || a.Sheets == b.Sheets && a.Extent < b.Extent - 0.1;

    private readonly record struct Packing(int Sheets, double Extent, (int Variant, Vec2 Offset)[] Places, int[] Order, int Columns);

    /// <summary>
    /// A label that runs over the edge of a sheet is moved, within its piece, onto one sheet: the name can then be read before
    /// the sheets are joined.
    /// </summary>
    private static void KeepLabelsWhole(List<List<Primitive>> parts, double sheetW, double sheetH)
    {
        // a label must not need a sheet of its own
        var lines = new Drawing();
        lines.Items.AddRange(parts.SelectMany(p => p).Where(i => i is not TextPrimitive { IsLabel: true }));
        foreach (var part in parts)
        {
            var label = part.OfType<TextPrimitive>().Where(t => t.IsLabel).ToList();
            if (label.Count == 0) continue;
            var box = Rect.FromPoints(label.SelectMany(TextBox));
            bool OnOneSheet(Rect r) => (int)(r.X / sheetW) == (int)(r.Right / sheetW) && (int)(r.Y / sheetH) == (int)(r.Bottom / sheetH);
            if (OnOneSheet(box) || box.Width > sheetW - 0.4 || box.Height > sheetH - 0.4) continue;

            var drawn = part.OfType<PolylinePrimitive>().ToList();
            var outlines = drawn.Where(l => l.Closed && Polygon.Contains(l.Points, box.Center)).ToList();
            if (outlines.Count == 0) continue;
            var area = Rect.FromPoints(outlines[0].Points);
            var free = new List<(double Far, Vec2 By)>();
            for (var row = Math.Max(0, (int)(area.Y / sheetH)); row * sheetH < area.Bottom; row++)
            for (var column = Math.Max(0, (int)(area.X / sheetW)); column * sheetW < area.Right; column++)
            {
                var sheet = new Rect(column * sheetW, row * sheetH, sheetW, sheetH);
                if (!HasInk(lines, sheet)) continue;
                foreach (var x in Steps(sheet.X + 0.2, sheet.Right - 0.2 - box.Width, box.X))
                foreach (var y in Steps(sheet.Y + 0.2, sheet.Bottom - 0.2 - box.Height, box.Y))
                    free.Add((Math.Abs(x - box.X) + Math.Abs(y - box.Y), new Vec2(x - box.X, y - box.Y)));
            }
            foreach (var (_, by) in free.OrderBy(f => f.Far))
            {
                var r = new Rect(box.X + by.X, box.Y + by.Y, box.Width, box.Height);
                if (!outlines.All(l => Polygon.Contains(l.Points, r.Center)) || drawn.Any(l => Crosses(l, r.Inflate(0.15)))) continue;
                for (var i = 0; i < part.Count; i++)
                    if (part[i] is TextPrimitive { IsLabel: true } t) part[i] = Move(t, by);
                break;
            }
        }

        // from the place nearest to where it is now, every centimetre
        static IEnumerable<double> Steps(double from, double to, double now)
        {
            var start = Math.Clamp(now, from, to);
            yield return start;
            for (var x = start - 1; x >= from; x--) yield return x;
            for (var x = start + 1; x <= to; x++) yield return x;
        }
    }

    private static bool Crosses(PolylinePrimitive line, Rect r)
    {
        for (var i = 1; i < line.Points.Count; i++)
            if (Touches(line.Points[i - 1], line.Points[i], r)) return true;
        return line.Closed && line.Points.Count > 2 && Touches(line.Points[^1], line.Points[0], r);
    }

    private static Packing Pack(Variant[][] variants, int[] order, int columns, double sheetW, double sheetH)
    {
        var cells = (int)Math.Floor(columns * sheetW / Cell);
        var grid = new CuttingLayout.FabricGrid(cells);
        var used = new SheetSet();
        var places = new (int, Vec2)[variants.Length];
        var bands = new List<(int Row, double Lo, double Hi)>();
        int bottom = 0, right = 0;
        foreach (var index in order)
        {
            // fewest new sheets first, then as high and as far left as possible
            (int New, int Row, int Y, int X, int Variant)? best = null;
            for (var v = 0; v < 2; v++)
            {
                var part = variants[index][v];
                if (part.Mask.Width > cells && !(v == 0 && variants[index][1].Mask.Width > cells)) continue;
                var maxX = Math.Max(0, cells - part.Mask.Width);
                var lastY = bottom + (int)Math.Ceiling(sheetH / Cell) + Step;
                for (var y = 0; y <= lastY; y += Step)
                {
                    var top = y * Cell + part.Pad;
                    var row = (int)((top + part.Box.Height - 1e-6) / sheetH);
                    // needs no new sheet already: nothing lower down can be better
                    if (best is { New: 0 } found && row > found.Row) break;
                    part.Bands(top, sheetH, bands);
                    for (var x = 0; x <= maxX; x += Step)
                    {
                        var fresh = Variant.Sheets(x * Cell + part.Pad, bands, sheetW, used, add: false);
                        if (best is { } b && (fresh, row, y + part.Mask.Height, x).CompareTo((b.New, b.Row, b.Y + variants[index][b.Variant].Mask.Height, b.X)) >= 0) continue;
                        if (grid.Fits(part.Mask, x, y)) best = (fresh, row, y, x, v);
                    }
                }
            }
            var (_, _, by, bx, bv) = best!.Value;
            var chosen = variants[index][bv];
            grid.Add(chosen.Mask, bx, by);
            var corner = new Vec2(bx * Cell + chosen.Pad, by * Cell + chosen.Pad);
            chosen.Bands(corner.Y, sheetH, bands);
            Variant.Sheets(corner.X, bands, sheetW, used, add: true);
            places[index] = (bv, corner - new Vec2(chosen.Box.X, chosen.Box.Y));
            bottom = Math.Max(bottom, by + chosen.Mask.Height);
            right = Math.Max(right, bx + chosen.Mask.Width);
        }
        return new Packing(Printed(variants, places, sheetW, sheetH), (double)bottom * right * Cell * Cell, places, order, columns);
    }

    /// <summary>One orientation of a part: its raster for nesting and, per raster row, how far it reaches.</summary>
    private sealed class Variant
    {
        public Drawing Drawing { get; }
        public Rect Box { get; }
        public CuttingLayout.Mask Mask { get; }
        /// <summary>Distance from the corner of the raster to the corner of <see cref="Box"/>.</summary>
        public double Pad { get; }
        private readonly double[] _lo, _hi; // per row of Cell height inside the box, relative to Box.X

        public Variant(Drawing drawing, double grow)
        {
            Drawing = drawing;
            var outlines = new List<List<Vec2>>();
            foreach (var item in drawing.Items)
                outlines.Add(item switch
                {
                    PolylinePrimitive p => p.Points,
                    TextPrimitive t => TextBox(t),
                    CirclePrimitive c => [c.Center - new Vec2(c.Radius, c.Radius), c.Center + new Vec2(c.Radius, c.Radius)],
                    _ => [],
                });
            Box = Rect.FromPoints(outlines.SelectMany(o => o));
            Mask = CuttingLayout.Mask.Of(outlines, grow);
            Pad = Box.X - Mask.OriginX;
            var rows = Math.Max(1, (int)Math.Ceiling(Box.Height / Cell));
            _lo = Enumerable.Repeat(double.MaxValue, rows).ToArray();
            _hi = Enumerable.Repeat(double.MinValue, rows).ToArray();
            foreach (var o in outlines)
                for (var k = 0; k < o.Count; k++)
                {
                    Vec2 a = o[k], b = o[(k + 1) % o.Count];
                    var first = Math.Clamp((int)((Math.Min(a.Y, b.Y) - Box.Y) / Cell), 0, rows - 1);
                    var last = Math.Clamp((int)((Math.Max(a.Y, b.Y) - Box.Y) / Cell), 0, rows - 1);
                    for (var r = first; r <= last; r++)
                    {
                        var (x0, x1) = (a.X, b.X);
                        if (Math.Abs(b.Y - a.Y) > 1e-9)
                        {
                            x0 = a.X + (b.X - a.X) * Math.Clamp((Box.Y + r * Cell - a.Y) / (b.Y - a.Y), 0, 1);
                            x1 = a.X + (b.X - a.X) * Math.Clamp((Box.Y + (r + 1) * Cell - a.Y) / (b.Y - a.Y), 0, 1);
                        }
                        _lo[r] = Math.Min(_lo[r], Math.Min(x0, x1) - Box.X);
                        _hi[r] = Math.Max(_hi[r], Math.Max(x0, x1) - Box.X);
                    }
                }
        }

        /// <summary>How far the part reaches to the left and right (from the corner of its box) in each row of sheets, with its corner at y.</summary>
        public void Bands(double y, double sheetH, List<(int Row, double Lo, double Hi)> bands)
        {
            bands.Clear();
            for (var row = (int)(y / sheetH); row * sheetH < y + Box.Height - 1e-6; row++)
            {
                var first = Math.Max(0, (int)((row * sheetH - y) / Cell));
                var last = Math.Min(_lo.Length - 1, (int)(((row + 1) * sheetH - y) / Cell));
                double lo = double.MaxValue, hi = double.MinValue;
                for (var r = first; r <= last; r++)
                {
                    lo = Math.Min(lo, _lo[r]);
                    hi = Math.Max(hi, _hi[r]);
                }
                if (lo <= hi) bands.Add((row, lo, hi));
            }
        }

        /// <summary>Number of sheets not in <paramref name="used"/> that a part with these bands covers with its corner at x.</summary>
        public static int Sheets(double x, List<(int Row, double Lo, double Hi)> bands, double sheetW, SheetSet used, bool add)
        {
            var count = 0;
            foreach (var (row, lo, hi) in bands)
                for (var column = (int)((x + lo) / sheetW); column * sheetW < x + hi - 1e-6; column++)
                {
                    if (used.Contains(row, column)) continue;
                    count++;
                    if (add) used.Add(row, column);
                }
            return count;
        }
    }

    private sealed class SheetSet
    {
        private readonly List<List<bool>> _rows = [];
        public int Count { get; private set; }

        public bool Contains(int row, int column) => row < _rows.Count && column < _rows[row].Count && _rows[row][column];

        public void Add(int row, int column)
        {
            if (Contains(row, column)) return;
            while (_rows.Count <= row) _rows.Add([]);
            while (_rows[row].Count <= column) _rows[row].Add(false);
            _rows[row][column] = true;
            Count++;
        }
    }

    /// <summary>The sheets that have anything on them; the middle of a large piece may be left out (labels are moved off it later).</summary>
    private static int Printed(Variant[][] variants, (int Variant, Vec2 Offset)[] places, double sheetW, double sheetH)
    {
        var sheets = new SheetSet();
        void Add(Vec2 p) => sheets.Add(Math.Max(0, (int)(p.Y / sheetH)), Math.Max(0, (int)(p.X / sheetW)));
        for (var i = 0; i < places.Length; i++)
        {
            var (v, by) = places[i];
            foreach (var item in variants[i][v].Drawing.Items)
            {
                var points = item switch { PolylinePrimitive l => l.Points, TextPrimitive { IsLabel: false } t => TextBox(t), _ => [] };
                var closed = item is PolylinePrimitive { Closed: true } or TextPrimitive;
                for (var k = 0; k < points.Count - (closed ? 0 : 1); k++)
                {
                    Vec2 a = points[k] + by, b = points[(k + 1) % points.Count] + by;
                    var steps = (int)(Vec2.Distance(a, b) / Cell);
                    Add(a);
                    for (var j = 1; j <= steps; j++) Add(Vec2.Lerp(a, b, j / (steps + 1.0)));
                    if (k == points.Count - 2) Add(b);
                }
            }
        }
        return sheets.Count;
    }

    /// <summary>
    /// The part turned a quarter, to the side that keeps its name readable (from the left or from the bottom); a single
    /// line of text that would still end up upside down is turned round in its place.
    /// </summary>
    private static Drawing Turn(Drawing d)
    {
        var name = d.Items.OfType<TextPrimitive>().MaxBy(t => t.Size);
        var turn = name is { Rotation: < -45 } ? 90.0 : -90.0;
        Vec2 R(Vec2 p) => turn > 0 ? new(-p.Y, p.X) : new(p.Y, -p.X);
        var turned = new Drawing();
        foreach (var item in d.Items)
            turned.Items.Add(item switch
            {
                PolylinePrimitive p => p with { Points = p.Points.Select(R).ToList() },
                TextPrimitive t => Readable(t with { At = R(t.At), Rotation = t.Rotation + turn }),
                CirclePrimitive c => c with { Center = R(c.Center) },
                _ => item,
            });
        return turned;
    }

    private static TextPrimitive Readable(TextPrimitive t)
    {
        var rotation = Math.IEEERemainder(t.Rotation, 360);
        if (rotation is > -100 and < 100) return t with { Rotation = rotation };
        var (sin, cos) = Math.SinCos(rotation * Math.PI / 180);
        var up = new Vec2(sin, -cos);
        var anchor = t.Anchor switch { TextAnchor.Start => TextAnchor.End, TextAnchor.End => TextAnchor.Start, _ => t.Anchor };
        return t with { At = t.At + up * (t.Size * 0.55), Rotation = Math.IEEERemainder(rotation + 180, 360), Anchor = anchor };
    }

    public static Primitive Move(Primitive item, Vec2 by) => item switch
    {
        PolylinePrimitive p => p with { Points = p.Points.Select(q => q + by).ToList() },
        TextPrimitive t => t with { At = t.At + by },
        CirclePrimitive c => c with { Center = c.Center + by },
        _ => item,
    };

    /// <summary>The corners of the room a text takes when printed.</summary>
    public static List<Vec2> TextBox(TextPrimitive t)
    {
        var pt = Math.Max(3, t.Size * PrintExporter.PtPerCm);
        var size = pt / PrintExporter.PtPerCm;
        var w = PdfText.MeasureWidth(t.Text, pt) / PrintExporter.PtPerCm;
        var x0 = t.Anchor switch { TextAnchor.Middle => -w / 2, TextAnchor.End => -w, _ => 0 };
        var (sin, cos) = Math.SinCos(t.Rotation * Math.PI / 180);
        Vec2 At(double x, double y) => t.At + new Vec2(x * cos - y * sin, x * sin + y * cos);
        return [At(x0, -size * 0.8), At(x0 + w, -size * 0.8), At(x0 + w, size * 0.25), At(x0, size * 0.25)];
    }

    /// <summary>True when anything of the drawing (a line, a circle or a text) reaches into the area.</summary>
    public static bool HasInk(Drawing drawing, Rect area)
    {
        foreach (var item in drawing.Items)
        {
            switch (item)
            {
                case PolylinePrimitive p:
                {
                    // half the line width counts too
                    var a = area.Inflate(p.WidthMm / 20);
                    for (var i = 1; i < p.Points.Count; i++)
                        if (Touches(p.Points[i - 1], p.Points[i], a)) return true;
                    if (p.Closed && p.Points.Count > 2 && Touches(p.Points[^1], p.Points[0], a)) return true;
                    break;
                }
                case CirclePrimitive c:
                    if (Overlap(area, new Rect(c.Center.X - c.Radius, c.Center.Y - c.Radius, 2 * c.Radius, 2 * c.Radius))) return true;
                    break;
                case TextPrimitive t:
                    if (Overlap(area, Rect.FromPoints(TextBox(t)))) return true;
                    break;
            }
        }
        return false;
    }

    private static bool Overlap(Rect a, Rect b) => a.X <= b.Right && b.X <= a.Right && a.Y <= b.Bottom && b.Y <= a.Bottom;

    /// <summary>Segment against rectangle (Liang–Barsky).</summary>
    private static bool Touches(Vec2 a, Vec2 b, Rect r)
    {
        double t0 = 0, t1 = 1;
        var d = b - a;
        ReadOnlySpan<(double P, double Q)> sides = [(-d.X, a.X - r.X), (d.X, r.Right - a.X), (-d.Y, a.Y - r.Y), (d.Y, r.Bottom - a.Y)];
        foreach (var (p, q) in sides)
        {
            if (Math.Abs(p) < 1e-12)
            {
                if (q < 0) return false;
                continue;
            }
            var t = q / p;
            if (p < 0) t0 = Math.Max(t0, t);
            else t1 = Math.Min(t1, t);
            if (t0 > t1) return false;
        }
        return true;
    }
}
