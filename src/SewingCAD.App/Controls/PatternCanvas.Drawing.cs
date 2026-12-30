using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Drawing the pattern.</summary>
public sealed partial class PatternCanvas
{
    private CanvasPalette P => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? CanvasPalette.Dark : CanvasPalette.Light;

    private static readonly Typeface UiFont = new(FontFamily.Default);

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(P.Background, bounds);
        if (Editor is not { } ed) return;
        if (!_fitted) Fit(invalidate: false);

        DrawGrid(ctx, bounds);
        DrawPhoto(ctx, ed);
        DrawSizes(ctx, ed);
        var ev = _shown = LivePattern ?? ed.Evaluated;
        MeasureText = null;
        PenEdge = null;
        _edgeTexts.Clear();
        _edgeLabels.Clear();
        // while a seam is walked only its two pieces matter
        foreach (var piece in ev.Pieces.Where(p => ed.Walk == null || p.Source.Id == ed.Walk.A.Source.Id))
            DrawPiece(ctx, ed, piece, piece.Source.Id == ed.CurrentPiece?.Id);
        if (ev != ed.Evaluated) DrawGhost(ctx, ed);

        if (ed.ShowAccessories)
        {
            foreach (var emb in ev.Source.Embroideries) DrawEmbroidery(ctx, ev.Source, emb);
            foreach (var acc in ev.Source.Accessories)
            {
                if (_drag == DragMode.Notion && _dragStarted && _notionDrag is { } moving && moving.Notion == acc)
                {
                    using (ctx.PushOpacity(0.35)) DrawAccessory(ctx, ev.Source, acc);
                    DrawAccessory(ctx, ev.Source, moving.Moved());
                    DrawMovedNotion(ctx, moving);
                }
                else DrawAccessory(ctx, ev.Source, acc);
            }
            if (ed.SelectedNotion is { } picked && _notionDrag == null) DrawNotionSelection(ctx, ed, picked);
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

        if (ed.Tool == EditorTool.Pen) DrawPen(ctx, ed);
        if (ed.Tool == EditorTool.Point && _hover is { } pointAt && ed.CurrentEvaluated is { } pc) DrawPlace(ctx, PlaceFor(pointAt), Layout(pc.Source));
        if (ed.ShowsSeams) DrawSeams(ctx, ed);
        if (ed.Tool == EditorTool.Measure) DrawMeasure(ctx, ed);
        if (ed.Tool is EditorTool.Dart or EditorTool.Slash) DrawConstructionTool(ctx, ed);
        if (ed.Tool == EditorTool.Shape) DrawShape(ctx, ed);
        if (ed.Walk is { } walk) DrawWalk(ctx, walk, ed.WalkAt);
        if (ed.Tool == EditorTool.Underlay) DrawPhotoTool(ctx, ed);
        if (_drag == DragMode.Marquee)
            ctx.DrawRectangle(P.MarqueeFill, P.MarqueePen, new Rect(_dragStart, _lastPointer));

        // pending line start
        if (_lineStart != null && ed.CurrentEvaluated is { } cur && cur.Points.TryGetValue(_lineStart, out var ls) && _hover is { } h)
            ctx.DrawLine(P.PenPreview, ToScreen(ls + Layout(cur.Source)), h);

        DrawScaleBar(ctx, bounds);
        DrawSizeLegend(ctx, ed);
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
        var off = Place(piece.Source);
        var material = ed.Project.FindMaterial(piece.Source.MaterialId);
        var color = Color.Parse(material?.Color ?? "#DDDDDD");
        var fill = new SolidColorBrush(color, (selected ? 0.55 : 0.4) * FillStrength);

        if (piece.IsOpen)
        {
            // not closed (yet): only the edges that are there. An abandoned outline looks wrong, one being drawn does not
            foreach (var e in piece.Edges)
                ctx.DrawGeometry(null, ed.DrawnPieceId == piece.Source.Id ? P.SelectedCutPen : P.ErrorPen, Polyline(e.Points.Select(p => p + off), false));
        }
        else if (piece.CutLine.Count >= 3 && ed.ShowSeamAllowance)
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

        if (selected)
        {
            var chosen = ed.SelectedEdgeIndexes.Where(i => i < piece.Source.Outline.Count).Select(i => piece.Source.Outline[i]).ToHashSet();
            foreach (var e in piece.Edges.Where(e => chosen.Contains(e.Source))) ctx.DrawGeometry(null, P.EdgeHighlightPen, Polyline(e.Points.Select(p => p + off), false));
        }

        foreach (var e in piece.Edges.Where(e => e.Source.IsFold))
            ctx.DrawGeometry(null, P.FoldPen, Polyline(e.Points.Select(p => p + off), false));

        // while points are dragged the pieces drawn are copies: the line is known by its number
        var chosenLine = selected && ed.SelectedLine is { } sl ? ed.CurrentPiece!.InternalLines.IndexOf(sl) : -1;
        if (chosenLine >= 0 && chosenLine < piece.Source.InternalLines.Count && piece.InternalLines.FirstOrDefault(l => l.Source == piece.Source.InternalLines[chosenLine]) is { } shownLine)
            ctx.DrawGeometry(null, P.EdgeHighlightPen, Polyline(shownLine.Points.Select(p => p + off), false));
        foreach (var line in piece.InternalLines)
            ctx.DrawGeometry(null, P.InternalPen, Polyline(line.Points.Select(p => p + off), false));

        foreach (var n in piece.Source.Notches)
            if (Notch(piece, n, ed.ShowSeamAllowance) is var (from, to)) ctx.DrawLine(P.CutPen, ToScreen(from + off), ToScreen(to + off));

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
        if (piece.SeamLine.Count >= 3 && !piece.IsOpen)
        {
            DrawPieceName(ctx, piece, off);
        }

        if (!selected) return;

        // control lines for curves
        foreach (var e in piece.Edges.Concat(piece.InternalLines))
        {
            var s = e.Source;
            if (s.Kind == SegmentKind.Line) continue;
            if (s.Control1 != null && piece.Points.TryGetValue(s.Control1, out var c1) && piece.Points.TryGetValue(s.From, out var f))
                ctx.DrawLine(P.ControlPen, ToScreen(f + off), ToScreen(c1 + off));
            var lastControl = s.Kind == SegmentKind.Cubic ? s.Control2 : s.Control1;
            if (lastControl != null && piece.Points.TryGetValue(lastControl, out var c2) && piece.Points.TryGetValue(s.To, out var t))
                ctx.DrawLine(P.ControlPen, ToScreen(t + off), ToScreen(c2 + off));
        }

        // points (curve handles are always shown on the selected piece)
        var handles = ProjectEditor.CurveHandles(piece.Source);
        foreach (var pp in piece.Source.Points)
        {
            if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
            if (pp.IsHidden || pp.IsConstruction && !ed.ShowConstruction && !handles.Contains(pp.Name) && !piece.Source.Grainline.Contains(pp.Name)) continue;
            var sp = ToScreen(v + off);
            var isSel = ed.IsPointSelected(pp.Name);
            var r = isSel ? 5.5 : 4;
            var brush = isSel ? P.Accent : pp.IsConstruction ? P.ConstructionPoint : P.PatternPoint;
            if (pp.IsConstruction) ctx.DrawRectangle(brush, null, new Rect(sp.X - r, sp.Y - r, 2 * r, 2 * r));
            else ctx.DrawEllipse(brush, P.PointOutline, sp, r, r);
            if (ed.ShowPointNames)
                DrawText(ctx, pp.Name, sp + new Point(7, -16), 11, isSel ? brush : P.PointLabel, bold: isSel);
        }

        // the points the selected one is calculated from, on whatever piece they lie
        foreach (var (owner, name) in ed.ReferencedPoints)
            if (_shown?.Piece(owner) is { } other && other.Points.TryGetValue(name, out var rp) && other.Source.FindPoint(name) is { IsHidden: false })
                ctx.DrawEllipse(null, P.ReferencePen, ToScreen(rp + Place(other.Source)), 9, 9);

        if (_pointDrag is { } drag && LivePattern != null && piece.Source.Id == drag.PieceId) DrawDragged(ctx, ed, piece, drag, off);
        else if (_drag == DragMode.None && !ed.HasEdgeGroup && ed.SelectedEdgeIndex >= 0 && ed.SelectedEdgeIndex < piece.Source.Outline.Count)
            DrawEdgeLength(ctx, piece, piece.Source.Outline[ed.SelectedEdgeIndex], off);
    }

