using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>Size and language of a rendered figure.</summary>
public sealed class FigureStyle
{
    /// <summary>Intended printed width (cm). Text and line widths are sized for this.</summary>
    public double PaperWidthCm { get; set; } = 15;
    /// <summary>Maximum printed height (cm); tall diagrams are scaled down to fit.</summary>
    public double MaxPaperHeightCm { get; set; } = 10;
    public string Language { get; set; } = "pl";
    /// <summary>Draw the right side / wrong side legend under diagrams.</summary>
    public bool Legend { get; set; } = true;
    /// <summary>Draw every notion on the pieces of a diagram, not only the zips from the step on that sews them in.</summary>
    public bool Notions { get; set; }
}

/// <summary>
/// Draws instruction figures in the style of sewing books: pattern pieces with the right side of the fabric shaded
/// and the wrong side white, stitching lines, pins, arrows, schematic seam cross-sections and machine setting cards.
/// The result is a vector <see cref="Drawing"/> (shown by the app, embedded in the booklet PDF).
/// </summary>
public static partial class FigureRenderer
{
    private const string Ink = "#1F2430";
    private const string StitchInk = "#B4232A";
    private const string Muted = "#6B7280";
    private const string WrongSide = "#FFFFFF";

    public static Drawing Render(EvaluatedProject ev, StepFigure figure, FigureStyle? style = null)
    {
        style ??= new FigureStyle();
        var d = figure.Kind switch
        {
            FigureKinds.Section => SectionRenderer.Render(ev.Source, SectionOf(figure), style),
            FigureKinds.Machine => MachineCard(figure.Machine ?? new MachineSettings(), style),
            FigureKinds.Cutting => Cutting(ev, figure.MaterialId, style),
            FigureKinds.Diagram => Diagram(ev, figure, style),
            _ => Placeholder(style),
        };
        if (d.Bounds.Width <= 0 || d.Bounds.Height <= 0) d.Bounds = d.ComputeBounds().Inflate(0.5);
        return d;
    }

    /// <summary>
    /// The section to draw. A single-fold hem captioned as a blind one is shown as a blind hem: before that section existed there
    /// was no other way to draw it, and twin-needle stitching contradicts the caption.
    /// </summary>
    private static string SectionOf(StepFigure figure)
    {
        bool Caption(string text) => figure.Caption.Contains(text, StringComparison.OrdinalIgnoreCase);
        return figure.Section == SectionTypes.SingleFoldHem && (Caption("kryty") || Caption("blind")) ? SectionTypes.BlindHem
            : figure.Section ?? SectionTypes.PlainSeamOpen;
    }

    private static string T(FigureStyle s, string en, string pl) => s.Language == "pl" ? pl : en;

    private static Drawing Placeholder(FigureStyle style)
    {
        var d = new Drawing { PaperScale = 1 };
        d.Line([new(0, 0), new(style.PaperWidthCm, 0), new(style.PaperWidthCm, 3), new(0, 3)], true, "#D1D5DB", 0.3, [2, 1]);
        d.Bounds = new Rect(0, 0, style.PaperWidthCm, 3);
        return d;
    }

    // ================================================================== affine helper

    private readonly record struct Xf(double A, double B, double C, double D, double Tx, double Ty)
    {
        public static Xf Identity => new(1, 0, 0, 1, 0, 0);
        public Vec2 Apply(Vec2 p) => new(A * p.X + B * p.Y + Tx, C * p.X + D * p.Y + Ty);
        public Vec2 ApplyDir(Vec2 v) => new(A * v.X + B * v.Y, C * v.X + D * v.Y);
        public bool Mirrors => A * D - B * C < 0;

        /// <summary>this ∘ other (apply other first).</summary>
        public Xf Then(Xf after) => new(
            after.A * A + after.B * C, after.A * B + after.B * D,
            after.C * A + after.D * C, after.C * B + after.D * D,
            after.A * Tx + after.B * Ty + after.Tx, after.C * Tx + after.D * Ty + after.Ty);

        public static Xf Rotate(double deg)
        {
            var r = deg * Math.PI / 180;
            var c = Math.Cos(r);
            var s = Math.Sin(r);
            return new Xf(c, -s, s, c, 0, 0);
        }

        public static Xf MirrorX => new(-1, 0, 0, 1, 0, 0);
        public static Xf Translate(Vec2 t) => new(1, 0, 0, 1, t.X, t.Y);
    }

    // ================================================================== diagrams

    private sealed class Placed
    {
        public required EvaluatedPiece Piece { get; init; }
        public required FigurePiece Spec { get; init; }
        public Xf Xf { get; set; }
        public List<Vec2> Cut { get; set; } = [];
        public string Color { get; set; } = "#DDDDDD";
    }

