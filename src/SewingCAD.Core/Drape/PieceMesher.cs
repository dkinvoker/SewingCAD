using System.Numerics;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Drape;

/// <summary>Triangulated pattern piece: an even triangle mesh inside the seam line.</summary>
public sealed class PieceMesh
{
    /// <summary>Rest shape in cm (folded pieces are halved in height).</summary>
    public required Vector2[] Rest { get; init; }
    /// <summary>Piece coordinates (cm) for texturing and overlays.</summary>
    public required Vector2[] Uv { get; init; }
    public required int[] Indices { get; init; }
    /// <summary>For every outline edge: the boundary vertices along it, from its start to its end (corners included).</summary>
    public required int[][] EdgeVertices { get; init; }
    /// <summary>Arc length (cm, rest shape) of each vertex along its edge, parallel to <see cref="EdgeVertices"/>.</summary>
    public required float[][] EdgeArc { get; init; }
    /// <summary>Vertex pairs along the two legs of every dart: the wedge between them is cut out and the pairs are sewn together.</summary>
    public (int A, int B)[][] Darts { get; init; } = [];
    public int BoundaryCount { get; init; }
    public int VertexCount => Rest.Length;
}

/// <summary>A dart as the mesher needs it: both legs from the mouth (or the upper tip) to the lower tip.</summary>
internal sealed class SewnDart
{
    /// <summary>Outline edge with the mouth, -1 for a dart inside the piece.</summary>
    public int Edge { get; private init; } = -1;
    /// <summary>Where the mouth begins and ends along that edge, cm.</summary>
    public double From { get; private init; }
    public double To { get; private init; }
    public required Vec2[] LegA { get; init; }
    public required Vec2[] LegB { get; init; }
    public int MouthA { get; set; }
    public int MouthB { get; set; }

    public static List<SewnDart> Of(EvaluatedPiece piece)
    {
        var result = new List<SewnDart>();
        bool Apart(Vec2[] shape) => shape.All(q => Polygon.Contains(piece.SeamLine, q)) &&
            !result.Any(d => d.LegA.Concat(d.LegB).Any(q => Polygon.Contains(shape, q)) || shape.Any(q => Polygon.Contains([.. d.LegA, .. d.LegB.Reverse()], q)));
        foreach (var d in Darts.Find(piece))
        {
            var line = piece.Edges[d.Edge].Points;
            var tip = piece.Points[d.Tip];
            var (a, b) = (Nearest(line, piece.Points[d.LegA]), Nearest(line, piece.Points[d.LegB]));
            var turned = a.S > b.S;
            if (turned) (a, b) = (b, a);
            if (a.S < 0.3 || b.S > piece.Edges[d.Edge].Length - 0.3 || b.S - a.S < 0.1 || !Apart([tip])) continue;
            if (result.Any(o => o.Edge == d.Edge && o.From < b.S + 0.3 && a.S < o.To + 0.3)) continue;
            result.Add(new SewnDart { Edge = d.Edge, From = a.S, To = b.S, LegA = [a.P, tip], LegB = [b.P, tip] });
        }
        foreach (var c in Darts.Diamonds(piece))
            if (Vec2.Distance(c[1], c[3]) > 0.1 && Apart(c)) result.Add(new SewnDart { LegA = [c[0], c[1], c[2]], LegB = [c[0], c[3], c[2]] });
        return result;
    }

    private static (double S, Vec2 P) Nearest(IReadOnlyList<Vec2> line, Vec2 p)
    {
        var best = (S: 0.0, P: line[0]);
        var (at, bestD) = (0.0, double.MaxValue);
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var d = line[i + 1] - line[i];
            var len = Vec2.Distance(line[i], line[i + 1]);
            var t = len < 1e-9 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], d) / (len * len), 0, 1);
            var q = line[i] + d * t;
            if (Vec2.Distance(p, q) < bestD) (bestD, best) = (Vec2.Distance(p, q), (at + t * len, q));
            at += len;
        }
        return best;
    }
}

/// <summary>Builds <see cref="PieceMesh"/>es: boundary sampled along each edge, a triangular lattice inside, Delaunay triangulation.</summary>
public static class PieceMesher
{
    /// <summary>The finest spacing narrow pieces are meshed with.</summary>
    private const double Finest = 0.45;

    /// <summary>Narrow pieces (bands, cuffs) need finer triangles to have a few rows across.</summary>
    private static double Fine(double spacing, double area, double perimeter, double coarser) =>
        Math.Min(spacing, Math.Max(Finest, (perimeter > 0 ? 2 * area / perimeter : spacing) / 2.5) * coarser);

