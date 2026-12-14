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
    public static List<Vec2> OffsetOutward(IReadOnlyList<Vec2> pts, IReadOnlyList<double> edgeOffsets, double miterLimit = 4)
    {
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
        return Clean(result);
    }
}