    private static Drawing Diagram(EvaluatedProject ev, StepFigure fig, FigureStyle style)
    {
        var placed = new List<Placed>();
        foreach (var spec in fig.Pieces)
        {
            var piece = ev.Piece(spec.PieceId);
            if (piece == null || piece.CutLine.Count < 3) continue;
            var material = ev.Source.FindMaterial(piece.Source.MaterialId);
            placed.Add(new Placed { Piece = piece, Spec = spec, Color = material?.Color ?? "#C9D3DE" });
        }
        if (placed.Count == 0) return Placeholder(style);

        // ---- placement: free pieces in rows (row width chosen for a landscape figure), aligned pieces on their target
        var free = placed.Where(x => string.IsNullOrEmpty(x.Spec.AlignTo)).ToList();
        var totalArea = free.Sum(x => Math.Max(1, x.Piece.Bounds.Width * x.Piece.Bounds.Height));
        var rowWidth = Math.Max(free.Count == 0 ? 0 : free.Max(x => Math.Max(x.Piece.Bounds.Width, x.Piece.Bounds.Height)), Math.Sqrt(totalArea * 2.2));
        double cursorX = 0, cursorY = 0, rowH = 0;
        foreach (var pl in placed)
        {
            var baseXf = Xf.Identity;
            if (pl.Spec.Mirror) baseXf = baseXf.Then(Xf.MirrorX);
            if (Math.Abs(pl.Spec.Rotation) > 1e-9) baseXf = baseXf.Then(Xf.Rotate(pl.Spec.Rotation));

            Xf? aligned = null;
            if (!string.IsNullOrEmpty(pl.Spec.AlignTo) && pl.Spec.Edge >= 0 && pl.Spec.Edge < pl.Piece.Edges.Count)
            {
                var parts = pl.Spec.AlignTo.Split(':');
                var target = placed.FirstOrDefault(x => x != pl && x.Piece.Source.Id == parts[0] && x.Cut.Count > 0);
                if (target != null && parts.Length == 2 && int.TryParse(parts[1], out var te) && te >= 0 && te < target.Piece.Edges.Count)
                    aligned = AlignOnto(pl, target, te);
            }

            if (aligned is { } a) pl.Xf = a;
            else
            {
                var pts = pl.Piece.CutLine.Select(baseXf.Apply).ToList();
                var b = Rect.FromPoints(pts);
                var gap = Math.Max(3, Math.Sqrt(totalArea) * 0.06);
                if (cursorX > 0 && cursorX + gap + b.Width > rowWidth)
                {
                    cursorX = 0;
                    cursorY += rowH + gap + 0.9 / Math.Max(0.05, style.PaperWidthCm / rowWidth);
                    rowH = 0;
                }
                var x = cursorX == 0 ? 0 : cursorX + gap;
                pl.Xf = baseXf.Then(Xf.Translate(new Vec2(x - b.X, cursorY - b.Y)));
                cursorX = x + b.Width;
                rowH = Math.Max(rowH, b.Height);
            }
            if (Math.Abs(pl.Spec.DX) > 1e-9 || Math.Abs(pl.Spec.DY) > 1e-9)
                pl.Xf = pl.Xf.Then(Xf.Translate(new Vec2(pl.Spec.DX, pl.Spec.DY)));
            pl.Cut = pl.Piece.CutLine.Select(pl.Xf.Apply).ToList();
        }

        var bounds = placed.Select(p => Rect.FromPoints(p.Cut)).Aggregate((x, y) => x.Union(y));
        var legendH = style.Legend ? 1.0 : 0;
        var scale = Math.Min(style.PaperWidthCm / Math.Max(bounds.Width, 1),
            (style.MaxPaperHeightCm - legendH) / Math.Max(bounds.Height, 1)); // paper cm per world cm
        scale = Math.Min(scale, 1.0);
        double P(double paperCm) => paperCm / scale; // paper cm → world cm

        var d = new Drawing { PaperScale = scale };

        // ---- pieces
        foreach (var pl in placed)
        {
            var wrong = pl.Spec.Side == "wrong";
            var fill = wrong ? WrongSide : RightSideFill(pl.Color);
            d.Line(pl.Cut, true, Ink, 0.35, null, fill);
            if (wrong)
            {
                // fine diagonal hatching marks the wrong side, like in sewing books
                foreach (var seg in Hatch(pl.Cut, P(0.45)))
                    d.Line(seg, false, "#C7CCD6", 0.12);
                d.Line(pl.Cut, true, Ink, 0.35);
            }
            else
            {
                // a soft inner shade along the edge gives the fabric a little body
                d.Line(pl.Cut, true, ColorUtil.Mix(pl.Color, Ink, 0.15), 0.35);
            }

            if (pl.Spec.Interfacing)
                foreach (var dot in Dots(pl.Cut, P(0.35)))
                    d.Circle(dot, P(0.025), "#9CA3AF", 0.1, "#9CA3AF");

            // fold edges
            foreach (var e in pl.Piece.Edges.Where(e => e.Source.IsFold))
                d.Line(e.Points.Select(pl.Xf.Apply).ToList(), false, Ink, 0.4, [4, 1, 1, 1]);

            // darts, pocket and opening lines; embroidery on the right side
            foreach (var l in pl.Piece.InternalLines)
                d.Line(l.Points.Select(pl.Xf.Apply).ToList(), false, "#4B5563", 0.22, [2, 1.2]);
            if (!wrong) DrawEmbroidery(d, ev.Source, pl);

            // notches
            foreach (var n in pl.Piece.Source.Notches)
            {
                if (PatternRenderer.NotchLine(pl.Piece, n) is var (from, to)) d.Line([pl.Xf.Apply(from), pl.Xf.Apply(to)], false, Ink, 0.35);
            }
        }

        var step = ev.Source.Instructions.FindIndex(s => s.Figures.Contains(fig));
        var zipStep = ZipStep(ev.Source);
        foreach (var a in ev.Source.Accessories.Where(a => style.Notions || a.Type == AccessoryTypes.Zipper && zipStep >= 0 && step >= zipStep))
            if (placed.LastOrDefault(x => x.Piece.Source.Id == a.PieceId) is { } host) DrawNotion(d, ev, host, a, P);

        // ---- stitching lines
        foreach (var st in fig.Stitches)
        {
            var pl = placed.LastOrDefault(x => x.Piece.Source.Id == st.PieceId);
            if (pl == null || st.Edge < 0 || st.Edge >= pl.Piece.Edges.Count) continue;
            var line = StitchLine(pl.Piece, st);
            if (line.Count < 2) continue;
            var world = line.Select(pl.Xf.Apply).ToList();
            DrawStitch(d, world, st.Style, P);
            if (fig.Pins && st.Style is StitchStyles.Seam or StitchStyles.Baste)
                DrawPins(d, pl, st, P);
        }

        // ---- labels (placed where the piece is visible)
        // names of small neighbouring pieces are wider than the pieces: a later one moves below those already written
        var taken = new List<Rect>();
        Vec2 Free(Vec2 at, double size, params string[] lines)
        {
            var width = lines.Max(l => PdfText.MeasureWidth(l, size));
            var area = new Rect(at.X - width / 2, at.Y - size, width, size * 2.4);
            while (taken.FirstOrDefault(t => t.X < area.Right && area.X < t.Right && t.Y < area.Bottom && area.Y < t.Bottom) is { Width: > 0 } hit)
                area = area with { Y = hit.Bottom + size * 0.1 };
            taken.Add(area);
            return new Vec2(at.X, area.Y + size);
        }
        for (var i = 0; i < placed.Count; i++)
        {
            var pl = placed[i];
            var above = placed.Skip(i + 1).Select(x => x.Cut).ToList();
            var at = VisiblePoint(pl.Cut, above, out var visible, out var room);
            var name = pl.Piece.Source.Name;
            var side = pl.Spec.Side == "wrong" ? T(style, "wrong side", "lewa strona") : T(style, "right side", "prawa strona");
            var size = P(0.36);
            // the label must fit inside the visible part of the piece
            var needed = Math.Max(name.Length, side.Length * 0.72 + 2) * size * 0.55 / 2;
            if (room < Math.Max(needed * 0.75, size * 1.3)) visible = false;
            if (visible)
            {
                var dark = pl.Spec.Side != "wrong" && ColorUtil.Luminance(RightSideFill(pl.Color)) < 0.5;
                at = Free(at, size, name);
                d.Text(at, name, size, dark ? "#FFFFFF" : Ink, TextAnchor.Middle);
                d.Text(at + new Vec2(0, size * 1.15), "(" + side + ")", size * 0.72, dark ? "#F3F4F6" : "#4B5563", TextAnchor.Middle);
            }
            else if (!above.Any(a => pl.Cut.Any(q => Polygon.Contains(a, q))))
            {
                // small piece, nothing on top: label centred under it
                var b = Rect.FromPoints(pl.Cut);
                var below = Free(new Vec2(b.Center.X, b.Bottom + size * 1.1), size * 0.85, name);
                d.Text(below, name, size * 0.85, Ink, TextAnchor.Middle);
                d.Text(below + new Vec2(0, size * 0.9), "(" + side + ")", size * 0.65, "#4B5563", TextAnchor.Middle);
            }
            else
            {
                // hidden below another piece: label outside with a leader line
                // hidden below another piece: label above the figure with a short leader to the piece's top corner
                var b = Rect.FromPoints(pl.Cut);
                var corner = pl.Cut.OrderBy(q => q.Y + q.X * 0.2).First();
                var outside = new Vec2(corner.X, b.Y - P(0.9) - P(0.45) * (i % 3));
                d.Line([outside + new Vec2(0, P(0.12)), corner], false, Muted, 0.15, [1, 0.6]);
                var hiddenBelow = above.Any(a => pl.Cut.Count(q => Polygon.Contains(a, q)) > pl.Cut.Count / 2);
                d.Text(outside, name + " (" + side + (hiddenBelow ? T(style, ", underneath)", ", pod spodem)") : ")"), size * 0.8, Ink, TextAnchor.Start);
            }
        }

        // ---- marks
        foreach (var m in fig.Marks) DrawMark(d, placed, m, P, style);

        // ---- legend
        bounds = d.ComputeBounds();
        if (style.Legend)
        {
            var y = bounds.Bottom + P(0.6);
            var x = bounds.X;
            var sw = P(0.5);
            var sh = P(0.32);
            var anyColor = placed.FirstOrDefault(p => p.Spec.Side != "wrong")?.Color ?? placed[0].Color;
            void Swatch(string fill, bool hatch, string text)
            {
                var r = new List<Vec2> { new(x, y - sh), new(x + sw, y - sh), new(x + sw, y), new(x, y) };
                d.Line(r, true, Ink, 0.2, null, fill);
                if (hatch) d.Line([new(x, y), new(x + sw * 0.5, y - sh)], false, "#C7CCD6", 0.12);
                d.Text(new Vec2(x + sw + P(0.15), y - P(0.04)), text, P(0.27), Muted);
                x += sw + P(0.25) + P(0.27) * 0.55 * text.Length + P(0.45);
            }
            if (placed.Any(p => p.Spec.Side != "wrong")) Swatch(RightSideFill(anyColor), false, T(style, "right side", "prawa strona"));
            if (placed.Any(p => p.Spec.Side == "wrong")) Swatch(WrongSide, true, T(style, "wrong side", "lewa strona"));
            if (placed.Any(p => p.Spec.Interfacing)) Swatch("#F3F4F6", false, T(style, "interfacing", "flizelina"));
            if (fig.Stitches.Count > 0)
            {
                d.Line([new(x, y - sh / 2), new(x + sw * 1.4, y - sh / 2)], false, StitchInk, 0.45, [1.6, 0.9]);
                d.Text(new Vec2(x + sw * 1.4 + P(0.15), y - P(0.04)), T(style, "stitching", "linia szycia"), P(0.27), Muted);
            }
        }
        d.Bounds = d.ComputeBounds().Inflate(P(0.3));
        return d;
    }

