using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>The grain line of a drawn piece.</summary>
public static partial class ProjectEditor
{
    /// <summary>
    /// Draws the grain line inside the piece, replacing the one it has: upright, or parallel to an outline edge (from end to end
    /// when it is a curve). Its two ends are formulas of the corners, so it stays inside and parallel in every size.
    /// </summary>
    public static void SetGrain(Project p, string pieceIdOrName, int? alongEdge = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (alongEdge is { } wanted) RequireEdge(piece, wanted);
        var made = RequireEvaluated(p, piece);
        var corners = piece.Outline.Select(s => s.From).Distinct().Select(n => (Name: n, At: made.Points[n])).ToList();
        var edge = alongEdge is { } i ? piece.Outline[i] : null;
        var along = edge == null ? new Vec2(0, 1) : (made.Points[edge.To] - made.Points[edge.From]);
        if (along.Length < 0.5) throw new EditException(CoreText.T("This edge is too short to give a direction"));
        var unit = along.Normalized;

        // the place with the longest free line through it, the middle when it is nearly as good
        var box = Rect.FromPoints(made.SeamLine);
        var best = (Room: 0.0, Fx: 0.5, Fy: 0.5, Back: 0.0, On: 0.0);
        foreach (var fx in new[] { 0.5, 0.4, 0.6, 0.3, 0.7, 0.2, 0.8 })
        foreach (var fy in new[] { 0.5, 0.4, 0.6, 0.3, 0.7 })
        {
            var at = new Vec2(box.X + box.Width * fx, box.Y + box.Height * fy);
            if (!Polygon.Contains(made.SeamLine, at)) continue;
            double Free(Vec2 way)
            {
                var d = 0.0;
                while (d < 300 && Polygon.Contains(made.SeamLine, at + way * (d + 0.5))) d += 0.5;
                return d;
            }
            var (on, back) = (Free(unit), Free(unit * -1));
            if (on + back > best.Room * 1.15 + 0.01) best = (on + back, fx, fy, back, on);
        }
        if (best.Room < 0.5) throw new EditException(CoreText.T("There is no room for a grain line in this piece"));

        var (left, right) = (corners.MinBy(c => c.At.X), corners.MaxBy(c => c.At.X));
        var (top, bottom) = (corners.MinBy(c => c.At.Y), corners.MaxBy(c => c.At.Y));
        var middle = new Vec2(box.X + box.Width * best.Fx, box.Y + box.Height * best.Fy) + unit * ((best.On - best.Back) / 2);
        var half = Math.Min(best.Room * 0.35, 30);
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static string Between((string Name, Vec2 At) a, (string Name, Vec2 At) b, char axis, double at)
        {
            var (from, to) = axis == 'x' ? (a.At.X, b.At.X) : (a.At.Y, b.At.Y);
            return $"{a.Name}.{axis} + ({b.Name}.{axis} - {a.Name}.{axis})*{N((at - from) / Math.Max(1e-6, to - from))}";
        }
        string x1, y1, x2, y2;
        if (edge == null)
        {
            x1 = x2 = Between(left, right, 'x', middle.X);
            (y1, y2) = (Between(top, bottom, 'y', middle.Y - half), Between(top, bottom, 'y', middle.Y + half));
        }
        else
        {
            var share = N(Math.Max(0.001, half / along.Length));
            string End(char axis, string sign) => $"{(axis == 'x' ? Between(left, right, 'x', middle.X) : Between(top, bottom, 'y', middle.Y))} {sign} ({edge.To}.{axis} - {edge.From}.{axis})*{share}";
            // the arrow is drawn from the top down
            var (first, second) = unit.Y < 0 ? ("+", "-") : ("-", "+");
            (x1, y1, x2, y2) = (End('x', first), End('y', first), End('x', second), End('y', second));
        }

        var old = piece.Grainline.ToList();
        piece.Grainline.Clear();
        foreach (var name in old.Distinct())
            if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
        var one = NextPointName(piece, "G");
        SetPoint(p, piece.Id, one, x1, y1, construction: true);
        var two = NextPointName(piece, "G");
        SetPoint(p, piece.Id, two, x2, y2, construction: true);
        piece.Grainline.AddRange([one, two]);
    }
}
