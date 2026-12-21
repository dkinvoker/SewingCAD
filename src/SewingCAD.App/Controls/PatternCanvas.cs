using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Interactive 2D drafting canvas: zoom/pan, select and drag points/pieces, draw points, lines, curves and embroidery.</summary>
public sealed class PatternCanvas : Control
{
    public static readonly StyledProperty<EditorViewModel?> EditorProperty =
        AvaloniaProperty.Register<PatternCanvas, EditorViewModel?>(nameof(Editor));

    private double _scale = 6; // px per cm
    private Vector _offset = new(40, 40);
    private bool _fitted;

    private enum DragMode { None, Pan, Point, Piece, Embroidery, PenHandle, Marquee }

    private DragMode _drag;
    private Point _dragStart;
    private Point _lastPointer;
    private Piece? _dragPiece;
    private string? _dragPoint;
    private Vec2 _dragDelta;
    private string? _lineStart;
    private readonly List<Vec2> _stroke = [];
    private Point? _hover;
    // pen tool state
    private string? _penPrev;
    private string? _penFirst;
    private string? _penHit;
    private Vec2 _penWorld;
    private bool _spaceDown;
    private bool _shiftDown;
    private int _hoverEdge = -1;
    // seam tool: edge of any piece under the pointer
    private (string Piece, int Edge)? _hoverSeamEdge;
    // tape measure (canvas cm); the end is null while it follows the pointer
    private MeasureSpot? _measureStart;
    private MeasureSpot? _measureEnd;

    /// <summary>A place the tape is held at: free on the canvas or, with a piece, on its point or outline.</summary>
    private readonly record struct MeasureSpot(Vec2 At, EvaluatedPiece? Piece, string Name);

    /// <summary>Text shown next to the tape measure or the hovered edge.</summary>
    public string? MeasureText { get; private set; }

