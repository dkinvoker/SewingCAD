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

/// <summary>What is under the pointer.</summary>
public sealed partial class PatternCanvas
{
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
        var handles = ProjectEditor.CurveHandles(piece.Source);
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
}
