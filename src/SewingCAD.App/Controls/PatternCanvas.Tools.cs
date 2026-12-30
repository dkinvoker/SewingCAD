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

/// <summary>What the tools show on top of the pattern.</summary>
public sealed partial class PatternCanvas
{
    private IEnumerable<Vec2>? EdgeOnCanvas((string Piece, int Edge) edge)
    {
        if (_shown?.Piece(edge.Piece) is not { } piece || edge.Edge < 0 || edge.Edge >= piece.Source.Outline.Count) return null;
        var source = piece.Source.Outline[edge.Edge];
        return piece.Edges.FirstOrDefault(e => e.Source == source)?.Points.Select(p => p + Place(piece.Source));
    }

    private void DrawSeams(DrawingContext ctx, EditorViewModel ed)
    {
        void Draw((string, int) edge, IPen pen)
        {
            if (EdgeOnCanvas(edge) is { } points) ctx.DrawGeometry(null, pen, Polyline(points, false));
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
                DrawLabel(ctx, [Loc.Numbers($"{piece.Source.Name} {source.From}–{source.To}: {edge.Length:0.0} cm"), $"{source.From}.len"], hoverAt);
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
        var lines = new List<string> { Loc.Numbers($"{Vec2.Distance(start.At, end.At):0.0} cm"), Loc.Numbers($"↔ {Math.Abs(d.X):0.0}   ↕ {Math.Abs(d.Y):0.0}") };
        if (start.Piece != null && start.Piece.Source.Id == end.Piece?.Source.Id)
        {
            var m = PatternMeasure.Between(end.Piece, start.At - Layout(end.Piece.Source), end.At - Layout(end.Piece.Source));
            if (m.Along is { } along && along - m.Straight > 0.05) lines.Add(Loc.Instance.Format("MeasureAlong", Loc.Numbers($"{along:0.0}")));
            if (m.AlongOther is { } other) lines.Add(Loc.Instance.Format("MeasureAlongOther", Loc.Numbers($"{other:0.0}")));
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

    private void DrawSpot(DrawingContext ctx, MeasureSpot spot) =>
        ctx.DrawEllipse(spot.Piece != null ? P.LabelBack : null, P.MeasurePen, ToScreen(spot.At), 4.5, 4.5);

    /// <summary>A small text box next to a place, kept inside the canvas and off the lengths of edges.</summary>
    private void DrawLabel(DrawingContext ctx, IReadOnlyList<string> lines, Point at)
    {
        MeasureText = string.Join("\n", lines);
        var ft = new FormattedText(MeasureText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiFont, 12, P.Ink);
        var size = new Size(ft.Width + 14, ft.Height + 8);
        var (right, below, left, above) = (at.X + 14, at.Y + 14, at.X - 14 - size.Width, at.Y - 14 - size.Height);
        var places = new[] { (right, below), (right, above), (left, below), (left, above) }.Select(p => InView(new Rect(new Point(p.Item1, p.Item2), size))).ToList();
        var box = places.FindIndex(p => !_edgeLabels.Any(l => l.Intersects(p))) is >= 0 and var i ? places[i] : places[0];
        ctx.DrawRectangle(P.LabelBack, P.MeasurePen, box, 4, 4);
        ctx.DrawText(ft, new Point(box.X + 7, box.Y + 4));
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

    // ---------------------------------------------------------------- pen

    /// <summary>Where a click lands in the coordinates of the selected piece: in line with its points or on a round number.</summary>
    private SnapPlace PlaceFor(Point screen, bool fromPrevious = false)
    {
        if (Editor?.CurrentEvaluated is not { } piece) return new SnapPlace(ToWorld(screen));
        var handles = ProjectEditor.CurveHandles(piece.Source);
        var targets = piece.Source.Points.Where(p => !p.IsHidden && !handles.Contains(p.Name) && piece.Points.ContainsKey(p.Name)).Select(p => piece.Points[p.Name]).ToList();
        Vec2? from = fromPrevious && _pen.Previous != null && piece.Points.TryGetValue(_pen.Previous, out var v) ? v : null;
        return new Snapper(targets, SnapReach / _scale, GridStep).Snap(ToWorld(screen) - Layout(piece.Source), from, _shiftDown, _ctrlDown, fromPrevious ? _pen.Length : null);
    }

    private void DrawPlace(DrawingContext ctx, SnapPlace place, Vec2 off)
    {
        DrawGuides(ctx, place, off);
        ctx.DrawEllipse(P.LabelBack, P.PenPreview, ToScreen(place.At + off), 3.5, 3.5);
    }

    /// <summary>The next edge: from the last point to where a click would put the new one, with its length and slope.</summary>
    private void DrawPen(DrawingContext ctx, EditorViewModel ed)
    {
        if (ed.CurrentEvaluated is not { } piece || _hover is not { } pointer) return;
        var off = Layout(piece.Source);
        Vec2? from = _pen.Previous != null && piece.Points.TryGetValue(_pen.Previous, out var pv) ? pv : null;
        if (_drag == DragMode.PenHandle)
        {
            if (from is { } a) DrawPenEdge(ctx, a, _penWorld, _penIn, off);
            foreach (var handle in new[] { _penIn, _penOut })
            {
                if (handle is not { } h) continue;
                ctx.DrawLine(P.ControlPen, ToScreen(_penWorld + off), ToScreen(_penWorld + h + off));
                ctx.DrawEllipse(P.Halo, P.ControlPen, ToScreen(_penWorld + h + off), 4, 4);
            }
            return;
        }

        // an existing outline: the pen adds points to its edges
        if (from == null && (_hoverEdge >= 0 || piece.Source.Outline.Count > 0)) return;
        var hit = _pen.Length == null ? HitPoint(pointer, handles: false)?.Point : null;
        var place = hit != null ? new SnapPlace(piece.Points[hit]) : PlaceFor(pointer, fromPrevious: true);
        if (hit == null) DrawPlace(ctx, place, off);
        if (hit != null && hit == _pen.First && _pen.Previous != null) ctx.DrawEllipse(null, P.CloseHintPen, ToScreen(place.At + off), 9, 9);
        if (from is not { } start) return;
        var closes = hit != null && hit == _pen.First && hit != _pen.Previous;
        if (_pen.Outgoing is { } leaving)
        {
            ctx.DrawLine(P.ControlPen, ToScreen(start + off), ToScreen(start + leaving + off));
            ctx.DrawEllipse(P.Halo, P.ControlPen, ToScreen(start + leaving + off), 4, 4);
        }
        DrawPenEdge(ctx, start, place.At, closes ? _pen.FirstOutgoing * -1 : null, off);
        if (PenEdge is { Count: > 2 } curve && _pen.Typed == "")
        {
            // a curve has a length but no slope
            DrawLabel(ctx, [Loc.Numbers($"{Core.Geometry.Polygon.Length(curve, false):0.0} cm")], pointer);
            return;
        }
        var slope = Loc.Numbers($"{Snapper.Slope(start, place.At):0}°");
        DrawLabel(ctx, [_pen.Typed != "" ? $"{_pen.Typed.Replace(".", Loc.Instance.Culture.NumberFormat.NumberDecimalSeparator)} cm · {slope}  ↵"
            : Loc.Numbers($"{Vec2.Distance(start, place.At):0.0} cm · {slope}")], pointer);
    }

    /// <summary>The edge that letting go of the button would make.</summary>
    private void DrawPenEdge(DrawingContext ctx, Vec2 a, Vec2 b, Vec2? incoming, Vec2 off)
    {
        PenEdge = PenDraft.Curve(a, _pen.Outgoing, b, incoming) is var (c1, c2)
            ? Enumerable.Range(0, 33).Select(i => Core.Geometry.Bezier.Cubic(a, c1, c2, b, i / 32.0)).ToList() : [a, b];
        ctx.DrawGeometry(null, P.PenPreview, Polyline(PenEdge.Select(p => p + off), false));
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>The shape that "Create" makes now, with its finished size.</summary>
    private void DrawShape(DrawingContext ctx, EditorViewModel ed)
    {
        if (ed.ShapePreview is not { } piece || ed.ShapePlace is not { } off) return;
        ctx.DrawGeometry(P.MarqueeFill, P.ShapePen, Polyline(piece.SeamLine.Select(p => p + off), true));
        if (piece.Source.CutOnFold)
        {
            ctx.DrawGeometry(null, P.GhostPen, Polyline(piece.SeamLine.Select(p => new Vec2(-p.X, p.Y) + off), true));
            foreach (var e in piece.Edges.Where(e => e.Source.IsFold)) ctx.DrawGeometry(null, P.FoldPen, Polyline(e.Points.Select(p => p + off), false));
        }
        var box = Core.Geometry.Rect.FromPoints(piece.SeamLine);
        var width = box.Width * (piece.Source.CutOnFold ? 2 : 1);
        DrawLabel(ctx, [Loc.Numbers($"{width:0.0#} × {box.Height:0.0#} cm")], ToScreen(new Vec2(box.Right, box.Bottom) + off));
    }
}