    /// <summary>The outline as it was before the drag.</summary>
    private void DrawGhost(DrawingContext ctx, EditorViewModel ed)
    {
        if (_pointDrag == null || ed.Evaluated.Piece(_pointDrag.PieceId) is not { } before) return;
        var off = Layout(before.Source);
        foreach (var e in before.Edges) ctx.DrawGeometry(null, P.GhostPen, Polyline(e.Points.Select(p => p + off), false));
        if (before.Points.TryGetValue(_pointDrag.Primary, out var start) && _drag == DragMode.Point) ctx.DrawEllipse(null, P.GhostPen, ToScreen(start + off), 4, 4);
    }

    /// <summary>Guide lines, coordinates and the lengths of the edges being changed.</summary>
    private void DrawDragged(DrawingContext ctx, EditorViewModel ed, EvaluatedPiece piece, PointDrag drag, Vec2 off)
    {
        DrawGuides(ctx, drag.Place, off);
        var changing = _drag == DragMode.Edge
            ? piece.Source.Outline.Where(s => (drag.Holds(s.From) || drag.Holds(s.To)) && !(ed.HasSelectedEdge && drag.Holds(s.From) && drag.Holds(s.To) && !ed.SelectedEdgeIndexes.Contains(piece.Source.Outline.IndexOf(s))))
            : piece.Source.Outline.Where(s => s.From == drag.Primary || s.To == drag.Primary || s.Control1 == drag.Primary || s.Control2 == drag.Primary);
        foreach (var edge in changing.ToList()) DrawEdgeLength(ctx, piece, edge, off);
        var at = drag.Place.At;
        var held = _drag == DragMode.Edge ? _lastPointer : ToScreen(at + off);
        var by = Loc.Numbers($"Δ {drag.Delta.X:+0.0#;-0.0#;0}; {drag.Delta.Y:+0.0#;-0.0#;0}");
        List<string> lines = _drag == DragMode.Edge ? [by] : [Loc.Numbers($"{at.X:0.0#}; {at.Y:0.0#}"), by];
        if (drag.KeptOnFold) lines.Add(Loc.Instance["AlongFold"]);
        DrawLabel(ctx, lines, held);
    }