    public PatternCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public EditorViewModel? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    public double Scale => _scale;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorProperty)
        {
            if (change.OldValue is EditorViewModel old)
            {
                old.RedrawRequested -= OnRedraw;
                old.FitRequested -= OnFitRequested;
                old.PropertyChanged -= OnEditorPropertyChanged;
            }
            if (change.NewValue is EditorViewModel ed)
            {
                ed.RedrawRequested += OnRedraw;
                ed.FitRequested += OnFitRequested;
                ed.PropertyChanged += OnEditorPropertyChanged;
            }
            ResetTool();
            _fitted = false;
            InvalidateVisual();
        }
    }

    private void OnRedraw(object? sender, EventArgs e)
    {
        // the pattern changed under the tape
        if (_measureStart is { } start && Editor is { } ed && new[] { start.Piece, _measureEnd?.Piece }.Any(p => p != null && !ed.Evaluated.Pieces.Contains(p)))
            _measureStart = _measureEnd = null;
        InvalidateVisual();
    }
    private void OnFitRequested(object? sender, EventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(ZoomToFit);

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorViewModel.Tool) or nameof(EditorViewModel.SelectedPiece)) ResetTool();
    }

    // ---------------------------------------------------------------- transforms

    private Point ToScreen(Vec2 w) => new(w.X * _scale + _offset.X, w.Y * _scale + _offset.Y);
    private Vec2 ToWorld(Point s) => new((s.X - _offset.X) / _scale, (s.Y - _offset.Y) / _scale);
    private static Vec2 Layout(Piece p) => new(p.LayoutX, p.LayoutY);

    /// <summary>Where a place of a piece is shown on the canvas.</summary>
    public Point Locate(Piece piece, Vec2 p) => ToScreen(p + Layout(piece));

    public void ZoomToFit() => Fit(invalidate: true);

    private void Fit(bool invalidate)
    {
        var ev = Editor?.Evaluated;
        if (ev == null || Bounds.Width < 50 || Bounds.Height < 50) return;
        Core.Geometry.Rect? all = null;
        foreach (var p in ev.Pieces)
        {
            if (p.Points.Count == 0) continue;
            var b = p.Bounds;
            var r = new Core.Geometry.Rect(b.X + p.Source.LayoutX, b.Y + p.Source.LayoutY, b.Width, b.Height);
            all = all == null ? r : all.Value.Union(r);
        }
        if (all is not { } a || a.Width <= 0 || a.Height <= 0)
        {
            _scale = 6;
            _offset = new Vector(40, 40);
        }
        else
        {
            a = a.Inflate(3);
            _scale = Math.Clamp(Math.Min(Bounds.Width / a.Width, Bounds.Height / a.Height), 0.5, 80);
            _offset = new Vector(-a.X * _scale + (Bounds.Width - a.Width * _scale) / 2, -a.Y * _scale + (Bounds.Height - a.Height * _scale) / 2);
        }
        _fitted = true;
        if (invalidate) InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? around = null)
    {
        var c = around ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var w = ToWorld(c);
        _scale = Math.Clamp(_scale * factor, 0.3, 200);
        _offset = new Vector(c.X - w.X * _scale, c.Y - w.Y * _scale);
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- rendering

    private CanvasPalette P => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? CanvasPalette.Dark : CanvasPalette.Light;

    private static readonly Typeface UiFont = new(FontFamily.Default);

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(P.Background, bounds);
        if (Editor is not { } ed) return;
        if (!_fitted) Fit(invalidate: false);

        DrawGrid(ctx, bounds);
        var ev = ed.Evaluated;
        foreach (var piece in ev.Pieces)
            DrawPiece(ctx, ed, piece, piece.Source == ed.CurrentPiece);

        if (ed.ShowAccessories)
        {
            foreach (var emb in ed.Project.Embroideries) DrawEmbroidery(ctx, ed, emb);
            foreach (var acc in ed.Project.Accessories) DrawAccessory(ctx, ed, acc);
        }

        // live embroidery stroke
        if (_drag == DragMode.Embroidery && _stroke.Count > 1 && ed.CurrentPiece is { } cp)
        {
            var pen = new Pen(new SolidColorBrush(Color.Parse(ed.EmbroideryColor)), Math.Max(1, ed.EmbroideryWidth / 10 * _scale), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            ctx.DrawGeometry(null, pen, Polyline(_stroke.Select(p => p + Layout(cp)), false));
        }

        // hovered edge (pen: click to add a point there; select: double-click)
        if (_hoverEdge >= 0 && _drag == DragMode.None && ed.CurrentEvaluated is { } he && _hoverEdge < he.Edges.Count &&
            (ed.Tool == EditorTool.Pen || ed.Tool == EditorTool.Select))
            ctx.DrawGeometry(null, P.HoverEdgePen, Polyline(he.Edges[_hoverEdge].Points.Select(p => p + Layout(he.Source)), false));

        // pen preview
        if (ed.Tool == EditorTool.Pen && ed.CurrentEvaluated is { } pe && _hover is { } ph)
        {
            var off = Layout(pe.Source);
            Vec2? from = _penPrev != null && pe.Points.TryGetValue(_penPrev, out var pv) ? pv + off : null;
            var target = _drag == DragMode.PenHandle ? ToScreen(_penWorld + off) : ph;
            if (from is { } f)
            {
                var a = ToScreen(f);
                if (_drag == DragMode.PenHandle && Vector.Distance(ph, target) > 4)
                {
                    var hv0 = ToWorld(ph) - ToWorld(target);
                    var c2 = ToScreen(_penWorld + off - hv0);
                    var c1 = new Point(a.X + (target.X - a.X) / 3, a.Y + (target.Y - a.Y) / 3);
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        gc.BeginFigure(a, false);
                        gc.CubicBezierTo(c1, c2, target);
                        gc.EndFigure(false);
                    }
                    ctx.DrawGeometry(null, P.PenPreview, g);
                }
                else ctx.DrawLine(P.PenPreview, a, target);
            }
            if (_drag == DragMode.PenHandle && Vector.Distance(ph, target) > 4)
            {
                var mirror = target - (ph - target);
                ctx.DrawLine(P.ControlPen, mirror, ph);
                ctx.DrawEllipse(P.Halo, P.ControlPen, ph, 4, 4);
            }
            // closing hint on the first point
            if (_penFirst != null && _penPrev != null && pe.Points.TryGetValue(_penFirst, out var fp) &&
                Vector.Distance(ToScreen(fp + off), ph) < 10)
                ctx.DrawEllipse(null, P.CloseHintPen, ToScreen(fp + off), 9, 9);
        }

        if (ed.ShowsSeams) DrawSeams(ctx, ed);
        MeasureText = null;
        if (ed.Tool == EditorTool.Measure) DrawMeasure(ctx, ed);
        if (ed.Tool is EditorTool.Dart or EditorTool.Slash) DrawConstructionTool(ctx, ed);
        if (_drag == DragMode.Marquee)
            ctx.DrawRectangle(P.MarqueeFill, P.MarqueePen, new Rect(_dragStart, _lastPointer));

        // pending line start
        if (_lineStart != null && ed.CurrentEvaluated is { } cur && cur.Points.TryGetValue(_lineStart, out var ls) && _hover is { } h)
            ctx.DrawLine(P.PenPreview, ToScreen(ls + Layout(cur.Source)), h);

        DrawScaleBar(ctx, bounds);
    }

    private void DrawGrid(DrawingContext ctx, Rect bounds)
    {
        var tl = ToWorld(bounds.TopLeft);
        var br = ToWorld(bounds.BottomRight);
        var step = _scale >= 6 ? 1 : _scale >= 1.5 ? 5 : 10;
        var major = step == 1 ? 10 : step * 10;
        for (var x = Math.Floor(tl.X / step) * step; x <= br.X; x += step)
        {
            var sx = x * _scale + _offset.X;
            ctx.DrawLine(Math.Abs(x % major) < 1e-6 ? P.MajorGrid : P.MinorGrid, new Point(sx, 0), new Point(sx, bounds.Height));
        }
        for (var y = Math.Floor(tl.Y / step) * step; y <= br.Y; y += step)
        {
            var sy = y * _scale + _offset.Y;
            ctx.DrawLine(Math.Abs(y % major) < 1e-6 ? P.MajorGrid : P.MinorGrid, new Point(0, sy), new Point(bounds.Width, sy));
        }
    }

    private void DrawScaleBar(DrawingContext ctx, Rect bounds)
    {
        var cm = _scale >= 20 ? 1 : _scale >= 4 ? 10 : 50;
        var len = cm * _scale;
        var y = bounds.Height - 18;
        var x = 16.0;
        var pen = P.ScaleBarPen;
        ctx.DrawLine(pen, new Point(x, y), new Point(x + len, y));
        ctx.DrawLine(pen, new Point(x, y - 4), new Point(x, y + 4));
        ctx.DrawLine(pen, new Point(x + len, y - 4), new Point(x + len, y + 4));
        DrawText(ctx, $"{cm} cm", new Point(x + len + 6, y - 8), 11, P.InkMuted);
    }

    private StreamGeometry Polyline(IEnumerable<Vec2> world, bool closed)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        var first = true;
        foreach (var p in world)
        {
            var s = ToScreen(p);
            if (first)
            {
                c.BeginFigure(s, closed);
                first = false;
            }
            else c.LineTo(s);
        }
        if (!first) c.EndFigure(closed);
        return g;
    }

    private void DrawPiece(DrawingContext ctx, EditorViewModel ed, EvaluatedPiece piece, bool selected)
    {
        var off = Layout(piece.Source);
        if (_drag == DragMode.Piece && _dragPiece == piece.Source) off += _dragDelta;
        var material = ed.Project.FindMaterial(piece.Source.MaterialId);
        var color = Color.Parse(material?.Color ?? "#DDDDDD");
        var fill = new SolidColorBrush(color, selected ? 0.55 : 0.4);

        var dragPointOffset = _drag == DragMode.Point && _dragPiece == piece.Source ? _dragDelta : default;
        Vec2 Pt(string name, Vec2 v) => _drag == DragMode.Point && _dragPiece == piece.Source && ed.IsPointSelected(name) ? v + dragPointOffset : v;

        if (piece.CutLine.Count >= 3 && ed.ShowSeamAllowance)
        {
            ctx.DrawGeometry(fill, selected ? P.SelectedCutPen : P.CutPen, Polyline(piece.CutLine.Select(p => p + off), true));
            ctx.DrawGeometry(null, P.SeamPen, Polyline(piece.SeamLine.Select(p => p + off), true));
        }
        else if (piece.SeamLine.Count >= 3)
        {
            ctx.DrawGeometry(fill, selected ? P.SelectedCutPen : P.CutPen, Polyline(piece.SeamLine.Select(p => p + off), true));
        }
        else
        {
            // incomplete outline: draw the edges we have
            foreach (var e in piece.Edges)
                ctx.DrawGeometry(null, P.ErrorPen, Polyline(e.Points.Select(p => p + off), false));
        }

        if (selected && ed.SelectedEdgeIndex >= 0 && ed.SelectedEdgeIndex < piece.Edges.Count)
            ctx.DrawGeometry(null, P.EdgeHighlightPen, Polyline(piece.Edges[ed.SelectedEdgeIndex].Points.Select(p => p + off), false));

        foreach (var e in piece.Edges.Where(e => e.Source.IsFold))
            ctx.DrawGeometry(null, P.FoldPen, Polyline(e.Points.Select(p => p + off), false));

        foreach (var line in piece.InternalLines)
            ctx.DrawGeometry(null, P.InternalPen, Polyline(line.Points.Select(p => p + off), false));

        // notches
        foreach (var n in piece.Source.Notches)
        {
            if (!piece.Points.TryGetValue(n, out var np) || piece.SeamLine.Count < 3) continue;
            var (c, normal) = PatternRenderer.ClosestOnPolygon(piece.SeamLine, np);
            var sa = piece.Edges.Count > 0 ? piece.Edges.Max(x => x.SeamAllowance) : 1;
            var o = c + normal * sa + off;
            ctx.DrawLine(P.CutPen, ToScreen(o), ToScreen(o - normal * 0.6));
        }

        // grainline
        if (piece.Source.Grainline.Count == 2 && piece.Points.TryGetValue(piece.Source.Grainline[0], out var g1) &&
            piece.Points.TryGetValue(piece.Source.Grainline[1], out var g2))
        {
            var a = ToScreen(g1 + off);
            var b = ToScreen(g2 + off);
            var pen = P.GrainPen;
            ctx.DrawLine(pen, a, b);
            DrawArrowHead(ctx, pen, a, b);
            DrawArrowHead(ctx, pen, b, a);
        }

        // label
        if (piece.SeamLine.Count >= 3)
        {
            var lp = ToScreen(PatternRenderer.LabelPoint(piece) + off);
            var size = Math.Clamp(_scale * 1.2, 9, 22);
            DrawText(ctx, piece.Source.Name, lp, size, P.Ink, center: true, bold: true);
            var cut = $"{piece.Source.CutCount}×" + (piece.Source.CutOnFold ? " ⟂" : "");
            DrawText(ctx, cut, lp + new Point(0, size * 1.2), size * 0.7, P.InkMuted, center: true);
        }

        if (!selected) return;

        // control lines for curves
        foreach (var e in piece.Edges.Concat(piece.InternalLines))
        {
            var s = e.Source;
            if (s.Kind == SegmentKind.Line) continue;
            if (s.Control1 != null && piece.Points.TryGetValue(s.Control1, out var c1) && piece.Points.TryGetValue(s.From, out var f))
                ctx.DrawLine(P.ControlPen, ToScreen(Pt(s.From, f) + off), ToScreen(Pt(s.Control1, c1) + off));
            var lastControl = s.Kind == SegmentKind.Cubic ? s.Control2 : s.Control1;
            if (lastControl != null && piece.Points.TryGetValue(lastControl, out var c2) && piece.Points.TryGetValue(s.To, out var t))
                ctx.DrawLine(P.ControlPen, ToScreen(Pt(s.To, t) + off), ToScreen(Pt(lastControl, c2) + off));
        }

        // points (curve handles are always shown on the selected piece)
        var handles = Handles(piece.Source);
        foreach (var pp in piece.Source.Points)
        {
            if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
            if (pp.IsHidden || pp.IsConstruction && !ed.ShowConstruction && !handles.Contains(pp.Name)) continue;
            var sp = ToScreen(Pt(pp.Name, v) + off);
            var isSel = ed.IsPointSelected(pp.Name);
            var r = isSel ? 5.5 : 4;
            var brush = isSel ? P.Accent : pp.IsConstruction ? P.ConstructionPoint : P.PatternPoint;
            if (pp.IsConstruction) ctx.DrawRectangle(brush, null, new Rect(sp.X - r, sp.Y - r, 2 * r, 2 * r));
            else ctx.DrawEllipse(brush, P.PointOutline, sp, r, r);
            if (ed.ShowPointNames)
                DrawText(ctx, pp.Name, sp + new Point(7, -16), 11, isSel ? brush : P.PointLabel, bold: isSel);
        }

        if (_drag == DragMode.Point && _dragPoint != null && piece.Points.TryGetValue(_dragPoint, out var dp))
        {
            var np = dp + _dragDelta;
            DrawText(ctx, $"{np.X:0.0}; {np.Y:0.0}  (Δ {_dragDelta.X:+0.0;-0.0}; {_dragDelta.Y:+0.0;-0.0})", ToScreen(np + off) + new Point(10, 6), 11, P.Ink);
        }
    }

    private static void DrawArrowHead(DrawingContext ctx, IPen pen, Point from, Point tip)
    {
        var d = tip - from;
        var len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 1) return;
        var u = new Vector(d.X / len, d.Y / len);
        var perp = new Vector(-u.Y, u.X);
        ctx.DrawLine(pen, tip, tip - u * 9 + perp * 4);
        ctx.DrawLine(pen, tip, tip - u * 9 - perp * 4);
    }

    private void DrawEmbroidery(DrawingContext ctx, EditorViewModel ed, Embroidery emb)
    {
        var piece = ed.Project.FindPiece(emb.PieceId);
        if (piece == null) return;
        var off = Layout(piece);
        foreach (var s in emb.Strokes)
        {
            var pts = new List<Vec2>();
            for (var i = 0; i + 1 < s.Points.Count; i += 2) pts.Add(new Vec2(s.Points[i], s.Points[i + 1]) + off);
            if (pts.Count < 2) continue;
            var pen = new Pen(new SolidColorBrush(Color.Parse(s.Color)), Math.Max(1, s.Width / 10 * _scale), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            if (s.Stitch is "running" or "backstitch")
                pen = new Pen(pen.Brush, Math.Max(1, s.Width / 10 * _scale), new DashStyle([2, 1], 0), PenLineCap.Round);
            ctx.DrawGeometry(s.Closed && s.Stitch == "fill" ? pen.Brush : null, pen, Polyline(pts, s.Closed));
        }
    }

    private void DrawAccessory(DrawingContext ctx, EditorViewModel ed, Accessory acc)
    {
        var piece = ed.Project.FindPiece(acc.PieceId);
        if (piece == null) return;
        var positions = AccessoryGeometry.Positions(ed.Project, acc);
        if (positions.Count == 0) return;
        var off = Layout(piece);
        var color = new SolidColorBrush(Color.Parse(acc.Color));
        var outline = P.AccessoryOutline;
        var r = acc.Size / 2 * _scale;
        switch (acc.Type)
        {
            case AccessoryTypes.Zipper or AccessoryTypes.Ribbon or AccessoryTypes.Fringe or AccessoryTypes.Lace or AccessoryTypes.Drawstring
                when AccessoryGeometry.Line(ed.Project, acc) is var (a, b):
            {
                var width = acc.Type == AccessoryTypes.Zipper ? 0.8 : acc.Size;
                var pen = new Pen(color, Math.Max(2, width * _scale), lineCap: PenLineCap.Flat);
                ctx.DrawLine(pen, ToScreen(a + off), ToScreen(b + off));
                if (acc.Type == AccessoryTypes.Zipper)
                    ctx.DrawLine(new Pen(Brushes.Silver, Math.Max(1, 0.25 * _scale), new DashStyle([0.5, 0.5], 0)), ToScreen(a + off), ToScreen(b + off));
                break;
            }
            case AccessoryTypes.Patch or AccessoryTypes.Label:
                foreach (var p in positions)
                {
                    var s = ToScreen(p + off);
                    var rect = new Rect(s.X - r, s.Y - r * (acc.Type == AccessoryTypes.Label ? 0.4 : 0.7), 2 * r, r * (acc.Type == AccessoryTypes.Label ? 0.8 : 1.4));
                    ctx.DrawRectangle(color, outline, rect, 4, 4);
                    if (!string.IsNullOrEmpty(acc.Text)) DrawText(ctx, acc.Text, rect.Center, Math.Max(8, r * 0.35), Brushes.Black, center: true);
                }
                break;
            default:
                foreach (var p in positions)
                {
                    var s = ToScreen(p + off);
                    ctx.DrawEllipse(color, outline, s, Math.Max(2.5, r), Math.Max(2.5, r));
                    if (acc.Type == AccessoryTypes.Button && r > 5)
                        for (var k = 0; k < 4; k++)
                            ctx.DrawEllipse(Brushes.DimGray, null, s + new Point(((k & 1) * 2 - 1) * r * 0.25, ((k >> 1) * 2 - 1) * r * 0.25), r * 0.1, r * 0.1);
                }
                break;
        }
    }

    private static void DrawText(DrawingContext ctx, string text, Point at, double size, IBrush brush, bool center = false, bool bold = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(UiFont.FontFamily, FontStyle.Normal, bold ? FontWeight.SemiBold : FontWeight.Normal), size, brush);
        ctx.DrawText(ft, center ? new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2) : at);
    }

    // ---------------------------------------------------------------- seams and tape measure

    private IEnumerable<Vec2>? EdgeOnCanvas(EditorViewModel ed, (string Piece, int Edge) edge)
    {
        if (ed.Evaluated.Piece(edge.Piece) is not { } piece || edge.Edge < 0 || edge.Edge >= piece.Source.Outline.Count) return null;
        var source = piece.Source.Outline[edge.Edge];
        return piece.Edges.FirstOrDefault(e => e.Source == source)?.Points.Select(p => p + Layout(piece.Source));
    }

    private void DrawSeams(DrawingContext ctx, EditorViewModel ed)
    {
        void Draw((string, int) edge, IPen pen)
        {
            if (EdgeOnCanvas(ed, edge) is { } points) ctx.DrawGeometry(null, pen, Polyline(points, false));
        }

        if (ed.Tool == EditorTool.Seam)
            foreach (var edge in ed.Project.Seams.SelectMany(s => s.AllEdges()).Distinct()) Draw(edge, P.SewnEdge);
        if (ed.SeamDraft.Count == 0 && ed.HighlightedSeam is { } seam)
        {
            foreach (var edge in seam.SideB()) Draw(edge, P.SeamSideB);
            foreach (var edge in seam.SideA()) Draw(edge, seam.IsSelfSeam() ? P.SeamSideB : P.SeamSideA);
        }
        foreach (var edge in ed.SeamDraft) Draw(edge, P.SeamSideA);
        if (ed.Tool != EditorTool.Seam || _hoverSeamEdge is not { } hovered || _hover is not { } at) return;
        if (ed.SeamDraft.Count > 0 || ed.HighlightedSeam?.AllEdges().Contains(hovered) != true) Draw(hovered, P.HoverEdgePen);
        if (ed.SeamPreview(hovered.Piece, hovered.Edge) is { } text) DrawLabel(ctx, [text], at);
    }

    private void DrawMeasure(DrawingContext ctx, EditorViewModel ed)
    {
        if (_hover == null && _measureEnd == null) return;
        var hoverAt = _hover ?? default;
        if (_measureStart is not { } start)
        {
            if (HitAnyEdge(hoverAt) is { } hit && ed.Evaluated.Piece(hit.Piece) is { } piece)
            {
                var source = piece.Source.Outline[hit.Edge];
                var edge = piece.Edges.First(e => e.Source == source);
                ctx.DrawGeometry(null, P.HoverEdgePen, Polyline(edge.Points.Select(p => p + Layout(piece.Source)), false));
                DrawLabel(ctx, [$"{piece.Source.Name} {source.From}–{source.To}: {edge.Length:0.0} cm", $"{source.From}.len"], hoverAt);
            }
            else if (Snap(hoverAt, null) is { Piece: not null } s) DrawSpot(ctx, s);
            return;
        }
        var end = _measureEnd ?? Snap(hoverAt, start);
        var (a, b) = (ToScreen(start.At), ToScreen(end.At));
        ctx.DrawLine(P.MeasurePen, a, b);
        DrawSpot(ctx, start);
        DrawSpot(ctx, end);
        var d = end.At - start.At;
        var lines = new List<string> { $"{Vec2.Distance(start.At, end.At):0.0} cm", $"↔ {Math.Abs(d.X):0.0}   ↕ {Math.Abs(d.Y):0.0}" };
        if (start.Piece != null && start.Piece.Source.Id == end.Piece?.Source.Id)
        {
            var m = PatternMeasure.Between(end.Piece, start.At - Layout(end.Piece.Source), end.At - Layout(end.Piece.Source));
            if (m.Along is { } along && along - m.Straight > 0.05) lines.Add(Loc.Instance.Format("MeasureAlong", $"{along:0.0}"));
            if (m.AlongOther is { } other) lines.Add(Loc.Instance.Format("MeasureAlongOther", $"{other:0.0}"));
        }
        if (start.Name != "" && end.Name != "") lines.Insert(0, $"{start.Name} – {end.Name}");
        DrawLabel(ctx, lines, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2));
    }

    /// <summary>The picked dart or the start of the cut, joined with the place under the pointer.</summary>
    private void DrawConstructionTool(DrawingContext ctx, EditorViewModel ed)
    {
        if (ed.CurrentEvaluated is not { } piece) return;
        var off = Layout(piece.Source);
        Vec2? from = null;
        if (ed.PickedDart is { } tip && Darts.Find(piece).FirstOrDefault(d => d.Tip == tip) is { } dart)
        {
            from = piece.Points[tip];
            ctx.DrawGeometry(P.MarqueeFill, P.EdgeHighlightPen, Polyline(new[] { dart.LegA, dart.Tip, dart.LegB }.Select(n => piece.Points[n] + off), false));
        }
        else if (ed.SlashStart is { } start) from = PlaceOf(piece, start);
        if (from is { } f) ctx.DrawEllipse(P.LabelBack, P.MeasurePen, ToScreen(f + off), 4.5, 4.5);
        if (_hover is not { } at || HitOutline(at) is not { } spot || PlaceOf(piece, spot) is not { } to) return;
        if (from is { } a) ctx.DrawLine(P.PenPreview, ToScreen(a + off), ToScreen(to + off));
        ctx.DrawEllipse(P.LabelBack, P.MeasurePen, ToScreen(to + off), 4.5, 4.5);
    }

    private static Vec2? PlaceOf(EvaluatedPiece piece, Core.Editing.OutlineSpot spot)
    {
        if (spot.Edge < 0 || spot.Edge >= piece.Edges.Count) return null;
        var points = piece.Edges[spot.Edge].Points;
        var t = spot.T * (points.Count - 1);
        var i = Math.Min((int)t, points.Count - 2);
        return Vec2.Lerp(points[i], points[i + 1], t - i);
    }

    /// <summary>Place on the outline of the selected piece under the pointer; close to a corner it is the corner.</summary>
    private Core.Editing.OutlineSpot? HitOutline(Point screen)
    {
        if (Editor?.CurrentEvaluated is not { } piece || HitEdgeT(screen) is not { Edge: >= 0 } hit) return null;
        var points = piece.Edges[hit.Edge].Points;
        var off = Layout(piece.Source);
        var t = Vector.Distance(ToScreen(points[0] + off), screen) < 8 ? 0 : Vector.Distance(ToScreen(points[^1] + off), screen) < 8 ? 1 : hit.T;
        return new Core.Editing.OutlineSpot(hit.Edge, t);
    }

    /// <summary>Tip of the dart of the selected piece whose lines are under the pointer (not where they meet the edge).</summary>
    private string? HitDart(Point screen)
    {
        if (Editor?.CurrentEvaluated is not { } piece) return null;
        var w = ToWorld(screen) - Layout(piece.Source);
        foreach (var dart in Darts.Find(piece))
        {
            var (a, tip, b) = (piece.Points[dart.LegA], piece.Points[dart.Tip], piece.Points[dart.LegB]);
            if (Core.Geometry.Polygon.Contains([a, tip, b], w) || Vec2.Distance(w, tip) < 8 / _scale) return dart.Tip;
        }
        return null;
    }

    private void DrawSpot(DrawingContext ctx, MeasureSpot spot) =>
        ctx.DrawEllipse(spot.Piece != null ? P.LabelBack : null, P.MeasurePen, ToScreen(spot.At), 4.5, 4.5);

    /// <summary>A small text box next to a place, kept inside the canvas.</summary>
    private void DrawLabel(DrawingContext ctx, IReadOnlyList<string> lines, Point at)
    {
        MeasureText = string.Join("\n", lines);
        var ft = new FormattedText(MeasureText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiFont, 12, P.Ink);
        var size = new Size(ft.Width + 14, ft.Height + 8);
        var x = Math.Clamp(at.X + 14, 4, Math.Max(4, Bounds.Width - size.Width - 4));
        var y = Math.Clamp(at.Y + 14, 4, Math.Max(4, Bounds.Height - size.Height - 4));
        ctx.DrawRectangle(P.LabelBack, P.MeasurePen, new Rect(new Point(x, y), size), 4, 4);
        ctx.DrawText(ft, new Point(x + 7, y + 4));
    }

    /// <summary>Nearest pattern point or edge of any piece; with <paramref name="levelWith"/> and Shift the tape stays level or upright.</summary>
    private MeasureSpot Snap(Point screen, MeasureSpot? levelWith)
    {
        var free = ToWorld(screen);
        var best = new MeasureSpot(new Vec2(free.X, free.Y), null, "");
        if (Editor is not { } ed) return best;
        var bestDistance = 9.0;
        foreach (var piece in ed.Evaluated.Pieces)
            foreach (var pp in piece.Source.Points)
            {
                if (pp.IsHidden || pp.IsConstruction && !(ed.ShowConstruction && piece.Source == ed.CurrentPiece)) continue;
                if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
                var d = Vector.Distance(ToScreen(v + Layout(piece.Source)), screen);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = new MeasureSpot(v + Layout(piece.Source), piece, pp.Name);
            }
        if (best.Piece == null && HitAnyEdge(screen) is { } hit) best = new MeasureSpot(hit.At, ed.Evaluated.Piece(hit.Piece), "");
        if (levelWith is { } start && _shiftDown)
        {
            var d = best.At - start.At;
            var level = Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vec2(best.At.X, start.At.Y) : new Vec2(start.At.X, best.At.Y);
            if (Vec2.Distance(level, best.At) > 1e-6) best = new MeasureSpot(level, null, "");
        }
        return best;
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>Outline edge of any piece under the pointer (the selected piece wins ties) and the closest place on it.</summary>
    private (string Piece, int Edge, Vec2 At)? HitAnyEdge(Point screen)
    {
        if (Editor is not { } ed) return null;
        var world = ToWorld(screen);
        var bestDistance = 7 / _scale;
        (string, int, Vec2)? best = null;
        foreach (var piece in ed.Evaluated.Pieces.OrderByDescending(p => p.Source == ed.CurrentPiece))
        {
            var w = world - Layout(piece.Source);
            foreach (var edge in piece.Edges)
                for (var k = 0; k + 1 < edge.Points.Count; k++)
                {
                    var a = edge.Points[k];
                    var ab = edge.Points[k + 1] - a;
                    var l2 = Vec2.Dot(ab, ab);
                    var at = a + ab * (l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(w - a, ab) / l2, 0, 1));
                    var d = Vec2.Distance(w, at);
                    if (d >= bestDistance - 1e-9) continue;
                    bestDistance = d;
                    best = (piece.Source.Id, piece.Source.Outline.IndexOf(edge.Source), at + Layout(piece.Source));
                }
        }
        return best;
    }

    private (Piece Piece, string Point)? HitPoint(Point screen)
    {
        if (Editor is not { CurrentEvaluated: { } piece }) return null;
        var off = Layout(piece.Source);
        var handles = Handles(piece.Source);
        foreach (var pp in piece.Source.Points.AsEnumerable().Reverse())
        {
            if (pp.IsHidden || pp.IsConstruction && !Editor.ShowConstruction && !handles.Contains(pp.Name)) continue;
            if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
            var s = ToScreen(v + off);
            if (Math.Abs(s.X - screen.X) <= 8 && Math.Abs(s.Y - screen.Y) <= 8) return (piece.Source, pp.Name);
        }
        return null;
    }

    private EvaluatedPiece? HitPiece(Point screen)
    {
        if (Editor is not { } ed) return null;
        var w = ToWorld(screen);
        // prefer the selected piece, then topmost
        foreach (var p in ed.Evaluated.Pieces.OrderByDescending(p => p.Source == ed.CurrentPiece).ThenByDescending(p => ed.Evaluated.Pieces.IndexOf(p)))
        {
            var poly = p.CutLine.Count >= 3 ? p.CutLine : p.SeamLine;
            if (poly.Count >= 3 && Core.Geometry.Polygon.Contains(poly, w - Layout(p.Source))) return p;
        }
        return null;
    }

    /// <summary>Control points of curved segments (draggable handles).</summary>
    private static HashSet<string> Handles(Piece piece)
    {
        var set = new HashSet<string>();
        foreach (var s in piece.Outline.Concat(piece.InternalLines))
        {
            if (s.Kind == SegmentKind.Line) continue;
            if (s.Control1 != null) set.Add(s.Control1);
            if (s.Control2 != null) set.Add(s.Control2);
        }
        return set;
    }

    /// <summary>Outline edge under the pointer and the curve parameter (0..1) of the closest spot.</summary>
    private (int Edge, double T) HitEdgeT(Point screen)
    {
        if (Editor is not { CurrentEvaluated: { } piece }) return (-1, 0);
        var w = ToWorld(screen) - Layout(piece.Source);
        var tol = 6 / _scale;
        var best = (-1, 0.0);
        var bestD = double.MaxValue;
        for (var i = 0; i < piece.Edges.Count; i++)
        {
            var pts = piece.Edges[i].Points;
            for (var k = 0; k + 1 < pts.Count; k++)
            {
                var a = pts[k];
                var ab = pts[k + 1] - a;
                var l2 = Vec2.Dot(ab, ab);
                var t = l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(w - a, ab) / l2, 0, 1);
                var d = Vec2.Distance(w, a + ab * t);
                if (d <= tol && d < bestD)
                {
                    bestD = d;
                    best = (i, (k + t) / (pts.Count - 1));
                }
            }
        }
        return best;
    }

    private int HitEdge(Point screen)
    {
        if (Editor is not { CurrentEvaluated: { } piece }) return -1;
        var w = ToWorld(screen) - Layout(piece.Source);
        var tol = 6 / _scale;
        for (var i = 0; i < piece.Edges.Count; i++)
        {
            var pts = piece.Edges[i].Points;
            for (var k = 0; k + 1 < pts.Count; k++)
            {
                var a = pts[k];
                var b = pts[k + 1];
                var ab = b - a;
                var l2 = Vec2.Dot(ab, ab);
                var t = l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(w - a, ab) / l2, 0, 1);
                if (Vec2.Distance(w, a + ab * t) <= tol) return i;
            }
        }
        return -1;
    }

    // ---------------------------------------------------------------- input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomBy(Math.Pow(1.15, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (Editor is not { } ed) return;
        var pos = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        _dragStart = _lastPointer = pos;
        _dragDelta = default;
        _shiftDown = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Alt) || _spaceDown)
        {
            _drag = DragMode.Pan;
            e.Pointer.Capture(this);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        switch (ed.Tool)
        {
            case EditorTool.Select:
            {
                if (e.ClickCount == 2 && HitPoint(pos) == null && HitEdgeT(pos) is { Edge: >= 0 } split && ed.CurrentPiece is { } sp)
                {
                    ed.SplitEdgeAt(sp, split.Edge, split.T);
                    break;
                }
                var several = _shiftDown || e.KeyModifiers.HasFlag(KeyModifiers.Control);
                if (several)
                {
                    if (HitPoint(pos) is { } added) ed.TogglePoint(added.Point);
                    else if (ed.CurrentPiece != null) _drag = DragMode.Marquee;
                }
                else if (HitPoint(pos) is { } hp)
                {
                    // a point of a selected group drags the whole group
                    if (ed.IsPointSelected(hp.Point)) ed.SetPrimaryPoint(hp.Point);
                    else ed.SelectedPointName = hp.Point;
                    _drag = DragMode.Point;
                    _dragPiece = hp.Piece;
                    _dragPoint = hp.Point;
                }
                else if (HitEdge(pos) is var edge and >= 0)
                {
                    ed.SelectedEdgeIndex = edge;
                    ed.SelectedPointName = null;
                }
                else if (HitPiece(pos) is { } piece)
                {
                    if (piece.Source != ed.CurrentPiece) ed.SelectPiece(piece.Source);
                    ed.SelectedPointName = null;
                    ed.SelectedEdgeIndex = -1;
                    _drag = DragMode.Piece;
                    _dragPiece = piece.Source;
                }
                else _drag = DragMode.Pan;
                break;
            }
            case EditorTool.Pen:
            {
                if (ed.CurrentPiece == null) ed.DrawNewPieceCommand.Execute(null);
                if (ed.CurrentPiece is not { } piece) return;
                var hit = HitPoint(pos);
                var outline = piece.Outline;
                var closed = outline.Count >= 2 && outline[^1].To == outline[0].From;
                if (_penPrev == null && outline.Count > 0)
                {
                    // an existing outline: clicking an edge inserts a point there
                    var eh = hit == null ? HitEdgeT(pos) : (-1, 0.0);
                    if (eh.Item1 >= 0)
                    {
                        ed.SplitEdgeAt(piece, eh.Item1, eh.Item2);
                        break;
                    }
                    if (closed)
                    {
                        if (hit is { } h0) ed.SelectedPointName = h0.Point;
                        else ed.Status = Loc.Instance["HintPenClosed"];
                        break;
                    }
                    // open outline: continue drawing from its end
                    _penPrev = outline[^1].To;
                    _penFirst = outline[0].From;
                }
                _penHit = hit?.Point;
                var w = ToWorld(pos) - Layout(piece);
                _penWorld = _penHit != null && ed.CurrentEvaluated!.Points.TryGetValue(_penHit, out var hv) ? hv : new Vec2(Math.Round(w.X, 1), Math.Round(w.Y, 1));
                _drag = DragMode.PenHandle;
                break;
            }
            case EditorTool.Point:
            {
                if (ed.CurrentPiece is not { } piece) return;
                var w = ToWorld(pos) - Layout(piece);
                var name = ed.AddPointAt(piece, Math.Round(w.X, 1), Math.Round(w.Y, 1));
                if (name != null) ed.SelectedPointName = name;
                break;
            }
            case EditorTool.Line:
            case EditorTool.Curve:
            {
                if (HitPoint(pos) is not { } hp) return;
                if (_lineStart == null)
                {
                    _lineStart = hp.Point;
                    ed.SelectedPointName = hp.Point;
                }
                else
                {
                    ed.AddSegmentBetween(hp.Piece, _lineStart, hp.Point, ed.Tool == EditorTool.Curve);
                    _lineStart = hp.Point; // chain
                    ed.SelectedPointName = hp.Point;
                }
                break;
            }
            case EditorTool.Embroidery:
            {
                if (ed.CurrentPiece is not { } piece) return;
                _drag = DragMode.Embroidery;
                _stroke.Clear();
                _stroke.Add(ToWorld(pos) - Layout(piece));
                break;
            }
            case EditorTool.Dart:
            case EditorTool.Slash:
            {
                // clicking another piece works on that piece
                if (HitEdgeT(pos).Edge < 0 && (ed.Tool == EditorTool.Slash || HitDart(pos) == null) &&
                    (HitAnyEdge(pos)?.Piece ?? HitPiece(pos)?.Source.Id) is { } id && id != ed.CurrentPiece?.Id && ed.Project.FindPiece(id) is { } other)
                    ed.SelectPiece(other);
                if (ed.Tool == EditorTool.Dart && ed.PickedDart == null && HitDart(pos) is { } tip) ed.PickDart(tip);
                else if (HitOutline(pos) is not { } spot) break;
                else if (ed.Tool == EditorTool.Dart) ed.DartClick(spot);
                else ed.SlashClick(spot);
                break;
            }
            case EditorTool.Seam:
                if (HitAnyEdge(pos) is { } seamEdge) ed.SeamClick(seamEdge.Piece, seamEdge.Edge, _shiftDown);
                break;
            case EditorTool.Measure:
                _hover = pos;
                if (_measureStart is { } from && _measureEnd == null) _measureEnd = Snap(pos, from);
                else
                {
                    _measureStart = Snap(pos, null);
                    _measureEnd = null;
                }
                break;
        }
        if (_drag != DragMode.None) e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        _hover = pos;
        _shiftDown = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (Editor?.Tool == EditorTool.Seam)
        {
            _hoverSeamEdge = HitAnyEdge(pos) is { } seamEdge ? (seamEdge.Piece, seamEdge.Edge) : null;
            InvalidateVisual();
        }
        if (Editor is { } edc)
        {
            var piece = edc.CurrentPiece;
            var w = ToWorld(pos) - (piece != null ? Layout(piece) : default);
            edc.CursorPosition = string.Format(CultureInfo.CurrentCulture, "{0}x {1:0.0}   y {2:0.0} cm",
                piece != null ? piece.Name + ":  " : "", w.X, w.Y);
        }
        var he = _drag == DragMode.None && Editor?.Tool is EditorTool.Pen or EditorTool.Select && HitPoint(pos) == null ? HitEdgeT(pos).Edge : -1;
        if (he != _hoverEdge)
        {
            _hoverEdge = he;
            InvalidateVisual();
        }
        switch (_drag)
        {
            case DragMode.Pan:
                _offset += pos - _lastPointer;
                break;
            case DragMode.Point:
            case DragMode.Piece:
            {
                var d = (pos - _dragStart) / _scale;
                _dragDelta = new Vec2(Math.Round(d.X, 1), Math.Round(d.Y, 1));
                break;
            }
            case DragMode.Embroidery when Editor?.CurrentPiece is { } piece:
            {
                var w = ToWorld(pos) - Layout(piece);
                if (Vec2.Distance(_stroke[^1], w) >= 0.15) _stroke.Add(w);
                break;
            }
        }
        _lastPointer = pos;
        if (_drag != DragMode.None || _lineStart != null || Editor?.Tool is EditorTool.Pen or EditorTool.Measure or EditorTool.Dart or EditorTool.Slash) InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (Editor is { } ed) ed.CursorPosition = "";
        _hoverSeamEdge = null;
        if (_measureEnd == null) _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var ed = Editor;
        var mode = _drag;
        _drag = DragMode.None;
        e.Pointer.Capture(null);
        if (ed == null) return;
        switch (mode)
        {
            case DragMode.Point when _dragPiece != null && _dragPoint != null && (_dragDelta.X != 0 || _dragDelta.Y != 0):
                ed.MoveSelectedPoints(_dragDelta.X, _dragDelta.Y);
                break;
            case DragMode.Point when _dragPoint != null && ed.HasPointGroup:
                ed.SelectedPointName = null; // a plain click on one point of the group selects only that point
                ed.SelectedPointName = _dragPoint;
                break;
            case DragMode.Marquee when ed.CurrentEvaluated is { } framed:
            {
                var frame = new Rect(_dragStart, e.GetPosition(this)).Normalize();
                var handles = Handles(framed.Source);
                ed.SelectedEdgeIndex = -1;
                ed.SelectPoints(framed.Source.Points
                    .Where(pt => !pt.IsHidden && (!pt.IsConstruction || ed.ShowConstruction || handles.Contains(pt.Name)))
                    .Where(pt => framed.Points.TryGetValue(pt.Name, out var v) && frame.Contains(ToScreen(v + Layout(framed.Source))))
                    .Select(pt => pt.Name).ToList(), add: true);
                break;
            }
            case DragMode.Piece when _dragPiece != null && (_dragDelta.X != 0 || _dragDelta.Y != 0):
                ed.MovePiece(_dragPiece, _dragDelta.X, _dragDelta.Y);
                break;
            case DragMode.PenHandle when ed.CurrentPiece is { } piece:
            {
                var pos = e.GetPosition(this);
                var dragged = Vector.Distance(pos, ToScreen(_penWorld + Layout(piece))) > 4;
                Vec2? handle = dragged ? ToWorld(pos) - ToWorld(ToScreen(_penWorld + Layout(piece))) : null;
                var closing = _penHit != null && _penHit == _penFirst && _penPrev != null;
                var name = ed.PenClick(piece, _penPrev, _penHit, _penWorld.X, _penWorld.Y, handle);
                if (name == null) break;
                if (closing)
                {
                    _penPrev = _penFirst = null;
                    ed.Status = Loc.Instance["PenClosed"];
                }
                else
                {
                    _penFirst ??= name;
                    _penPrev = name;
                }
                break;
            }
            case DragMode.Embroidery when ed.CurrentPiece is { } piece && _stroke.Count > 1:
                ed.AddEmbroideryStroke(piece, _stroke.SelectMany(p => new[] { Math.Round(p.X, 2), Math.Round(p.Y, 2) }).ToList());
                break;
        }
        _dragDelta = default;
        _dragPiece = null;
        _dragPoint = null;
        _stroke.Clear();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor is not { } ed) return;
        switch (e.Key)
        {
            case Key.Space:
                _spaceDown = true;
                Cursor = new Cursor(StandardCursorType.Hand);
                e.Handled = true;
                break;
            case Key.Enter when ed.Tool == EditorTool.Pen:
                ResetTool();
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.V when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Select;
                e.Handled = true;
                break;
            case Key.P when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Pen;
                e.Handled = true;
                break;
            case Key.S when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Seam;
                e.Handled = true;
                break;
            case Key.M when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Measure;
                e.Handled = true;
                break;
            case Key.D when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Dart;
                e.Handled = true;
                break;
            case Key.X when e.KeyModifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Slash;
                e.Handled = true;
                break;
            case Key.Delete when ed.PickedDart != null:
                ed.RemovePickedDart();
                e.Handled = true;
                break;
            case Key.A when e.KeyModifiers == KeyModifiers.Control && ed.CurrentPiece is { } all:
                ed.Tool = EditorTool.Select;
                ed.SelectPoints(all.Points.Where(pt => !pt.IsHidden).Select(pt => pt.Name));
                e.Handled = true;
                break;
            case Key.Escape when ed.Tool is EditorTool.Dart or EditorTool.Slash && ed.ClearConstruction():
                e.Handled = true;
                break;
            case Key.Escape when ed.Tool == EditorTool.Seam && ed.ClearSeamDraft():
                e.Handled = true;
                break;
            case Key.Escape when ed.Tool == EditorTool.Measure && _measureStart != null:
                _measureStart = _measureEnd = null;
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.Escape when ed.Tool == EditorTool.Select:
                ed.SelectedPointName = null;
                ed.SelectedEdgeIndex = -1;
                e.Handled = true;
                break;
            case Key.Escape when ed.Tool == EditorTool.Pen && _penPrev != null:
                ResetTool();
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.Escape:
                _lineStart = null;
                ed.Tool = EditorTool.Select;
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.Delete when ed.SelectedPointName != null && ed.CurrentPiece != null:
                ed.RemoveSelectedPoints();
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when ed.SelectedPointName != null && ed.CurrentPiece != null:
            {
                var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0.1;
                var (dx, dy) = e.Key switch { Key.Left => (-step, 0.0), Key.Right => (step, 0.0), Key.Up => (0.0, -step), _ => (0.0, step) };
                ed.MoveSelectedPoints(dx, dy);
                e.Handled = true;
                break;
            }
            case Key.F:
                ZoomToFit();
                e.Handled = true;
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _spaceDown = false;
            Cursor = null;
            e.Handled = true;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_fitted) Avalonia.Threading.Dispatcher.UIThread.Post(ZoomToFit);
    }

    /// <summary>Tool changes cancel a pending line.</summary>
    public void ResetTool()
    {
        _lineStart = null;
        _penPrev = _penFirst = _penHit = null;
        if (Editor?.Tool != EditorTool.Measure) _measureStart = _measureEnd = null;
        _hoverSeamEdge = null;
    }
}