    /// <summary>The step that sews the zip in: the first one named after it, else the first one after the cutting that tells of it; -1 = none.</summary>
    private static int ZipStep(Project project)
    {
        bool Tells(string text) => ZipWords().IsMatch(text);
        var named = project.Instructions.FindIndex(s => Tells(s.Title));
        return named >= 0 ? named : project.Instructions.FindIndex(s => Tells(s.Body) && s.Figures.All(f => f.Kind != FigureKinds.Cutting));
    }

    [GeneratedRegex(@"\b(zip(s|per|pers)?|zam(ek|ka|kiem|ku|ki|ków))\b", RegexOptions.IgnoreCase)]
    private static partial Regex ZipWords();

    /// <summary>A zip as a band with teeth and a slider, buttons and rivets as dots, trims as a line with a name.</summary>
    private static void DrawNotion(Drawing d, EvaluatedProject ev, Placed pl, Accessory a, Func<double, double> P)
    {
        Vec2 At(Vec2 p) => pl.Xf.Apply(p);
        double Eval(string? formula)
        {
            try { return string.IsNullOrWhiteSpace(formula) ? double.NaN : ProjectEvaluator.EvaluateFormula(ev.Source, formula, pl.Piece.Source, ev.Overrides); }
            catch (Expressions.ExpressionException) { return double.NaN; }
        }
        var from = new Vec2(Eval(a.X), Eval(a.Y));
        var to = new Vec2(Eval(a.X2), Eval(a.Y2));
        if (!double.IsFinite(from.X + from.Y)) return;
        var line = double.IsFinite(to.X + to.Y) && Vec2.Distance(from, to) > 0.1;
        var color = ColorUtil.IsValid(a.Color) ? a.Color : "#9CA3AF";
        if (a.Type == AccessoryTypes.Zipper && line)
        {
            var (p, q) = (At(from), At(to));
            var dir = (q - p).Normalized;
            var side = dir.Perp;
            var w = P(0.11);
            d.Line([p - side * w, q - side * w, q + side * w, p + side * w], true, Ink, 0.25, null, "#F3F4F6");
            var n = Math.Clamp((int)(Vec2.Distance(p, q) / P(0.13)), 2, 400);
            for (var i = 1; i < n; i++)
            {
                var c = Vec2.Lerp(p, q, i / (double)n);
                d.Line([c, c + side * (i % 2 == 0 ? w : -w) * 0.75], false, Ink, 0.25);
            }
            d.Line([p - side * w * 1.6, p + side * w * 1.6, p + dir * P(0.34)], true, Ink, 0.25, null, color);
            return;
        }
        if (a.Type is AccessoryTypes.Ribbon or AccessoryTypes.Lace or AccessoryTypes.Fringe or AccessoryTypes.Drawstring && line)
        {
            var (p, q) = (At(from), At(to));
            var side = (q - p).Normalized.Perp * Math.Max(a.Size / 2, P(0.05));
            d.Line([p - side, q - side, q + side, p + side], true, Ink, 0.25, null, color);
            return;
        }
        var count = line ? Math.Max(1, a.Count) : 1;
        for (var i = 0; i < count; i++)
        {
            var c = At(count == 1 ? from : Vec2.Lerp(from, to, i / (double)(count - 1)));
            var r = Math.Max(a.Size / 2, P(0.08));
            if (a.Type is AccessoryTypes.Patch or AccessoryTypes.Label or AccessoryTypes.Buckle or AccessoryTypes.Clip)
                d.Line([c + new Vec2(-r, -r * 0.6), c + new Vec2(r, -r * 0.6), c + new Vec2(r, r * 0.6), c + new Vec2(-r, r * 0.6)], true, Ink, 0.25, null, color);
            else d.Circle(c, r, Ink, 0.25, color);
        }
    }

