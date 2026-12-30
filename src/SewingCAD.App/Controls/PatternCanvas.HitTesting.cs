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

    private (Piece Piece, string Point)? HitPoint(Point screen, bool handles = true) =>
        HitPoints(screen, handles) is [var nearest, ..] ? (Editor!.CurrentPiece!, nearest) : null;

    /// <summary>Points of the selected piece under the pointer, the nearest first; of those in the same place a curve handle is last.</summary>
    private List<string> HitPoints(Point screen, bool withHandles = true)
    {
        if (Editor is not { CurrentEvaluated: { } piece }) return [];
        var off = Layout(piece.Source);
        var handles = ProjectEditor.CurveHandles(piece.Source);
        var found = new List<(string Name, double Away, bool Handle)>();
        foreach (var pp in piece.Source.Points)
        {
            var handle = handles.Contains(pp.Name) || piece.Source.Grainline.Contains(pp.Name);
            if (pp.IsHidden || (handle ? !withHandles : pp.IsConstruction && !Editor.ShowConstruction)) continue;
            if (!piece.Points.TryGetValue(pp.Name, out var v)) continue;
            var s = ToScreen(v + off);
            if (Math.Abs(s.X - screen.X) <= 8 && Math.Abs(s.Y - screen.Y) <= 8) found.Add((pp.Name, Vector.Distance(s, screen), handle));
        }
        // closer than 3 px to each other they cannot be told apart by aiming
        return found.OrderBy(f => f.Away + (f.Handle ? 3 : 0)).Select(f => f.Name).ToList();
    }

    /// <summary>The notch of the selected piece whose mark is under the pointer (its point may lie further inside).</summary>
    private string? HitNotch(Point screen)
    {
        if (Editor is not { CurrentEvaluated: { } piece } ed) return null;
        var w = ToWorld(screen) - Layout(piece.Source);
        return piece.Source.Notches.Select(n => (Name: n, Mark: Notch(piece, n, ed.ShowSeamAllowance)))
            .Where(n => n.Mark is var (from, to) && Away(w, [from, to]) <= 5 / _scale)
            .OrderBy(n => Away(w, [n.Mark!.Value.From, n.Mark.Value.To])).FirstOrDefault().Name;
    }

    /// <summary>
    /// A button, zip or other notion under the pointer; those of the selected piece win. With <paramref name="onlySpots"/> only small ones
    /// and the ends of long ones: the rest of a zip lies on an edge that has to stay within reach.
    /// </summary>
    private (Accessory Notion, NotionPart Part, Vec2 At)? HitNotion(Point screen, bool onlySpots)
    {
        if (Editor is not { ShowAccessories: true } ed) return null;
        var world = ToWorld(screen);
        foreach (var acc in ed.Project.Accessories.AsEnumerable().Reverse().OrderByDescending(a => a.PieceId == ed.CurrentPiece?.Id))
        {
            if (ed.Project.FindPiece(acc.PieceId) is not { } piece) continue;
            var w = world - Layout(piece);
            if (IsLong(acc) && AccessoryGeometry.Line(ed.Project, acc) is var (a, b))
            {
                if (onlySpots && acc == ed.SelectedNotion)
                    foreach (var (end, part) in new[] { (a, NotionPart.Start), (b, NotionPart.End) })
                        if (Vec2.Distance(w, end) <= 8 / _scale) return (acc, part, end);
                if (!onlySpots && Away(w, [a, b]) <= Math.Max(5 / _scale, (acc.Type == AccessoryTypes.Zipper ? 0.8 : acc.Size) / 2)) return (acc, NotionPart.Whole, a);
                continue;
            }
            var flat = acc.Type is AccessoryTypes.Patch or AccessoryTypes.Label;
            if (flat == onlySpots) continue;
            var (halfWidth, halfHeight) = (acc.Size / 2, acc.Size / 2 * (acc.Type == AccessoryTypes.Label ? 0.4 : flat ? 0.7 : 1));
            var least = 7 / _scale;
            foreach (var at in AccessoryGeometry.Positions(ed.Project, acc))
                if (Math.Abs(w.X - at.X) <= Math.Max(least, halfWidth) && Math.Abs(w.Y - at.Y) <= Math.Max(least, halfHeight)) return (acc, NotionPart.Whole, at);
        }
        return null;
    }

    private static bool IsLong(Accessory acc) => acc.Type is AccessoryTypes.Zipper or AccessoryTypes.Ribbon or AccessoryTypes.Fringe or AccessoryTypes.Lace or AccessoryTypes.Drawstring;

    /// <summary>The line inside the selected piece under the pointer.</summary>
    private Segment? HitLine(Point screen)
    {
        if (Editor?.CurrentEvaluated is not { } piece) return null;
        var w = ToWorld(screen) - Layout(piece.Source);
        return piece.InternalLines.Where(l => Away(w, l.Points) <= 6 / _scale).OrderBy(l => Away(w, l.Points)).FirstOrDefault()?.Source;
    }

    /// <summary>The arrow of the grain line of the selected piece is under the pointer.</summary>
    private bool HitGrain(Point screen) =>
        Editor?.CurrentEvaluated is { Source.Grainline: [var one, var two] } piece && piece.Points.TryGetValue(one, out var a) && piece.Points.TryGetValue(two, out var b)
        && Away(ToWorld(screen) - Layout(piece.Source), [a, b]) <= 5 / _scale;

    private static double Away(Vec2 p, IReadOnlyList<Vec2> line)
    {
        var best = double.MaxValue;
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var ab = line[i + 1] - line[i];
            var l2 = Vec2.Dot(ab, ab);
            best = Math.Min(best, Vec2.Distance(p, line[i] + ab * (l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], ab) / l2, 0, 1))));
        }
        return best;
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