    /// <summary>Lines to the points a place is in line with.</summary>
    private void DrawGuides(DrawingContext ctx, SnapPlace place, Vec2 off)
    {
        var at = ToScreen(place.At + off);
        foreach (var target in new[] { place.AlignedX, place.AlignedY })
        {
            if (target is not { } t || Vector.Distance(ToScreen(t + off), at) < 2) continue;
            var other = ToScreen(t + off);
            var further = at - other;
            further *= 14 / Math.Sqrt(further.X * further.X + further.Y * further.Y);
            ctx.DrawLine(P.GuidePen, other, at + further);
            ctx.DrawEllipse(null, P.GuidePen, other, 6, 6);
        }
    }

    /// <summary>"25,9 cm · Tył 24,1 → +1,8 ⚠": an edge and what it is sewn to; just its length when it is not sewn.</summary>
    private string EdgeText(EvaluatedPiece piece, EvaluatedSegment edge)
    {
        var own = Loc.Numbers($"{edge.Length:0.0} cm");
        if (_shown == null || SeamCheck.Partner(_shown, piece.Source.Id, piece.Source.Outline.IndexOf(edge.Source)) is not { } to) return own;
        var other = $"{to.Partner} {Loc.Numbers($"{to.Other:0.0}")} → {Loc.Numbers($"{to.Difference:+0.0;-0.0;0.0}")} {(to.Fits ? "✓" : "⚠")}";
        // the seam has more edges on this side, or goes round the whole garment
        return Math.Abs(to.Own - edge.Length) < 0.06 ? $"{own} · {other}" : $"{own}\n{Loc.Numbers($"{to.Own:0.0}")} · {other}";
    }

