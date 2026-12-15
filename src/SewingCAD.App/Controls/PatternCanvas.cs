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

    private enum DragMode { None, Pan, Point, Piece, Embroidery, PenHandle }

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
    private int _hoverEdge = -1;

    public PatternCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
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

    private void OnRedraw(object? sender, EventArgs e) => InvalidateVisual();
    private void OnFitRequested(object? sender, EventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(ZoomToFit);

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorViewModel.Tool) or nameof(EditorViewModel.SelectedPiece)) ResetTool();
    }

    // ---------------------------------------------------------------- transforms

    private Point ToScreen(Vec2 w) => new(w.X * _scale + _offset.X, w.Y * _scale + _offset.Y);
    private Vec2 ToWorld(Point s) => new((s.X - _offset.X) / _scale, (s.Y - _offset.Y) / _scale);
    private static Vec2 Layout(Piece p) => new(p.LayoutX, p.LayoutY);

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

    private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#FBFBFD"));
    private static readonly IPen MinorGrid = new Pen(new SolidColorBrush(Color.Parse("#EEF0F4")), 1);
    private static readonly IPen MajorGrid = new Pen(new SolidColorBrush(Color.Parse("#DDE1E8")), 1);
    private static readonly IPen CutPen = new Pen(Brushes.Black, 1.4);
    private static readonly IPen SelectedCutPen = new Pen(new SolidColorBrush(Color.Parse("#4F46E5")), 2.4);
    private static readonly IPen SeamPen = new Pen(new SolidColorBrush(Color.Parse("#6B7280")), 1, new DashStyle([5, 3], 0));
    private static readonly IPen InternalPen = new Pen(new SolidColorBrush(Color.Parse("#1E5AA8")), 1.2);
    private static readonly IPen ControlPen = new Pen(new SolidColorBrush(Color.Parse("#E67E22")), 1, new DashStyle([3, 3], 0));
    private static readonly IPen EdgeHighlightPen = new Pen(new SolidColorBrush(Color.Parse("#F59E0B")), 4);
    private static readonly IPen HoverEdgePen = new Pen(new SolidColorBrush(Color.Parse("#4F46E5"), 0.35), 6);
    private static readonly IPen PenPreview = new Pen(new SolidColorBrush(Color.Parse("#4F46E5")), 1.5, new DashStyle([4, 3], 0));
    private static readonly IPen ErrorPen = new Pen(new SolidColorBrush(Color.Parse("#DC2626")), 1.5, new DashStyle([4, 2], 0));
    private static readonly Typeface UiFont = new(FontFamily.Default);

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(Background, bounds);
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
            ctx.DrawGeometry(null, HoverEdgePen, Polyline(he.Edges[_hoverEdge].Points.Select(p => p + Layout(he.Source)), false));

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
                    ctx.DrawGeometry(null, PenPreview, g);
                }
                else ctx.DrawLine(PenPreview, a, target);
            }
            if (_drag == DragMode.PenHandle && Vector.Distance(ph, target) > 4)
            {
                var mirror = target - (ph - target);
                ctx.DrawLine(ControlPen, mirror, ph);
                ctx.DrawEllipse(Brushes.White, ControlPen, ph, 4, 4);
            }
            // closing hint on the first point
            if (_penFirst != null && _penPrev != null && pe.Points.TryGetValue(_penFirst, out var fp) &&
                Vector.Distance(ToScreen(fp + off), ph) < 10)
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Color.Parse("#16A34A")), 2), ToScreen(fp + off), 9, 9);
        }

        // pending line start
        if (_lineStart != null && ed.CurrentEvaluated is { } cur && cur.Points.TryGetValue(_lineStart, out var ls) && _hover is { } h)
            ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#4F46E5")), 1.5, new DashStyle([4, 3], 0)), ToScreen(ls + Layout(cur.Source)), h);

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
            ctx.DrawLine(Math.Abs(x % major) < 1e-6 ? MajorGrid : MinorGrid, new Point(sx, 0), new Point(sx, bounds.Height));
        }
        for (var y = Math.Floor(tl.Y / step) * step; y <= br.Y; y += step)
        {
            var sy = y * _scale + _offset.Y;
            ctx.DrawLine(Math.Abs(y % major) < 1e-6 ? MajorGrid : MinorGrid, new Point(0, sy), new Point(bounds.Width, sy));
        }
    }

    private void DrawScaleBar(DrawingContext ctx, Rect bounds)
    {
        var cm = _scale >= 20 ? 1 : _scale >= 4 ? 10 : 50;
        var len = cm * _scale;
        var y = bounds.Height - 18;
        var x = 16.0;
        var pen = new Pen(new SolidColorBrush(Color.Parse("#374151")), 1.5);
        ctx.DrawLine(pen, new Point(x, y), new Point(x + len, y));
        ctx.DrawLine(pen, new Point(x, y - 4), new Point(x, y + 4));
        ctx.DrawLine(pen, new Point(x + len, y - 4), new Point(x + len, y + 4));
        DrawText(ctx, $"{cm} cm", new Point(x + len + 6, y - 8), 11, Brushes.DimGray);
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
        Vec2 P(string name, Vec2 v) => name == _dragPoint && _drag == DragMode.Point && _dragPiece == piece.Source ? v + dragPointOffset : v;

        if (piece.CutLine.Count >= 3 && ed.ShowSeamAllowance)
        {
            ctx.DrawGeometry(fill, selected ? SelectedCutPen : CutPen, Polyline(piece.CutLine.Select(p => p + off), true));
            ctx.DrawGeometry(null, SeamPen, Polyline(piece.SeamLine.Select(p => p + off), true));
        }
        else if (piece.SeamLine.Count >= 3)
        {
            ctx.DrawGeometry(fill, selected ? SelectedCutPen : CutPen, Polyline(piece.SeamLine.Select(p => p + off), true));
        }
        else
        {
            // incomplete outline: draw the edges we have
            foreach (var e in piece.Edges)
                ctx.DrawGeometry(null, ErrorPen, Polyline(e.Points.Select(p => p + off), false));
        }

        if (selected && ed.SelectedEdgeIndex >= 0 && ed.SelectedEdgeIndex < piece.Edges.Count)
            ctx.DrawGeometry(null, EdgeHighlightPen, Polyline(piece.Edges[ed.SelectedEdgeIndex].Points.Select(p => p + off), false));

        foreach (var e in piece.Edges.Where(e => e.Source.IsFold))
            ctx.DrawGeometry(null, new Pen(Brushes.Black, 2, new DashStyle([10, 3, 2, 3], 0)), Polyline(e.Points.Select(p => p + off), false));

        foreach (var line in piece.InternalLines)
            ctx.DrawGeometry(null, InternalPen, Polyline(line.Points.Select(p => p + off), false));

        // notches
        foreach (var n in piece.Source.Notches)
        {
            if (!piece.Points.TryGetValue(n, out var np) || piece.SeamLine.Count < 3) continue;
            var (c, normal) = PatternRenderer.ClosestOnPolygon(piece.SeamLine, np);
            var sa = piece.Edges.Count > 0 ? piece.Edges.Max(x => x.SeamAllowance) : 1;
            var o = c + normal * sa + off;
            ctx.DrawLine(CutPen, ToScreen(o), ToScreen(o - normal * 0.6));
        }

        // grainline
        if (piece.Source.Grainline.Count == 2 && piece.Points.TryGetValue(piece.Source.Grainline[0], out var g1) &&
            piece.Points.TryGetValue(piece.Source.Grainline[1], out var g2))
        {
            var a = ToScreen(g1 + off);
            var b = ToScreen(g2 + off);
            var pen = new Pen(Brushes.Black, 1.2);
            ctx.DrawLine(pen, a, b);
            DrawArrowHead(ctx, pen, a, b);
            DrawArrowHead(ctx, pen, b, a);
        }

        // label
        if (piece.SeamLine.Count >= 3)
        {
            var lp = ToScreen(PatternRenderer.LabelPoint(piece) + off);
            var size = Math.Clamp(_scale * 1.2, 9, 22);
            DrawText(ctx, piece.Source.Name, lp, size, Brushes.Black, center: true, bold: true);
            var cut = $"{piece.Source.CutCount}×" + (piece.Source.CutOnFold ? " ⟂" : "");
            DrawText(ctx, cut, lp + new Point(0, size * 1.2), size * 0.7, Brushes.DimGray, center: true);
        }

        if (!selected) return;

        // control lines for curves
        foreach (var e in piece.Edges.Concat(piece.InternalLines))
        {
            var s = e.Source;
            if (s.Kind == SegmentKind.Line) continue;
            if (s.Control1 != null && piece.Points.TryGetValue(s.Control1, out var c1) && piece.Points.TryGetValue(s.From, out var f))
                ctx.DrawLine(ControlPen, ToScreen(P(s.From, f) + off), ToScreen(P(s.Control1, c1) + off));
            var lastControl = s.Kind == SegmentKind.Cubic ? s.Control2 : s.Control1;
            if (lastControl != null && piece.Points.TryGetValue(lastControl, out var c2) && piece.Points.TryGetValue(s.To, out var t))
                ctx.DrawLine(ControlPen, ToScreen(P(s.To, t) + off), ToScreen(P(lastControl, c2) + off));
        }

        // points (curve handles are always shown on the selected piece)
        var handles = Handles(piece.Source);
        foreach (var pp in piece.Source.Points)
        {
            if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
            if (pp.IsConstruction && !ed.ShowConstruction && !handles.Contains(pp.Name)) continue;
            var sp = ToScreen(P(pp.Name, v) + off);
            var isSel = pp.Name == ed.SelectedPointName;
            var r = isSel ? 5.5 : 4;
            IBrush brush = pp.IsConstruction ? new SolidColorBrush(Color.Parse("#E67E22")) : new SolidColorBrush(Color.Parse("#C0392B"));
            if (isSel) brush = new SolidColorBrush(Color.Parse("#4F46E5"));
            if (pp.IsConstruction) ctx.DrawRectangle(brush, null, new Rect(sp.X - r, sp.Y - r, 2 * r, 2 * r));
            else ctx.DrawEllipse(brush, new Pen(Brushes.White, 1), sp, r, r);
            if (ed.ShowPointNames)
                DrawText(ctx, pp.Name, sp + new Point(7, -16), 11, isSel ? brush : Brushes.DarkRed, bold: isSel);
        }

        if (_drag == DragMode.Point && _dragPoint != null && piece.Points.TryGetValue(_dragPoint, out var dp))
        {
            var np = dp + _dragDelta;
            DrawText(ctx, $"{np.X:0.0}; {np.Y:0.0}  (Δ {_dragDelta.X:+0.0;-0.0}; {_dragDelta.Y:+0.0;-0.0})", ToScreen(np + off) + new Point(10, 6), 11, Brushes.Black);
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
        var outline = new Pen(new SolidColorBrush(Color.Parse("#374151")), 1);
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

    // ---------------------------------------------------------------- hit testing

    private (Piece Piece, string Point)? HitPoint(Point screen)
    {
        if (Editor is not { CurrentEvaluated: { } piece }) return null;
        var off = Layout(piece.Source);
        var handles = Handles(piece.Source);
        foreach (var pp in piece.Source.Points.AsEnumerable().Reverse())
        {
            if (pp.IsConstruction && !Editor.ShowConstruction && !handles.Contains(pp.Name)) continue;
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
                if (HitPoint(pos) is { } hp)
                {
                    ed.SelectedPointName = hp.Point;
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
        }
        if (_drag != DragMode.None) e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        _hover = pos;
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
        if (_drag != DragMode.None || _lineStart != null || Editor?.Tool == EditorTool.Pen) InvalidateVisual();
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
                ed.MovePoint(_dragPiece, _dragPoint, _dragDelta.X, _dragDelta.Y);
                break;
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
                ed.Apply(p => Core.Editing.ProjectEditor.RemovePoint(p, ed.CurrentPiece.Id, ed.SelectedPointName));
                ed.SelectedPointName = null;
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when ed.SelectedPointName != null && ed.CurrentPiece != null:
            {
                var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0.1;
                var (dx, dy) = e.Key switch { Key.Left => (-step, 0.0), Key.Right => (step, 0.0), Key.Up => (0.0, -step), _ => (0.0, step) };
                ed.MovePoint(ed.CurrentPiece, ed.SelectedPointName, dx, dy);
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
    }
}
