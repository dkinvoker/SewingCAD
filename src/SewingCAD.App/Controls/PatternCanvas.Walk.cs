using Avalonia;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;
using Rect = Avalonia.Rect;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Walking a seam: the second piece is laid against the first and slides along its edge.</summary>
public sealed partial class PatternCanvas
{
    /// <summary>The first piece and every place the second one passes.</summary>
    private Core.Geometry.Rect? WalkBounds()
    {
        if (Editor?.Walk is not { } walk) return null;
        var off = Layout(walk.A.Source);
        return Core.Geometry.Rect.FromPoints(Enumerable.Range(0, 5).Select(i => walk.LengthA * i / 4).Concat(walk.Joints.SelectMany(j => new[] { j - 0.01, j + 0.01 }))
            .SelectMany(at => walk.TouchingB(at).SeamLine.Select(walk.Carry(at))).Concat(walk.A.SeamLine).Select(q => q + off).ToList());
    }

    /// <summary>The place of the first edge nearest to the pointer; it catches on notches.</summary>
    private void SlideWalk(EditorViewModel ed, Point screen)
    {
        if (ed.Walk is not { } walk) return;
        var at = walk.Nearest(ToWorld(screen) - Layout(walk.A.Source));
        var stops = walk.NotchesA.Select(n => n.At).Concat(walk.NotchesB.Select(n => walk.OnFirst(n.At))).Concat(walk.Joints).Append(0).Append(walk.LengthA);
        var stop = stops.MinBy(s => Math.Abs(s - at));
        ed.WalkAt = !_ctrlDown && Math.Abs(stop - at) * _scale < SnapReach ? stop : Math.Round(at, 1);
        InvalidateVisual();
    }

    private void DrawWalk(DrawingContext ctx, SeamWalk walk, double at)
    {
        var off = Layout(walk.A.Source);
        var carry = walk.Carry(at);
        Vec2 B(Vec2 q) => carry(q) + off;
        // of several pieces the one that touches here
        var second = walk.TouchingB(at);

        ctx.DrawGeometry(P.MarqueeFill, null, Polyline(second.SeamLine.Select(B), true));
        foreach (var edge in second.Edges) ctx.DrawGeometry(null, P.GhostPen, Polyline(edge.Points.Select(B), false));
        for (var i = 0; i < second.Edges.Count; i++)
            if (walk.IsSewn(false, second, i)) ctx.DrawGeometry(null, P.SeamSideB, Polyline(second.Edges[i].Points.Select(B), false));
        for (var i = 0; i < walk.A.Edges.Count; i++)
            if (walk.IsSewn(true, walk.A, i)) ctx.DrawGeometry(null, P.SeamSideA, Polyline(walk.A.Edges[i].Points.Select(q => q + off), false));

        // notches of both edges: a ring where they meet, orange where they miss each other
        foreach (var n in walk.NotchesA) DrawWalkNotch(ctx, ToScreen(walk.TouchA(n.At).At + off), n);
        foreach (var n in walk.NotchesB.Where(n => walk.Touches(n.At, at))) DrawWalkNotch(ctx, ToScreen(B(walk.PlaceOnB(n.At))), n);

        var touch = ToScreen(walk.TouchA(at).At + off);
        ctx.DrawEllipse(P.Halo, P.MeasurePen, touch, 6, 6);
        var lines = new List<string> { Loc.Instance.Format("WalkHere", Loc.Numbers($"{at:0.0}")) };
        if (walk.PiecesB.Count > 1) lines.Insert(0, second.Source.Name);
        if (walk.NotchesA.Concat(walk.NotchesB).Where(n => !n.Meets && n.Other != null).Select(n => Math.Abs(n.Drift)).DefaultIfEmpty(0).Max() is > 0 and var miss)
            lines.Add(Loc.Instance.Format("WalkNotchesMiss", Loc.Numbers($"{miss:0.0}")));
        lines.Add(walk.HasOverlap ? Loc.Instance.Format("WalkOverlap", Loc.Numbers($"{walk.Drift:0.0}"), walk.Fits ? "✓" : "⚠")
            : walk.Eased ? Loc.Instance.Format("WalkEase", Loc.Numbers($"{walk.Drift:+0.0;-0.0;0.0}"), walk.Fits ? "✓" : "⚠")
            : Loc.Instance.Format("WalkDrift", Loc.Numbers($"{walk.Drift:+0.0;-0.0;0.0}"), walk.Fits ? "✓" : "⚠"));
        DrawLabel(ctx, lines, touch);
    }

    private void DrawWalkNotch(DrawingContext ctx, Point at, WalkNotch notch) =>
        ctx.DrawEllipse(P.Halo, notch.Meets ? P.CloseHintPen : new Pen(P.ConstructionPoint, 2.5), at, 4.5, 4.5);
}
