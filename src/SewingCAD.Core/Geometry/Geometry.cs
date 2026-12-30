namespace SewingCAD.Core.Geometry;

public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
    public static Vec2 operator *(double k, Vec2 a) => new(a.X * k, a.Y * k);
    public static Vec2 operator /(Vec2 a, double k) => new(a.X / k, a.Y / k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public Vec2 Normalized => Length < 1e-12 ? new Vec2(0, 0) : this / Length;
    /// <summary>Left-hand perpendicular in y-down coordinates.</summary>
    public Vec2 Perp => new(-Y, X);
    public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
    public static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
    public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;
    public static Vec2 Lerp(Vec2 a, Vec2 b, double t) => a + (b - a) * t;
    public override string ToString() => $"({X:0.##}, {Y:0.##})";
}

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public Vec2 Center => new(X + Width / 2, Y + Height / 2);

    public static Rect FromPoints(IEnumerable<Vec2> points)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        var any = false;
        foreach (var p in points)
        {
            any = true;
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return any ? new Rect(minX, minY, maxX - minX, maxY - minY) : new Rect(0, 0, 0, 0);
    }

    public Rect Union(Rect other)
    {
        if (Width == 0 && Height == 0 && X == 0 && Y == 0) return other;
        var x = Math.Min(X, other.X);
        var y = Math.Min(Y, other.Y);
        return new Rect(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    public Rect Inflate(double d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
}

public static class Bezier
{
    public static Vec2 Quadratic(Vec2 p0, Vec2 c, Vec2 p1, double t)
    {
        var u = 1 - t;
        return p0 * (u * u) + c * (2 * u * t) + p1 * (t * t);
    }

    public static Vec2 Cubic(Vec2 p0, Vec2 c1, Vec2 c2, Vec2 p1, double t)
    {
        var u = 1 - t;
        return p0 * (u * u * u) + c1 * (3 * u * u * t) + c2 * (3 * u * t * t) + p1 * (t * t * t);
    }

    /// <summary>Number of subdivisions so that chords are at most ~2 mm.</summary>
    public static int Steps(params Vec2[] controlPolygon)
    {
        double len = 0;
        for (var i = 1; i < controlPolygon.Length; i++) len += Vec2.Distance(controlPolygon[i - 1], controlPolygon[i]);
        return Math.Clamp((int)Math.Ceiling(len / 0.2), 4, 400);
    }
}

public static class Polygon
{
    /// <summary>Signed area; positive when clockwise in y-down coordinates (i.e. counter-clockwise in math coordinates).</summary>
    public static double SignedArea(IReadOnlyList<Vec2> pts)
    {
        double a = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            var q = pts[(i + 1) % pts.Count];
            a += p.X * q.Y - q.X * p.Y;
        }
        return a / 2;
    }

    public static double Area(IReadOnlyList<Vec2> pts) => Math.Abs(SignedArea(pts));

    public static double Length(IReadOnlyList<Vec2> pts, bool closed)
    {
        double l = 0;
        for (var i = 1; i < pts.Count; i++) l += Vec2.Distance(pts[i - 1], pts[i]);
        if (closed && pts.Count > 1) l += Vec2.Distance(pts[^1], pts[0]);
        return l;
    }

    public static bool Contains(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>Removes consecutive duplicates (within epsilon) and a closing duplicate.</summary>
    public static List<Vec2> Clean(IEnumerable<Vec2> pts, double eps = 1e-6)
    {
        var result = new List<Vec2>();
        foreach (var p in pts)
            if (result.Count == 0 || Vec2.Distance(result[^1], p) > eps) result.Add(p);
        while (result.Count > 1 && Vec2.Distance(result[0], result[^1]) <= eps) result.RemoveAt(result.Count - 1);
        return result;
    }

    /// <summary>
    /// Offsets a closed polygon outward with per-edge distances (mitered joins, miter limited).
    /// Edge i goes from pts[i] to pts[i+1].
    /// </summary>
    public static List<Vec2> OffsetOutward(IReadOnlyList<Vec2> pts, IReadOnlyList<double> edgeOffsets, double miterLimit = 4) =>
        OffsetOutward(pts, edgeOffsets, out _, miterLimit);

    /// <param name="overlap">
    /// The allowances of two edges lie on each other round a hole (a ring with a slit narrower than its two allowances): there
    /// is not enough fabric for both, the outline runs down the middle.
    /// </param>
    public static List<Vec2> OffsetOutward(IReadOnlyList<Vec2> pts, IReadOnlyList<double> edgeOffsets, out bool overlap, double miterLimit = 4)
    {
        overlap = false;
        var n = pts.Count;
        if (n < 3) return [.. pts];
        // outward normal direction depends on orientation
        var sign = SignedArea(pts) > 0 ? -1.0 : 1.0;
        var lines = new (Vec2 P, Vec2 D)[n];
        for (var i = 0; i < n; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % n];
            var d = (b - a).Normalized;
            var normal = d.Perp * sign;
            lines[i] = (a + normal * edgeOffsets[i], d);
        }

        var result = new List<Vec2>(n);
        for (var i = 0; i < n; i++)
        {
            var prev = lines[(i - 1 + n) % n];
            var cur = lines[i];
            var corner = pts[i];
            var denom = Vec2.Cross(prev.D, cur.D);
            if (Math.Abs(denom) < 1e-9)
            {
                // parallel: just use the start of current offset line (handles collinear flattening points)
                if (Math.Abs(edgeOffsets[(i - 1 + n) % n] - edgeOffsets[i]) > 1e-9)
                {
                    result.Add(prev.P + prev.D * Vec2.Dot(corner - prev.P, prev.D));
                }
                result.Add(cur.P);
                continue;
            }
            var t = Vec2.Cross(cur.P - prev.P, cur.D) / denom;
            var x = prev.P + prev.D * t;
            var maxD = Math.Max(Math.Max(edgeOffsets[i], edgeOffsets[(i - 1 + n) % n]), 0.01) * miterLimit;
            if (Vec2.Distance(x, corner) > maxD)
            {
                // bevel
                result.Add(prev.P + prev.D * Vec2.Dot(corner - prev.P, prev.D));
                result.Add(cur.P);
            }
            else result.Add(x);
        }
        var offset = Clean(result);
        // at inner curves and corners tighter than the allowance the offset lines cross and leave small loops
        return Evaluation.PatternCheck.SelfIntersects(pts) ? offset : WithoutLoops(offset, pts, edgeOffsets, out overlap);
    }

    /// <summary>
    /// Makes an offset outline simple. It is taken apart where it crosses itself; the outer contour stays, together with holes
    /// that are really there, which are joined to it by a cut (a slit). The loops the offset lines leave at tight inner
    /// curves lie within the allowance and are dropped.
    /// </summary>
    private static List<Vec2> WithoutLoops(List<Vec2> offset, IReadOnlyList<Vec2> seam, IReadOnlyList<double> edgeOffsets, out bool overlap)
    {
        overlap = false;
        var crossings = new List<Vec2>();
        var loops = Loops(offset, crossings);
        if (loops.Count < 2) return loops.FirstOrDefault() ?? offset;
        var sign = Math.Sign(SignedArea(seam));
        var outer = loops.Where(l => Math.Sign(SignedArea(l)) == sign).MaxBy(Area) ?? loops.MaxBy(Area)!;
        // a line around a hole keeps its distance to every edge, a leftover loop does not
        bool OutsideAllowance(Vec2 p)
        {
            var nearest = double.MaxValue;
            for (var i = 0; i < seam.Count; i++)
            {
                var d = DistanceToSegment(p, seam[i], seam[(i + 1) % seam.Count]);
                if (d < edgeOffsets[i] - 1e-3) return false;
                nearest = Math.Min(nearest, d);
            }
            return nearest < 1e-3 || !Contains(seam, p);
        }
        var holes = loops.Where(l => l != outer && Math.Sign(SignedArea(l)) == -sign && Area(l) > 0.01
                                     && l.Where(OutsideAllowance).Take(2).Count() == 2 && l.All(p => Contains(outer, p) || crossings.Contains(p))).ToList();
        if (holes.Count == 0) return outer;
        overlap = loops.Any(l => l != outer && Math.Sign(SignedArea(l)) == sign && Area(l) > 0.01);
        foreach (var hole in holes) outer = Join(outer, hole, crossings);
        return outer;
    }

    /// <summary>
    /// Openings of the seam line that are missing in its cutting line because the allowances of their two sides are wider than
    /// the opening: a slit, or a small hole reached by a slit. Each is returned as its middle line, from the cutting line inwards.
    /// </summary>
    /// <param name="edgeOffsets">Allowance of the edge from <c>seam[i]</c> to <c>seam[i+1]</c>.</param>
    public static List<List<Vec2>> LostSlits(IReadOnlyList<Vec2> seam, IReadOnlyList<double> edgeOffsets, IReadOnlyList<Vec2> cut)
    {
        var result = new List<List<Vec2>>();
        var n = seam.Count;
        if (n < 3 || cut.Count < 3) return result;
        double ToCut(Vec2 p)
        {
            var best = double.MaxValue;
            for (var i = 0; i < cut.Count; i++) best = Math.Min(best, DistanceToSegment(p, cut[i], cut[(i + 1) % cut.Count]));
            return best;
        }
        // places every half centimetre whose allowance does not reach the cutting line
        var sign = SignedArea(seam) > 0 ? -1.0 : 1.0;
        var places = new List<(Vec2 At, double Step, double Allowance, bool Lost)>();
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (seam[i], seam[(i + 1) % n]);
            var length = Vec2.Distance(a, b);
            var normal = (b - a).Normalized.Perp * sign;
            var parts = Math.Max(1, (int)Math.Ceiling(length / 0.5));
            for (var k = 0; k < parts; k++)
            {
                var at = Vec2.Lerp(a, b, (k + 0.5) / parts);
                places.Add((at, length / parts, edgeOffsets[i], ToCut(at + normal * edgeOffsets[i]) > 0.3));
            }
        }
        if (places.All(p => p.Lost)) return result;
        var start = places.FindIndex(p => !p.Lost);
        var run = new List<(Vec2 At, double Step, double Allowance, bool Lost)>();
        for (var i = 1; i <= places.Count; i++)
        {
            var place = places[(start + i) % places.Count];
            if (place.Lost)
            {
                run.Add(place);
                continue;
            }
            if (run.Count > 0) Add(run);
            run.Clear();
        }
        return result;

        void Add(List<(Vec2 At, double Step, double Allowance, bool Lost)> run)
        {
            var length = run.Sum(p => p.Step);
            // corners and tight curves lose a little of their allowance as well
            if (length / 2 < 3 * run.Max(p => p.Allowance) + 0.7) return;
            Vec2 At(double d)
            {
                foreach (var (at, step, _, _) in run)
                {
                    if (d <= step) return at;
                    d -= step;
                }
                return run[^1].At;
            }
            // both sides at the same distance from the bottom
            var line = new List<Vec2>();
            for (var d = 0.0; d < length / 2; d += 0.5) line.Add((At(d) + At(length - d)) / 2);
            line.Add(At(length / 2));
            // straight on to the cutting line
            var outward = (line[0] - line[Math.Min(2, line.Count - 1)]).Normalized;
            var reach = double.MaxValue;
            for (var i = 0; i < cut.Count; i++)
            {
                var (c, d) = (cut[i], cut[(i + 1) % cut.Count] - cut[i]);
                var cross = Vec2.Cross(outward, d);
                if (Math.Abs(cross) < 1e-9) continue;
                var t = Vec2.Cross(c - line[0], d) / cross;
                var u = Vec2.Cross(c - line[0], outward) / cross;
                if (t > 0 && u is >= 0 and <= 1) reach = Math.Min(reach, t);
            }
            if (reach < 1000) line.Insert(0, line[0] + outward * reach);
            result.Add(line);
        }
    }

    /// <summary>Lets a cutting line run into a slit along its middle line and back.</summary>
    public static List<Vec2> WithSlit(List<Vec2> cut, List<Vec2> slit)
    {
        var edge = Enumerable.Range(0, cut.Count).MinBy(i => DistanceToSegment(slit[0], cut[i], cut[(i + 1) % cut.Count]));
        return [.. cut[..(edge + 1)], .. slit, .. Enumerable.Reverse(slit).Skip(1), .. cut[(edge + 1)..]];
    }

    /// <summary>One outline out of a contour and a hole in it: cut from the contour to the hole, around it and back.</summary>
    private static List<Vec2> Join(List<Vec2> outer, List<Vec2> hole, List<Vec2> crossings)
    {
        // the cut follows the slit: between the points where the allowances cross
        List<int> Ends(List<Vec2> loop)
        {
            var at = Enumerable.Range(0, loop.Count).Where(i => crossings.Contains(loop[i])).ToList();
            return at.Count > 0 ? at : Enumerable.Range(0, loop.Count).ToList();
        }
        var (from, to) = (from i in Ends(outer) from j in Ends(hole) select (i, j)).MinBy(e => Vec2.Distance(outer[e.i], hole[e.j]));
        return [.. outer[..(from + 1)], .. hole[to..], .. hole[..(to + 1)], .. outer[from..]];
    }

    private static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b)
    {
        var d = b - a;
        var l = Vec2.Dot(d, d);
        return Vec2.Distance(p, l < 1e-12 ? a : a + d * Math.Clamp(Vec2.Dot(p - a, d) / l, 0, 1));
    }

    /// <summary>Takes a closed outline apart into simple loops wherever two of its edges cross; the crossings are added to the list.</summary>
    private static List<List<Vec2>> Loops(List<Vec2> outline, List<Vec2> crossings)
    {
        var result = new List<List<Vec2>>();
        var open = new Stack<(List<Vec2> Points, int From)>();
        open.Push((outline, 0));
        while (open.TryPop(out var next))
        {
            // edges before i were checked already
            var (pts, i) = next;
            while (i < pts.Count && pts.Count > 3)
            {
                if (FirstCrossing(pts, i) is not var (at, j))
                {
                    i++;
                    continue;
                }
                crossings.Add(at);
                List<Vec2> loop = [at], rest = pts.GetRange(0, i + 1);
                loop.AddRange(pts.GetRange(i + 1, j - i));
                if (Vec2.Distance(rest[^1], at) > 1e-7) rest.Add(at);
                else rest[^1] = at;
                rest.AddRange(pts.GetRange(j + 1, pts.Count - j - 1).SkipWhile(p => Vec2.Distance(p, at) <= 1e-7));
                if (loop.Count > 2) open.Push((loop, 0));
                pts = rest;
            }
            if (pts.Count > 2) result.Add(pts);
        }
        return result;
    }

    /// <summary>The first place on edge i where a later edge crosses it, and that edge.</summary>
    private static (Vec2 At, int Edge)? FirstCrossing(List<Vec2> pts, int i)
    {
        var n = pts.Count;
        Vec2 a = pts[i], b = pts[(i + 1) % n];
        var (at, first) = (double.MaxValue, -1);
        for (var j = i + 2; j < n; j++)
        {
            if (i == 0 && j == n - 1) continue;
            Vec2 c = pts[j], d = pts[(j + 1) % n];
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X)
                || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y)) continue;
            var d1 = Vec2.Cross(b - a, c - a);
            var d2 = Vec2.Cross(b - a, d - a);
            var d3 = Vec2.Cross(d - c, a - c);
            var d4 = Vec2.Cross(d - c, b - c);
            // crossing, or one edge ending on the other (parallel ones are left to their neighbours)
            if (Math.Abs(d3 - d4) < 1e-9 || Math.Abs(d1 - d2) < 1e-9) continue;
            var t = d3 / (d3 - d4);
            var u = d1 / (d1 - d2);
            if (t < -1e-7 || t > 1 + 1e-7 || u < -1e-7 || u > 1 + 1e-7) continue;
            if (t < at) (at, first) = (t, j);
        }
        return first < 0 ? null : (Vec2.Lerp(a, b, at), first);
    }
}