    /// <summary>About how many vertices <see cref="Build"/> makes.</summary>
    public static double Estimate(EvaluatedPiece piece, double spacing, bool folded, double coarser)
    {
        var area = piece.Area * (folded ? 0.5 : 1);
        var perimeter = Polygon.Length(piece.SeamLine, true);
        var s = Fine(spacing, area, perimeter, coarser);
        return area / (0.866 * s * s) + perimeter / s / 2;
    }

    /// <param name="coarser">Factor on the spacing narrow pieces get, above 1 for very large garments.</param>
    public static PieceMesh? Build(EvaluatedPiece piece, double spacing, bool folded, double coarser = 1, CancellationToken cancel = default)
    {
        var edges = piece.Edges;
        if (edges.Count < 2) return null;
        var b = piece.Bounds;
        // work in the rest shape (folded pieces are halved in height); texture coordinates are mapped back
        Vec2 ToRest(Vec2 p) => folded ? new Vec2(p.X, b.Y + (p.Y - b.Y) * 0.5) : p;
        var restEdges = edges.Select(e => e.Points.Select(ToRest).ToList()).ToList();
        var perimeter = restEdges.Sum(e => Polygon.Length(e, false));
        var restArea = Math.Abs(Polygon.SignedArea(restEdges.SelectMany(e => e.Take(e.Count - 1)).ToList()));
        spacing = Fine(spacing, restArea, perimeter, coarser);

        // ---- boundary
        var uv = new List<Vector2>();
        var edgeVerts = new int[edges.Count][];
        var edgeArc = new float[edges.Count][];
        var cornerIndex = new int[edges.Count];
        // a folded band has no darts; the others lose the wedge that is sewn away
        var darts = folded ? [] : SewnDart.Of(piece);
        for (var e = 0; e < edges.Count; e++)
        {
            cornerIndex[e] = uv.Count;
            var pts = restEdges[e];
            var len = Polygon.Length(pts, false);
            uv.Add(V(pts[0]));
            // a tight curve (a neckline) needs more points to look round
            var step = pts.Count > 2 && Turn(pts) / (len / spacing) > 0.07 ? spacing * 0.6 : spacing;
            double from = 0;
            foreach (var d in darts.Where(d => d.Edge == e).OrderBy(d => d.From).Append(null))
            {
                var to = d?.From ?? len;
                var n = Math.Max(1, (int)Math.Round((to - from) / step));
                for (var k = 1; k < n; k++) uv.Add(V(PointAt(pts, from + (to - from) * k / n)));
                if (d == null) break;
                d.MouthA = uv.Count;
                uv.Add(V(d.LegA[0]));
                d.MouthB = uv.Count;
                uv.Add(V(d.LegB[0]));
                from = d.To;
            }
        }
        for (var e = 0; e < edges.Count; e++)
        {
            var start = cornerIndex[e];
            var end = e + 1 < edges.Count ? cornerIndex[e + 1] : cornerIndex[0];
            var list = new List<int>();
            for (var i = start; i < (e + 1 < edges.Count ? cornerIndex[e + 1] : uv.Count); i++) list.Add(i);
            list.Add(end);
            edgeVerts[e] = list.ToArray();
        }
        var boundaryCount = uv.Count;
        var poly = uv.Take(boundaryCount).ToList();
        if (Math.Abs(SignedArea(poly)) < 1) return null;

        // ---- darts: the same number of vertices along both legs
        var sewn = new List<(int A, int B)[]>();
        var wedges = new List<List<Vector2>>();
        foreach (var d in darts)
        {
            var pairs = new List<(int, int)>();
            var (rim, otherRim) = (new List<Vector2>(), new List<Vector2>());
            for (var leg = 0; leg + 1 < d.LegA.Length; leg++)
            {
                var (a0, a1, b0, b1) = (d.LegA[leg], d.LegA[leg + 1], d.LegB[leg], d.LegB[leg + 1]);
                var steps = Math.Max(2, (int)Math.Round((Vec2.Distance(a0, a1) + Vec2.Distance(b0, b1)) / 2 / spacing));
                for (var k = leg == 0 ? 0 : 1; k <= steps; k++)
                {
                    var (pa, pb) = (V(Vec2.Lerp(a0, a1, k / (double)steps)), V(Vec2.Lerp(b0, b1, k / (double)steps)));
                    rim.Add(pa);
                    otherRim.Add(pb);
                    if (k == 0 && d.Edge >= 0)
                    {
                        pairs.Add((d.MouthA, d.MouthB));
                        continue;
                    }
                    var tip = Vector2.DistanceSquared(pa, pb) < 1e-6f;
                    pairs.Add((uv.Count, tip ? uv.Count : uv.Count + 1));
                    uv.Add(pa);
                    if (!tip) uv.Add(pb);
                }
            }
            otherRim.Reverse();
            wedges.Add([.. rim, .. otherRim]);
            sewn.Add([.. pairs]);
        }
        var fixedCount = uv.Count;

        // ---- interior lattice
        var h = (float)spacing;
        var minX = poly.Min(p => p.X);
        var maxX = poly.Max(p => p.X);
        var minY = poly.Min(p => p.Y);
        var maxY = poly.Max(p => p.Y);
        var rowH = h * 0.8660254f;
        var row = 0;
        for (var y = minY + rowH * 0.5f; y < maxY; y += rowH, row++)
        {
            cancel.ThrowIfCancellationRequested();
            for (var x = minX + (row % 2 == 0 ? h * 0.25f : h * 0.75f); x < maxX; x += h)
            {
                var p = new Vector2(x, y);
                if (!Inside(poly, p)) continue;
                if (DistanceToPolygon(poly, p) < h * 0.55f || wedges.Any(w => Inside(w, p) || DistanceToPolygon(w, p) < h * 0.55f)) continue;
                uv.Add(p);
            }
        }

        // ---- triangulate
        var tris = Delaunay(uv, cancel);
        var indices = new List<int>(tris.Count * 3);
        foreach (var (i0, i1, i2) in tris)
        {
            var c = (uv[i0] + uv[i1] + uv[i2]) / 3;
            if (!Inside(poly, c) || wedges.Any(w => Inside(w, c))) continue;
            // drop slivers along the boundary (three boundary vertices with a tiny area)
            var area = Cross(uv[i1] - uv[i0], uv[i2] - uv[i0]);
            if (Math.Abs(area) < h * h * 0.02f) continue;
            if (area > 0) indices.AddRange([i0, i1, i2]);
            else indices.AddRange([i0, i2, i1]);
        }

        // ---- smooth the interior a little
        var adj = new List<int>[uv.Count];
        for (var i = 0; i < adj.Length; i++) adj[i] = [];
        for (var t = 0; t < indices.Count; t += 3)
            for (var k = 0; k < 3; k++)
            {
                var a = indices[t + k];
                var c = indices[t + (k + 1) % 3];
                if (!adj[a].Contains(c)) adj[a].Add(c);
                if (!adj[c].Contains(a)) adj[c].Add(a);
            }
        for (var it = 0; it < 3; it++)
            for (var i = fixedCount; i < uv.Count; i++)
            {
                if (adj[i].Count == 0) continue;
                var s = Vector2.Zero;
                foreach (var j in adj[i]) s += uv[j];
                var np = Vector2.Lerp(uv[i], s / adj[i].Count, 0.6f);
                if (Inside(poly, np)) uv[i] = np;
            }

        var rest = uv.ToArray();
        var uvArr = rest.Select(p => folded ? new Vector2(p.X, (float)(b.Y + (p.Y - b.Y) * 2)) : p).ToArray();
        for (var e = 0; e < edges.Count; e++)
        {
            var arc = new float[edgeVerts[e].Length];
            // the mouth of a dart does not count: sewn up, its two corners meet
            for (var k = 1; k < arc.Length; k++)
                arc[k] = arc[k - 1] + (darts.Any(d => d.Edge == e && d.MouthB == edgeVerts[e][k]) ? 0 : Vector2.Distance(rest[edgeVerts[e][k]], rest[edgeVerts[e][k - 1]]));
            edgeArc[e] = arc;
        }
        return new PieceMesh { Rest = rest, Uv = uvArr, Indices = indices.ToArray(), EdgeVertices = edgeVerts, EdgeArc = edgeArc, Darts = [.. sewn], BoundaryCount = boundaryCount };
    }