    /// <summary>Embroidery as thin coloured lines; a motif across the fold shows the half that lies on the drawn half.</summary>
    private static void DrawEmbroidery(Drawing d, Project project, Placed pl)
    {
        var fold = pl.Piece.Edges.FirstOrDefault(e => e.Source.IsFold);
        double? foldX = fold != null && Math.Abs(fold.Points[0].X - fold.Points[^1].X) < 0.01 ? fold.Points[0].X : null;
        var right = foldX is { } fx && Centroid(pl.Piece.CutLine).X > fx;
        foreach (var stroke in project.Embroideries.Where(e => e.PieceId == pl.Piece.Source.Id).SelectMany(e => e.Strokes))
        {
            var pts = new List<Vec2>();
            for (var i = 0; i + 1 < stroke.Points.Count; i += 2)
            {
                var x = stroke.Points[i];
                if (foldX is { } f) x = right ? Math.Max(x, f) : Math.Min(x, f);
                pts.Add(pl.Xf.Apply(new Vec2(x, stroke.Points[i + 1])));
            }
            if (pts.Count < 2 || !ColorUtil.IsValid(stroke.Color)) continue;
            var fill = stroke is { Stitch: "fill", Closed: true } ? stroke.Color : null;
            d.Line(pts, stroke.Closed, stroke.Color, 0.3, null, fill);
        }
    }

    /// <summary>Transform that lays <paramref name="pl"/> onto the target edge, right sides together (start to start).</summary>
    private static Xf AlignOnto(Placed pl, Placed target, int targetEdge)
    {
        var src = pl.Piece.Edges[pl.Spec.Edge].Points;
        var dst = target.Piece.Edges[targetEdge].Points.Select(target.Xf.Apply).ToList();
        var s0 = src[0];
        var s1 = src[^1];
        var t0 = dst[0];
        var t1 = dst[^1];
        var targetCentroid = Centroid(target.Cut);
        Xf Build(bool mirror)
        {
            var m = mirror ? Xf.MirrorX : Xf.Identity;
            var a0 = m.Apply(s0);
            var a1 = m.Apply(s1);
            var angSrc = Math.Atan2(a1.Y - a0.Y, a1.X - a0.X);
            var angDst = Math.Atan2(t1.Y - t0.Y, t1.X - t0.X);
            var rot = Xf.Rotate((angDst - angSrc) * 180 / Math.PI);
            var xf = m.Then(rot);
            var mid = (xf.Apply(s0) + xf.Apply(s1)) / 2;
            return xf.Then(Xf.Translate((t0 + t1) / 2 - mid));
        }
        // the piece lies over the target: its body must be on the same side of the edge as the target's body
        var edgeDir = t1 - t0;
        double SideOf(Vec2 p) => Math.Sign(Vec2.Cross(edgeDir, p - t0));
        var targetSide = SideOf(targetCentroid);
        var plain = Build(false);
        var plainCentroid = Centroid(pl.Piece.CutLine.Select(plain.Apply).ToList());
        return SideOf(plainCentroid) == targetSide ? plain : Build(true);
    }

    /// <summary>Light tint of the fabric colour used for the right side.</summary>
    private static string RightSideFill(string color) =>
        ColorUtil.Mix(color, "#FFFFFF", ColorUtil.Luminance(color) < 0.35 ? 0.62 : 0.42);

