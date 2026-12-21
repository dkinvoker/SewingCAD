using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>A dart drawn on a piece: two internal lines from an outline edge to a common tip.</summary>
public sealed record Dart(int Edge, string LegA, string LegB, string Tip, double Width, double Depth);

/// <summary>Recognises darts drawn with internal lines.</summary>
public static class Darts
{
    public static List<Dart> Find(EvaluatedPiece piece)
    {
        var result = new List<Dart>();
        var lines = piece.InternalLines.Where(l => l.Source.Kind == SegmentKind.Line).Select(l => l.Source).ToList();
        for (var i = 0; i < lines.Count; i++)
        for (var j = i + 1; j < lines.Count; j++)
        {
            var (a, b) = (lines[i], lines[j]);
            var tip = a.From == b.From || a.From == b.To ? a.From : a.To == b.From || a.To == b.To ? a.To : null;
            if (tip == null) continue;
            var p1 = a.From == tip ? a.To : a.From;
            var p2 = b.From == tip ? b.To : b.From;
            if (p1 == p2 || !piece.Points.TryGetValue(p1, out var v1) || !piece.Points.TryGetValue(p2, out var v2) || !piece.Points.TryGetValue(tip, out var vt)) continue;
            var width = Vec2.Distance(v1, v2);
            var depth = Vec2.Distance((v1 + v2) / 2, vt);
            // legs of similar length, clearly longer than the opening is wide
            if (width < 0.2 || depth < width * 0.8) continue;
            double l1 = Vec2.Distance(v1, vt), l2 = Vec2.Distance(v2, vt);
            if (Math.Abs(l1 - l2) > 0.25 * Math.Max(l1, l2)) continue;
            for (var e = 0; e < piece.Edges.Count; e++)
            {
                if (Distance(piece.Edges[e].Points, v1) > 0.8 || Distance(piece.Edges[e].Points, v2) > 0.8) continue;
                result.Add(new Dart(e, p1, p2, tip, width, depth));
                break;
            }
        }
        return result;
    }

    /// <summary>Length of the edge once its darts are sewn.</summary>
    public static double SewnLength(EvaluatedPiece piece, int edge) =>
        piece.Edges[edge].Length - Find(piece).Where(d => d.Edge == edge).Sum(d => d.Width);

    private static double Distance(List<Vec2> line, Vec2 p)
    {
        var best = double.MaxValue;
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var d = line[i + 1] - line[i];
            var len2 = Vec2.Dot(d, d);
            var t = len2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], d) / len2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, line[i] + d * t));
        }
        return best;
    }
}