    /// <summary>How much a line turns in all, radians.</summary>
    private static double Turn(List<Vec2> pts)
    {
        double sum = 0;
        for (var i = 1; i + 1 < pts.Count; i++)
        {
            Vec2 a = pts[i] - pts[i - 1], b = pts[i + 1] - pts[i];
            sum += Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, Vec2.Dot(a, b)));
        }
        return sum;
    }

    private static Vector2 V(Vec2 p) => new((float)p.X, (float)p.Y);

    private static Vec2 PointAt(IReadOnlyList<Vec2> pts, double s)
    {
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            var l = Vec2.Distance(pts[i], pts[i + 1]);
            if (s <= l || i + 2 == pts.Count) return l < 1e-12 ? pts[i] : Vec2.Lerp(pts[i], pts[i + 1], Math.Clamp(s / l, 0, 1));
            s -= l;
        }
        return pts[^1];
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static float SignedArea(List<Vector2> p)
    {
        float a = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += Cross(p[j], p[i]);
        return a / 2;
    }

    public static bool Inside(List<Vector2> poly, Vector2 p)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        return inside;
    }

    private static float DistanceToPolygon(List<Vector2> poly, Vector2 p)
    {
        var best = float.MaxValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            best = Math.Min(best, DistanceToSegment(p, poly[j], poly[i]));
        return best;
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var l2 = ab.LengthSquared();
        var t = l2 < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / l2, 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    // ------------------------------------------------------------------ Bowyer–Watson Delaunay triangulation

    private struct Tri
    {
        public int A, B, C;
        public double Cx, Cy, R2;
        public bool Dead;
    }

    private static List<(int, int, int)> Delaunay(List<Vector2> pts, CancellationToken cancel)
    {
        var n = pts.Count;
        double minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y), maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
        var d = Math.Max(maxX - minX, maxY - minY) * 20 + 10;
        double mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
        var px = new double[n + 3];
        var py = new double[n + 3];
        for (var i = 0; i < n; i++)
        {
            px[i] = pts[i].X;
            py[i] = pts[i].Y;
        }
        px[n] = mx - d; py[n] = my - d;
        px[n + 1] = mx + d; py[n + 1] = my - d;
        px[n + 2] = mx; py[n + 2] = my + d;

        var tris = new List<Tri>();
        void Add(int a, int b, int c)
        {
            // circumcircle
            double ax = px[a], ay = py[a], bx = px[b], by = py[b], cx = px[c], cy = py[c];
            var dd = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            if (Math.Abs(dd) < 1e-12) dd = 1e-12;
            var ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay) + (cx * cx + cy * cy) * (ay - by)) / dd;
            var uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx) + (cx * cx + cy * cy) * (bx - ax)) / dd;
            tris.Add(new Tri { A = a, B = b, C = c, Cx = ux, Cy = uy, R2 = (ax - ux) * (ax - ux) + (ay - uy) * (ay - uy) });
        }
        Add(n, n + 1, n + 2);

        // insert points in a spatially coherent order (rows) to keep the bad-triangle sets small
        var order = Enumerable.Range(0, n).OrderBy(i => Math.Round(py[i] / 3)).ThenBy(i => px[i]).ToArray();
        var edges = new List<(int, int)>();
        var alive = new List<int>();
        foreach (var i in order)
        {
            if (i % 256 == 0) cancel.ThrowIfCancellationRequested();
            edges.Clear();
            alive.Clear();
            for (var t = 0; t < tris.Count; t++)
            {
                var tr = tris[t];
                if (tr.Dead) continue;
                var dx = px[i] - tr.Cx;
                var dy = py[i] - tr.Cy;
                if (dx * dx + dy * dy < tr.R2 * (1 - 1e-12))
                {
                    tr.Dead = true;
                    tris[t] = tr;
                    ToggleEdge(edges, tr.A, tr.B);
                    ToggleEdge(edges, tr.B, tr.C);
                    ToggleEdge(edges, tr.C, tr.A);
                }
            }
            foreach (var (a, b) in edges) Add(a, b, i);
            // compact occasionally
            if (tris.Count > 4 * n + 64)
            {
                var keep = tris.Where(t => !t.Dead).ToList();
                tris.Clear();
                tris.AddRange(keep);
            }
        }
        return tris.Where(t => !t.Dead && t.A < n && t.B < n && t.C < n).Select(t => (t.A, t.B, t.C)).ToList();
    }

    private static void ToggleEdge(List<(int, int)> edges, int a, int b)
    {
        for (var k = 0; k < edges.Count; k++)
        {
            var (x, y) = edges[k];
            if (x == b && y == a || x == a && y == b)
            {
                edges.RemoveAt(k);
                return;
            }
        }
        edges.Add((a, b));
    }
}