    /// <summary>A text box moved so that all of it is inside the canvas.</summary>
    private Rect InView(Rect box) => new(new Point(
        Math.Clamp(box.X, 4, Math.Max(4, Bounds.Width - box.Width - 4)), Math.Clamp(box.Y, 4, Math.Max(4, Bounds.Height - box.Height - 4))), box.Size);

    /// <summary>"14,0 cm" in the middle of an edge; beside it when the edge is short.</summary>
    private void DrawEdgeLength(DrawingContext ctx, EvaluatedPiece piece, Segment edge, Vec2 off)
    {
        if (piece.Edges.FirstOrDefault(e => e.Source == edge) is not { Points.Count: > 1 } e) return;
        var ft = new FormattedText(EdgeText(piece, e), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiFont, 11, P.Ink);
        _edgeTexts.Add(EdgeText(piece, e));
        var half = e.Length / 2;
        var middle = e.Points[0];
        var along = new Vec2(1, 0);
        for (var i = 0; i + 1 < e.Points.Count; i++)
        {
            var step = Vec2.Distance(e.Points[i], e.Points[i + 1]);
            if (step >= half && step > 0)
            {
                middle = Vec2.Lerp(e.Points[i], e.Points[i + 1], half / step);
                along = (e.Points[i + 1] - e.Points[i]) / step;
                break;
            }
            half -= step;
        }
        var size = new Size(ft.Width + 10, ft.Height + 4);
        var at = ToScreen(middle + off);
        // how much of the edge the text covers
        var covers = Math.Abs(along.X) * size.Width + Math.Abs(along.Y) * size.Height;
        if (e.Length * _scale < covers + 24)
        {
            var inside = piece.SeamLine.Count >= 3 && Core.Geometry.Polygon.Contains(piece.SeamLine, middle + along.Perp * 0.05) ? along.Perp : along.Perp * -1;
            at += new Point(inside.X * (size.Width / 2 + 8), inside.Y * (size.Height / 2 + 8));
        }
        var box = InView(new Rect(at.X - size.Width / 2, at.Y - size.Height / 2, size.Width, size.Height));
        while (_edgeLabels.FirstOrDefault(l => l.Intersects(box)) is { Height: > 0 } taken && taken.Bottom + size.Height + 7 < Bounds.Height)
            box = new Rect(box.X, taken.Bottom + 3, size.Width, size.Height);
        _edgeLabels.Add(box);
        ctx.DrawRectangle(P.LabelBack, P.EdgeLabelPen, box, 4, 4);
        ctx.DrawText(ft, new Point(box.X + 5, box.Y + 2));
    }

    /// <summary>A notch as it is printed; on the seam line when the allowance is not shown.</summary>
    private static (Vec2 From, Vec2 To)? Notch(EvaluatedPiece piece, string point, bool allowance)
    {
        if (allowance) return PatternRenderer.NotchLine(piece, point);
        if (!piece.Points.TryGetValue(point, out var p) || piece.SeamLine.Count < 3) return null;
        var (at, outward) = PatternRenderer.ClosestOnPolygon(piece.SeamLine, p);
        return (at, at - outward * 0.6);
    }