    private static Vec2 Centroid(IReadOnlyList<Vec2> poly)
    {
        double a = 0, cx = 0, cy = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var p = poly[i];
            var q = poly[(i + 1) % poly.Count];
            var cross = p.X * q.Y - q.X * p.Y;
            a += cross;
            cx += (p.X + q.X) * cross;
            cy += (p.Y + q.Y) * cross;
        }
        return Math.Abs(a) < 1e-9 ? Rect.FromPoints(poly).Center : new Vec2(cx / (3 * a), cy / (3 * a));
    }

    /// <summary>Stitch line in piece coordinates: the edge of the seam line, shifted for a custom distance from the cut edge.</summary>
    private static List<Vec2> StitchLine(EvaluatedPiece piece, FigureStitch st)
    {
        var edge = piece.Edges[st.Edge];
        var pts = Portion(edge.Points, Math.Clamp(st.From, 0, 1), Math.Clamp(st.To, 0, 1));
        var sa = edge.SeamAllowance;
        var wanted = st.Offset < 0 ? sa : st.Offset;
        if (st.Style == StitchStyles.Overlock) wanted = Math.Min(0.3, sa);
        var shift = sa - wanted; // >0: move outward towards the cut edge
        if (Math.Abs(shift) < 1e-6 || piece.SeamLine.Count < 3) return pts;
        var outward = Polygon.SignedArea(piece.SeamLine) > 0 ? -1.0 : 1.0;
        return OffsetPolyline(pts, shift * outward);
    }

    private static List<Vec2> OffsetPolyline(List<Vec2> pts, double dist)
    {
        var result = new List<Vec2>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            var prev = pts[Math.Max(0, i - 1)];
            var next = pts[Math.Min(pts.Count - 1, i + 1)];
            var n = (next - prev).Normalized.Perp;
            result.Add(pts[i] + n * dist);
        }
        return result;
    }

    private static List<Vec2> Portion(List<Vec2> pts, double from, double to)
    {
        if (from <= 0 && to >= 1) return pts;
        var total = Polygon.Length(pts, false);
        var a = total * Math.Min(from, to);
        var b = total * Math.Max(from, to);
        var result = new List<Vec2>();
        double acc = 0;
        for (var i = 1; i < pts.Count; i++)
        {
            var seg = Vec2.Distance(pts[i - 1], pts[i]);
            if (seg < 1e-12) continue;
            var s0 = acc;
            var s1 = acc + seg;
            if (s1 >= a && s0 <= b)
            {
                var t0 = Math.Clamp((a - s0) / seg, 0, 1);
                var t1 = Math.Clamp((b - s0) / seg, 0, 1);
                var p0 = Vec2.Lerp(pts[i - 1], pts[i], t0);
                if (result.Count == 0 || Vec2.Distance(result[^1], p0) > 1e-9) result.Add(p0);
                result.Add(Vec2.Lerp(pts[i - 1], pts[i], t1));
            }
            acc = s1;
        }
        return result;
    }

    private static void DrawStitch(Drawing d, List<Vec2> line, string style, Func<double, double> P)
    {
        switch (style)
        {
            case StitchStyles.Zigzag:
            case StitchStyles.Overlock:
            {
                var zz = Zigzag(line, P(0.12), P(0.16));
                d.Line(zz, false, StitchInk, 0.3);
                if (style == StitchStyles.Overlock) d.Line(line, false, StitchInk, 0.2);
                break;
            }
            case StitchStyles.Baste:
                d.Line(line, false, StitchInk, 0.35, [4, 2.5]);
                break;
            case StitchStyles.Gather:
                d.Line(line, false, StitchInk, 0.3, [3, 2]);
                d.Line(OffsetPolyline(line, P(0.18)), false, StitchInk, 0.3, [3, 2]);
                break;
            case StitchStyles.TwinNeedle:
                d.Line(OffsetPolyline(line, P(0.07)), false, StitchInk, 0.35, [1.4, 0.8]);
                d.Line(OffsetPolyline(line, -P(0.07)), false, StitchInk, 0.35, [1.4, 0.8]);
                break;
            case StitchStyles.Topstitch:
            case StitchStyles.Edgestitch:
                d.Line(line, false, StitchInk, 0.4, [1.3, 0.8]);
                break;
            default:
                d.Line(line, false, StitchInk, 0.5, [2, 1]);
                break;
        }
        if (style is StitchStyles.Seam or StitchStyles.Topstitch or StitchStyles.Edgestitch or StitchStyles.TwinNeedle)
        {
            // sewing direction: small arrowhead past the end, a start tick at the beginning
            var end = line[^1];
            var dir = (line[^1] - line[Math.Max(0, line.Count - 3)]).Normalized;
            var perp = dir.Perp;
            var tip = end + dir * P(0.35);
            d.Line([tip - dir * P(0.22) + perp * P(0.11), tip, tip - dir * P(0.22) - perp * P(0.11)], false, StitchInk, 0.35);
            var start = line[0];
            var sdir = (line[Math.Min(line.Count - 1, 2)] - line[0]).Normalized.Perp;
            d.Line([start - sdir * P(0.12), start + sdir * P(0.12)], false, StitchInk, 0.45);
        }
    }

    private static List<Vec2> Zigzag(List<Vec2> line, double amplitude, double step)
    {
        var result = new List<Vec2>();
        var total = Polygon.Length(line, false);
        var n = Math.Max(2, (int)(total / step));
        for (var i = 0; i <= n; i++)
        {
            var (p, dir) = AtLength(line, total * i / n);
            result.Add(p + dir.Perp * (i % 2 == 0 ? amplitude : -amplitude));
        }
        return result;
    }

    private static (Vec2 Point, Vec2 Dir) AtLength(List<Vec2> pts, double s)
    {
        double acc = 0;
        for (var i = 1; i < pts.Count; i++)
        {
            var seg = Vec2.Distance(pts[i - 1], pts[i]);
            if (acc + seg >= s && seg > 1e-12)
                return (Vec2.Lerp(pts[i - 1], pts[i], (s - acc) / seg), (pts[i] - pts[i - 1]).Normalized);
            acc += seg;
        }
        return (pts[^1], (pts[^1] - pts[Math.Max(0, pts.Count - 2)]).Normalized);
    }

    private static void DrawPins(Drawing d, Placed pl, FigureStitch st, Func<double, double> P)
    {
        var edge = pl.Piece.Edges[st.Edge];
        var line = edge.Points.Select(pl.Xf.Apply).ToList();
        var total = Polygon.Length(line, false);
        var count = Math.Clamp((int)(total * 0 + 3 + total / 25), 2, 6);
        var inward = Centroid(pl.Cut);
        for (var i = 1; i <= count; i++)
        {
            var (p, dir) = AtLength(line, total * i / (count + 1));
            var n = dir.Perp;
            if (Vec2.Dot(inward - p, n) < 0) n = n * -1;
            var shaftStart = p - n * P(0.25);
            var head = p + n * P(0.75);
            d.Line([shaftStart, head], false, "#6B7280", 0.25);
            d.Circle(head, P(0.09), "#9F1239", 0.15, "#E11D48");
        }
    }

    /// <summary>Point inside <paramref name="poly"/> farthest from the polygons drawn above it (for labels).</summary>
    private static Vec2 VisiblePoint(List<Vec2> poly, List<List<Vec2>> above, out bool visible, out double room)
    {
        var b = Rect.FromPoints(poly);
        var best = PatternRendererCentroid(poly);
        var bestScore = double.MinValue;
        visible = false;
        room = 0;
        const int n = 14;
        for (var i = 1; i < n; i++)
        for (var j = 1; j < n; j++)
        {
            var p = new Vec2(b.X + b.Width * i / n, b.Y + b.Height * j / n);
            if (!Polygon.Contains(poly, p) || above.Any(a => Polygon.Contains(a, p))) continue;
            var score = DistanceToEdges(poly, p);
            foreach (var a in above) score = Math.Min(score, DistanceToEdges(a, p));
            // prefer the centre a little
            score -= Vec2.Distance(p, b.Center) * 0.08;
            if (score > bestScore)
            {
                bestScore = score;
                best = p;
                visible = true;
                room = DistanceToEdges(poly, p);
                foreach (var a in above) room = Math.Min(room, DistanceToEdges(a, p));
            }
        }
        return best;
    }

    private static Vec2 PatternRendererCentroid(List<Vec2> poly) => Centroid(poly);

    private static double DistanceToEdges(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        var best = double.MaxValue;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            var ab = b - a;
            var l2 = Vec2.Dot(ab, ab);
            var t = l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - a, ab) / l2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, a + ab * t));
        }
        return best;
    }

    private static IEnumerable<List<Vec2>> Hatch(List<Vec2> poly, double spacing)
    {
        var b = Rect.FromPoints(poly);
        // lines x - y = c at 45°
        for (var c = b.X - b.Bottom; c <= b.Right - b.Y; c += spacing)
        {
            var hits = new List<double>();
            for (var i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                var q = poly[(i + 1) % poly.Count];
                var fp = p.X - p.Y - c;
                var fq = q.X - q.Y - c;
                if (fp * fq > 0 || Math.Abs(fp - fq) < 1e-12) continue;
                var t = fp / (fp - fq);
                hits.Add(p.Y + (q.Y - p.Y) * t);
            }
            hits.Sort();
            for (var k = 0; k + 1 < hits.Count; k += 2)
                yield return [new Vec2(hits[k] + c, hits[k]), new Vec2(hits[k + 1] + c, hits[k + 1])];
        }
    }

    private static IEnumerable<Vec2> Dots(List<Vec2> poly, double spacing)
    {
        var b = Rect.FromPoints(poly);
        var row = 0;
        for (var y = b.Y + spacing / 2; y < b.Bottom; y += spacing, row++)
        for (var x = b.X + spacing / 2 + (row % 2) * spacing / 2; x < b.Right; x += spacing)
        {
            var p = new Vec2(x, y);
            if (Polygon.Contains(poly, p)) yield return p;
        }
    }

    private static void DrawMark(Drawing d, List<Placed> placed, FigureMark m, Func<double, double> P, FigureStyle style)
    {
        var pl = placed.LastOrDefault(x => x.Piece.Source.Id == m.PieceId);
        Vec2 Map(double x, double y) => pl == null ? new Vec2(x, y) : pl.Xf.Apply(new Vec2(x, y));
        var start = m.Point != null && pl != null && pl.Piece.Points.TryGetValue(m.Point, out var pp)
            ? pl.Xf.Apply(pp) + (pl.Xf.ApplyDir(new Vec2(m.X, m.Y)))
            : Map(m.X, m.Y);
        var end = m.Point != null && pl != null && pl.Piece.Points.TryGetValue(m.Point, out var pp2)
            ? pl.Xf.Apply(pp2) + pl.Xf.ApplyDir(new Vec2(m.X2, m.Y2))
            : Map(m.X2, m.Y2);
        switch (m.Type)
        {
            case "arrow":
            case "press":
            {
                var curve = CurvedArrow(start, end, P(0.6));
                d.Line(curve, false, Ink, 0.4);
                var dir = (curve[^1] - curve[^3]).Normalized;
                var perp = dir.Perp;
                d.Line([curve[^1] - dir * P(0.28) + perp * P(0.14), curve[^1], curve[^1] - dir * P(0.28) - perp * P(0.14)], true, Ink, 0.3, null, Ink);
                if (m.Type == "press") Iron(d, start + new Vec2(-P(0.9), -P(0.55)), P);
                if (!string.IsNullOrEmpty(m.Text)) d.Text(start + new Vec2(0, -P(0.25)), m.Text, P(0.3), Ink, TextAnchor.Middle);
                break;
            }
            case "fold":
                d.Line([start, end], false, Ink, 0.4, [4, 1, 1, 1]);
                d.Text((start + end) / 2 + new Vec2(P(0.2), -P(0.2)), string.IsNullOrEmpty(m.Text) ? T(style, "fold", "złóż") : m.Text, P(0.3), Ink);
                break;
            case "match":
                d.Circle(start, P(0.18), StitchInk, 0.35);
                d.Circle(end, P(0.18), StitchInk, 0.35);
                d.Line([start, end], false, StitchInk, 0.25, [1, 1]);
                break;
            default: // label
                if (Vec2.Distance(start, end) > 1e-6 && (m.X2 != 0 || m.Y2 != 0))
                    d.Line([start, end], false, Muted, 0.2);
                d.Text(start, m.Text, P(0.32), Ink, TextAnchor.Middle);
                break;
        }
    }

    private static List<Vec2> CurvedArrow(Vec2 a, Vec2 b, double bend)
    {
        var mid = (a + b) / 2 + (b - a).Normalized.Perp * bend;
        var list = new List<Vec2>();
        for (var i = 0; i <= 12; i++) list.Add(Bezier.Quadratic(a, mid, b, i / 12.0));
        return list;
    }

    private static void Iron(Drawing d, Vec2 at, Func<double, double> P)
    {
        var w = P(0.9);
        var h = P(0.45);
        d.Line([at + new Vec2(0, h), at + new Vec2(w, h), at + new Vec2(w, h * 0.35), at + new Vec2(w * 0.3, h * 0.1), at + new Vec2(0, h * 0.6)], true, Ink, 0.3, null, "#E5E7EB");
        d.Line([at + new Vec2(w * 0.35, h * 0.1), at + new Vec2(w * 0.45, -h * 0.35), at + new Vec2(w * 0.85, -h * 0.35), at + new Vec2(w * 0.85, h * 0.35)], false, Ink, 0.3);
    }

    // ================================================================== machine settings card

    private static Drawing MachineCard(MachineSettings m, FigureStyle style)
    {
        var d = new Drawing { PaperScale = 1 };
        var w = Math.Min(style.PaperWidthCm, 9.5);
        var lines = new List<(string Label, string Value)>
        {
            (T(style, "Stitch", "Ścieg"), StitchName(m.Stitch, style)),
        };
        if (m.Length > 0) lines.Add((T(style, "Length", "Długość"), $"{m.Length:0.#} mm".Replace('.', style.Language == "pl" ? ',' : '.')));
        if (m.Width > 0) lines.Add((T(style, "Width", "Szerokość"), $"{m.Width:0.#} mm".Replace('.', style.Language == "pl" ? ',' : '.')));
        if (!string.IsNullOrWhiteSpace(m.Needle)) lines.Add((T(style, "Needle", "Igła"), m.Needle));
        if (!string.IsNullOrWhiteSpace(m.Foot)) lines.Add((T(style, "Foot", "Stopka"), m.Foot));
        if (!string.IsNullOrWhiteSpace(m.Thread)) lines.Add((T(style, "Thread", "Nici"), m.Thread));
        var noteLines = Wrap(m.Notes, (int)((w - 3.6) / (0.3 * 0.52)));
        var h = 1.0 + lines.Count * 0.5 + noteLines.Count * 0.42 + 0.3;
        h = Math.Max(h, 3.0);
        d.Line([new(0, 0), new(w, 0), new(w, h), new(0, h)], true, "#C7CCD6", 0.3, null, "#F8FAFC");
        // header band
        d.Line([new(0, 0), new(w, 0), new(w, 0.75), new(0, 0.75)], true, "#C7CCD6", 0.01, null, "#EEF0FF");
        d.Text(new Vec2(0.35, 0.52), T(style, "Machine settings", "Ustawienia maszyny"), 0.34, "#3730A3");

        // stitch glyph box
        var gx = 0.35;
        var gy = 1.05;
        d.Line([new(gx, gy), new(gx + 2.6, gy), new(gx + 2.6, gy + 1.7), new(gx, gy + 1.7)], true, "#D1D5DB", 0.2, null, "#FFFFFF");
        StitchGlyph(d, m.Stitch, new Vec2(gx + 0.25, gy + 0.85), 2.1);

        var x = gx + 3.0;
        var y = 1.3;
        foreach (var (label, value) in lines)
        {
            d.Text(new Vec2(x, y), label + ":", 0.3, Muted);
            d.Text(new Vec2(x + 1.75, y), value, 0.3, Ink);
            y += 0.5;
        }
        foreach (var nl in noteLines)
        {
            d.Text(new Vec2(x, y), nl, 0.27, Muted);
            y += 0.42;
        }
        d.Bounds = new Rect(-0.1, -0.1, w + 0.2, h + 0.2);
        return d;
    }

    /// <summary>What to write under a figure that has no caption of its own: "Ustawienia maszyny: ścieg prosty".</summary>
    public static string DefaultCaption(EvaluatedProject ev, StepFigure figure, FigureStyle style)
    {
        switch (figure.Kind)
        {
            case FigureKinds.Machine:
                var stitch = figure.Machine?.Stitch ?? "straight";
                var name = stitch switch
                {
                    "straight" => T(style, "straight stitch", "ścieg prosty"),
                    "stretch" => T(style, "stretch stitch", "ścieg elastyczny"),
                    "blind-hem" => T(style, "blind hem stitch", "ścieg kryty"),
                    _ => StitchName(stitch, style),
                };
                return T(style, "Machine settings: ", "Ustawienia maszyny: ") + name;
            case FigureKinds.Cutting:
                return T(style, "Cutting plan", "Plan krojenia") + (ev.Source.FindMaterial(figure.MaterialId ?? "") is { } m ? ": " + m.Name : "");
            default:
                return "";
        }
    }

    public static string StitchName(string stitch, FigureStyle style) => stitch switch
    {
        "straight" => T(style, "straight", "prosty"),
        "zigzag" => T(style, "zigzag", "zygzak"),
        "stretch" => T(style, "stretch (lightning)", "elastyczny (błyskawica)"),
        "overlock" => T(style, "overlock 4-thread", "owerlok 4-nitkowy"),
        "coverstitch" => T(style, "coverstitch", "renderka (coverstitch)"),
        "twin-needle" => T(style, "twin needle", "podwójna igła"),
        "blind-hem" => T(style, "blind hem", "kryty (podszywanie)"),
        "buttonhole" => T(style, "buttonhole", "dziurka"),
        "bartack" => T(style, "bar tack", "rygiel"),
        _ => stitch,
    };

    private static void StitchGlyph(Drawing d, string stitch, Vec2 left, double width)
    {
        var y = left.Y;
        var x0 = left.X;
        var x1 = left.X + width;
        switch (stitch)
        {
            case "zigzag":
            {
                var pts = new List<Vec2>();
                for (var i = 0; i <= 10; i++) pts.Add(new Vec2(x0 + width * i / 10, y + (i % 2 == 0 ? -0.3 : 0.3)));
                d.Line(pts, false, StitchInk, 0.45);
                break;
            }
            case "stretch":
            {
                var pts = new List<Vec2>();
                for (var i = 0; i <= 6; i++)
                {
                    var bx = x0 + width * i / 6;
                    pts.Add(new Vec2(bx, y));
                    if (i < 6) pts.Add(new Vec2(bx + width / 12, y + (i % 2 == 0 ? -0.35 : 0.35)));
                }
                d.Line(pts, false, StitchInk, 0.45);
                break;
            }
            case "overlock":
            {
                d.Line([new(x0, y + 0.35), new(x1, y + 0.35)], false, Ink, 0.5);
                for (var i = 0; i < 8; i++)
                {
                    var bx = x0 + width * (i + 0.5) / 8;
                    d.Line([new(bx - 0.12, y - 0.35), new(bx + 0.12, y + 0.35)], false, StitchInk, 0.35);
                    d.Line([new(bx - 0.12, y - 0.35), new(bx + 0.14, y - 0.35)], false, StitchInk, 0.35);
                }
                d.Line([new(x0, y - 0.35), new(x1, y - 0.35)], false, StitchInk, 0.35);
                break;
            }
            case "coverstitch":
            case "twin-needle":
                d.Line([new(x0, y - 0.22), new(x1, y - 0.22)], false, StitchInk, 0.5, [2, 1]);
                d.Line([new(x0, y + 0.22), new(x1, y + 0.22)], false, StitchInk, 0.5, [2, 1]);
                if (stitch == "coverstitch")
                {
                    var pts = new List<Vec2>();
                    for (var i = 0; i <= 12; i++) pts.Add(new Vec2(x0 + width * i / 12, y + (i % 2 == 0 ? -0.22 : 0.22)));
                    d.Line(pts, false, "#E5A3A6", 0.25);
                }
                break;
            case "blind-hem":
            {
                var pts = new List<Vec2>();
                for (var i = 0; i < 4; i++)
                {
                    var bx = x0 + width * i / 4;
                    pts.Add(new Vec2(bx, y + 0.2));
                    pts.Add(new Vec2(bx + width / 8, y + 0.2));
                    pts.Add(new Vec2(bx + width / 8 + 0.06, y - 0.35));
                    pts.Add(new Vec2(bx + width / 8 + 0.12, y + 0.2));
                }
                pts.Add(new Vec2(x1, y + 0.2));
                d.Line(pts, false, StitchInk, 0.45);
                break;
            }
            case "buttonhole":
                d.Line([new(x0 + 0.2, y - 0.3), new(x1 - 0.2, y - 0.3), new(x1 - 0.2, y + 0.3), new(x0 + 0.2, y + 0.3)], true, StitchInk, 0.8);
                d.Line([new(x0 + 0.4, y), new(x1 - 0.4, y)], false, Ink, 0.25);
                break;
            case "bartack":
            {
                var pts = new List<Vec2>();
                for (var i = 0; i <= 14; i++) pts.Add(new Vec2(x0 + 0.6 + 0.9 * i / 14, y + (i % 2 == 0 ? -0.35 : 0.35)));
                d.Line(pts, false, StitchInk, 0.35);
                break;
            }
            default:
                d.Line([new(x0, y), new(x1, y)], false, StitchInk, 0.6, [2.2, 1]);
                break;
        }
    }

    internal static List<string> Wrap(string text, int maxChars)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        maxChars = Math.Max(12, maxChars);
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > maxChars)
            {
                result.Add(line);
                line = word;
            }
            else line = line.Length == 0 ? word : line + " " + word;
        }
        if (line.Length > 0) result.Add(line);
        return result;
    }

    // ================================================================== cutting plan

    private static Drawing Cutting(EvaluatedProject ev, string? materialId, FigureStyle style)
    {
        var layouts = CuttingLayout.Compute(ev);
        var layout = layouts.FirstOrDefault(l => l.Material.Id == materialId) ?? layouts.FirstOrDefault();
        if (layout == null) return Placeholder(style);
        var w = layout.FabricWidth;
        var len = layout.BuyLength;
        // draw the fabric lengthwise to the right (selvedges at top and bottom)
        var scale = Math.Min(style.PaperWidthCm / len, (style.MaxPaperHeightCm - 1) / w);
        double P(double paperCm) => paperCm / scale;
        var d = new Drawing { PaperScale = scale };
        Vec2 F(Vec2 p) => new(p.Y, p.X); // fabric (x across, y along) → figure (x along, y across)
        var fabricColor = ColorUtil.Mix(layout.Material.Color, "#FFFFFF", 0.85);
        var pl = style.Language == "pl";
        var fold = layout.Folded ? Math.Min(layout.FoldedLength, len) : 0;
        if (fold > 0 && len - layout.Length < 10 && layout.Length - fold < 0.5) fold = len; // nothing is cut from one layer
        void Zone(double from, double to, double across, bool selvedge = true)
        {
            d.Line([new(from, 0), new(to, 0), new(to, across), new(from, across)], true, Muted, 0.3, null, fabricColor);
            if (selvedge && (from >= fold || layout.SelvedgesMeetAt == null)) d.Line([new(from, across - P(0.12)), new(to, across - P(0.12))], false, Muted, 0.2, [1, 1]);
        }
        if (fold > 0)
        {
            Zone(0, fold, w / 2);
            d.Line([new(0, 0), new(fold, 0)], false, Ink, 1.1, [8, 2, 1, 2]);
            if (layout.SelvedgesMeetAt is { } meet)
            {
                d.Line([new(0, w / 2), new(fold, w / 2)], false, Ink, 1.1, [8, 2, 1, 2]);
                d.Line([new(0, meet), new(fold, meet)], false, Muted, 0.4, [1, 1]);
                d.Text(new Vec2(0, -P(0.25)), T(style, "two folds, two layers – the selvedges meet in the middle (dotted line)", "dwa złożenia, dwie warstwy – brzegi tkaniny spotykają się pośrodku (linia kropkowana)"), P(0.26), Ink);
            }
            else
            {
                d.Text(new Vec2(0, -P(0.25)), T(style, "fold – fabric folded lengthwise, two layers", "złożenie – tkanina złożona wzdłuż, dwie warstwy"), P(0.26), Ink);
                d.Text(new Vec2(0, w / 2 + P(0.4)), T(style, "selvedges together", "brzegi tkaniny razem"), P(0.24), Muted);
            }
        }
        // where the drawing of the fabric ends: the captions below go under it
        var bottom = fold > 0 ? w / 2 + P(0.35) : w;
        if (len - fold > 0.1)
        {
            // behind a folded part only as much of the width is drawn as the pieces there take: the rest of the fabric
            // would be a tall empty column
            var across = w;
            if (fold > 0)
                across = Math.Min(w, Math.Max(w / 2, layout.Pieces.Where(x => x.Box.Bottom > fold + 0.1).Select(x => x.Box.Right + 3).DefaultIfEmpty(0).Max()));
            Zone(fold, len, across, across >= w - 0.1);
            bottom = Math.Max(bottom, across);
            d.Line([new(fold, P(0.12)), new(len, P(0.12))], false, Muted, 0.2, [1, 1]);
            if (fold > 0)
                d.Text(new Vec2(len, -P(0.65)), T(style, "open the fabric: one layer", "rozłóż tkaninę: jedna warstwa"), P(0.26), Ink, TextAnchor.End);
            else
                d.Text(new Vec2(0, -P(0.25)), T(style, "one layer, right side up – selvedge", "jedna warstwa, prawą stroną do góry – brzeg tkaniny"), P(0.26), Muted);
        }
        foreach (var placedPiece in layout.Pieces)
        {
            var color = RightSideFill(layout.Material.Color);
            foreach (var outline in placedPiece.Outlines())
                d.Line(outline.Select(F).ToList(), true, Ink, 0.25, null, color);
        }
        // names after all outlines, so that no piece covers another one's name
        var (labels, legend) = PlanLabels.Place(layout.Pieces.Select(x =>
            (MaterialLayout.Name(x, pl), F(x.LabelPoint), new Rect(x.Box.Y, x.Box.X, x.Box.Height, x.Box.Width))).ToList(), P(0.26));
        foreach (var l in labels) d.Text(l.At, l.Text, l.Size, Ink, TextAnchor.Middle, l.Rotation);
        for (var i = 0; i < legend.Count; i++) d.Text(new Vec2(0, bottom + P(0.45 + 0.4 * (i + 1))), legend[i], P(0.26), Ink);
        d.Text(new Vec2(len, bottom + P(0.45)), $"{BookletExporter.Number(len / 100, style.Language == "pl", "0.0#")} m × {w:0} cm — {layout.Material.Name}", P(0.28), Ink, TextAnchor.End);
        if (layout.FlatBuyLength is { } flat)
            d.Text(new Vec2(0, bottom + P(0.45 + 0.4 * (legend.Count + 1))), T(style, "opened flat, every piece traced one by one: ", "z rozłożonej tkaniny, każdą część odrysowując osobno: ") + $"{BookletExporter.Number(flat / 100, pl, "0.0#")} m", P(0.24), Muted);
        d.Bounds = d.ComputeBounds().Inflate(P(0.3));
        return d;
    }
}