    /// <summary>Name and number of copies, beside the grain line when there is room.</summary>
    private void DrawPieceName(DrawingContext ctx, EvaluatedPiece piece, Vec2 off)
    {
        var size = Math.Clamp(_scale * 1.2, 9, 22);
        FormattedText Text(string text, double height, FontWeight weight, IBrush brush) =>
            new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(UiFont.FontFamily, FontStyle.Normal, weight), height, brush);
        var name = Text(piece.Source.Name, size, FontWeight.SemiBold, P.Ink);
        var cut = Text($"{piece.Source.CutCount}×" + (piece.Source.CutOnFold ? " ⟂" : ""), size * 0.7, FontWeight.Normal, P.Ink);
        var (width, height) = (Math.Max(name.Width, cut.Width), name.Height + cut.Height);
        var centre = PatternRenderer.LabelPoint(piece);
        // BesideGrain counts from the first line of writing, a third of the height above the middle
        var third = new Vec2(0, height / _scale * 0.3);
        centre = PatternRenderer.BesideGrain(piece, default, centre - third, width / _scale, height / _scale, false) + third;
        var at = ToScreen(centre + off);
        var box = new Rect(at.X - width / 2 - 3, at.Y - height / 2, width + 6, height);
        if (CrossesGrain(piece, off, box)) ctx.DrawRectangle(P.LabelBack, null, box, 4, 4);
        ctx.DrawText(name, new Point(at.X - name.Width / 2, box.Y));
        ctx.DrawText(cut, new Point(at.X - cut.Width / 2, box.Y + name.Height));
    }

    private bool CrossesGrain(EvaluatedPiece piece, Vec2 off, Rect box) =>
        piece.Source.Grainline.Count == 2 && piece.Points.TryGetValue(piece.Source.Grainline[0], out var a) && piece.Points.TryGetValue(piece.Source.Grainline[1], out var b)
        && Enumerable.Range(0, 41).Any(i => box.Contains(ToScreen(Vec2.Lerp(a, b, i / 40.0) + off)));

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

    private void DrawEmbroidery(DrawingContext ctx, Project project, Embroidery emb)
    {
        var piece = project.FindPiece(emb.PieceId);
        if (piece == null) return;
        var off = Place(project == Editor?.Project ? piece : Editor?.Project.FindPiece(piece.Id) ?? piece);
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

    /// <summary>A frame round the notion picked, and the ends of a long one, which can be dragged on their own.</summary>
    private void DrawNotionSelection(DrawingContext ctx, EditorViewModel ed, Accessory acc)
    {
        if (ed.Project.FindPiece(acc.PieceId) is not { } piece) return;
        if (IsLong(acc) && AccessoryGeometry.Line(ed.Project, acc) is var (a, b))
        {
            foreach (var end in new[] { a, b }) ctx.DrawRectangle(P.Halo, P.SelectedCutPen, new Rect(ToScreen(end + Place(piece)) - new Vector(5, 5), new Size(10, 10)));
            return;
        }
        var r = Math.Max(4, acc.Size / 2 * _scale) + 4;
        foreach (var at in AccessoryGeometry.Positions(ed.Project, acc).Select(p => ToScreen(p + Place(piece))))
            if (acc.Type is AccessoryTypes.Patch or AccessoryTypes.Label) ctx.DrawRectangle(null, P.SelectedCutPen, new Rect(at - new Vector(r, r * 0.8), new Size(2 * r, 1.6 * r)));
            else ctx.DrawEllipse(null, P.SelectedCutPen, at, r, r);
    }

    private void DrawMovedNotion(DrawingContext ctx, NotionDrag drag)
    {
        if (Editor?.Project.FindPiece(drag.Notion.PieceId) is not { } piece) return;
        DrawGuides(ctx, drag.Place, Layout(piece));
        var at = drag.Place.At;
        DrawLabel(ctx, [Loc.Numbers($"{at.X:0.0#}; {at.Y:0.0#}"), Loc.Numbers($"Δ {drag.Delta.X:+0.0#;-0.0#;0}; {drag.Delta.Y:+0.0#;-0.0#;0}")], ToScreen(at + Layout(piece)));
    }

    private void DrawAccessory(DrawingContext ctx, Project project, Accessory acc)
    {
        var piece = project.FindPiece(acc.PieceId);
        if (piece == null) return;
        var positions = AccessoryGeometry.Positions(project, acc);
        if (positions.Count == 0) return;
        var off = Place(project == Editor?.Project ? piece : Editor?.Project.FindPiece(piece.Id) ?? piece);
        var color = new SolidColorBrush(Color.Parse(acc.Color));
        var outline = P.AccessoryOutline;
        var r = acc.Size / 2 * _scale;
        switch (acc.Type)
        {
            case AccessoryTypes.Zipper or AccessoryTypes.Ribbon or AccessoryTypes.Fringe or AccessoryTypes.Lace or AccessoryTypes.Drawstring
                when AccessoryGeometry.Line(project, acc) is var (a, b):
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
}
