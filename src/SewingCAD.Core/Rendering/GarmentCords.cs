using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// Accessories that hang free or run on beyond the cloth, as real 3D shapes instead of paint on the piece: drawstrings with
/// their eyelets and knots, fringe, bows, and straps and ties that leave the piece (round the neck or behind the back).
/// </summary>
internal sealed class GarmentCords(Project project, DrapeResult drape)
{
    /// <summary>A ribbon narrower than this reaching over the outline only covers the seam; it is no strap.</summary>
    private const double Beyond = 2;

    private readonly Mannequin? _body = drape.IsObject ? null : drape.Mannequin;
    private readonly List<(Accessory Acc, Vector3 At, Vector3 Normal, bool Up, float Length)> _straps = [];

    /// <summary>True when the accessory is built here and must not be painted on the piece.</summary>
    public static bool IsHanging(Project project, EvaluatedPiece piece, Accessory acc) => acc.Type switch
    {
        AccessoryTypes.Drawstring or AccessoryTypes.Fringe => true,
        AccessoryTypes.Ribbon => IsBow(acc) || LeavesPiece(project, piece, acc),
        _ => false,
    };

    private static bool IsBow(Accessory acc) =>
        acc.Name.Contains("kokard", StringComparison.OrdinalIgnoreCase) || acc.Name.Contains("bow", StringComparison.OrdinalIgnoreCase);

    private static bool LeavesPiece(Project project, EvaluatedPiece piece, Accessory acc) =>
        AccessoryGeometry.Line(project, acc) is var (_, b) && Outside(piece, b) > Beyond;

    /// <summary>Distance (cm) of a point from the sewn shape of the piece, both halves of a piece cut on the fold; 0 inside.</summary>
    private static double Outside(EvaluatedPiece piece, Vec2 p)
    {
        double One(Vec2 q)
        {
            var line = piece.SeamLine;
            if (Polygon.Contains(line, q)) return 0;
            var best = double.MaxValue;
            for (int i = 0, j = line.Count - 1; i < line.Count; j = i++)
                best = Math.Min(best, PieceMesher.DistanceToSegment(V(q), V(line[j]), V(line[i])));
            return best;
        }
        var d = One(p);
        return FoldAt(piece) is { } fold ? Math.Min(d, One(new Vec2(2 * fold - p.X, p.Y))) : d;
    }

    private static double? FoldAt(EvaluatedPiece piece) =>
        piece.Edges.FirstOrDefault(e => e.Source.IsFold) is { } f && Math.Abs(f.Points[0].X - f.Points[^1].X) < 0.1 ? f.Points[0].X : null;

    private static Vector2 V(Vec2 p) => new((float)p.X, (float)p.Y);

    /// <summary>Place on the draped piece, its outward normal and the directions of +x and +y of the piece there.</summary>
    private (Vector3 P, Vector3 N, Vector3 U, Vector3 W)? Place(TriMesh mesh, Vec2 at)
    {
        if (GarmentScene.Surface(mesh, V(at)) is not var (p, n, u)) return null;
        // direction of +y: across u, to the side where y grows
        var w = Vector3.Cross(n, u);
        if (GarmentScene.Surface(mesh, V(at) + new Vector2(0, 0.7f)) is var (below, _, _) && GarmentScene.Surface(mesh, V(at) - new Vector2(0, 0.7f)) is var (above, _, _) &&
            Vector3.Dot(below - above, w) < 0) w = -w;
        if (_body != null && _body.Sample(p, out var outward) < 20 && Vector3.Dot(outward, n) < 0) n = -n;
        return (p, n, u, w);
    }

    /// <summary>Adds the hanging accessories of one copy of a piece; straps are kept until <see cref="AddStraps"/>.</summary>
    public void Add(Scene scene, DrapedPiece dp, TriMesh mesh, bool posed)
    {
        var piece = dp.Instance.Piece;
        var fold = FoldAt(piece);
        foreach (var acc in project.Accessories.Where(a => a.PieceId == piece.Source.Id && IsHanging(project, piece, a)))
        {
            if (AccessoryGeometry.Line(project, acc) is not var (a, b)) continue;
            // a line drawn on the other side of the fold belongs to the other half
            var otherHalf = fold is { } f && ((a.X + b.X) / 2 - f) * (piece.Bounds.X + piece.Bounds.Width / 2 - f) < -0.01;
            if (otherHalf)
            {
                if (dp.Instance.Primary) continue;
                a = new Vec2(2 * fold!.Value - a.X, a.Y);
                b = new Vec2(2 * fold.Value - b.X, b.Y);
            }
            var meshes = new List<TriMesh>();
            var length = (float)Vec2.Distance(a, b);
            var size = (float)acc.Size;
            switch (acc.Type)
            {
                case AccessoryTypes.Fringe:
                    Fringe(meshes, piece, mesh, a, b, size);
                    break;
                case AccessoryTypes.Drawstring:
                {
                    var starts = new List<Vec2> { a };
                    // a whole band has both ends of the cord, one on each side of the middle
                    if (fold == null && !piece.Source.MirroredPair)
                    {
                        var middle = piece.Bounds.X + piece.Bounds.Width / 2;
                        if (Math.Abs(a.X - middle) < piece.Bounds.Width / 4)
                        {
                            var off = Math.Clamp(Math.Abs(a.X - middle), 1.5, 4);
                            starts = [new Vec2(middle - off, a.Y), new Vec2(middle + off, a.Y)];
                        }
                    }
                    foreach (var start in starts)
                    {
                        // the cord comes out of the eyelet next to it, or gets one of its own
                        var eyelet = EyeletNear(piece, start);
                        if (Place(mesh, eyelet ?? start) is not var (p, n, u, _)) continue;
                        if (eyelet == null) scene.Objects.Add(new SceneObject { Name = acc.Name, Mesh = Ring(p, n, u, 0.55f, 0.16f), Material = Metal() });
                        Drawstring(meshes, p, n, length, Math.Clamp(size * 0.27f, 0.16f, 0.4f));
                    }
                    break;
                }
                case AccessoryTypes.Ribbon when IsBow(acc):
                {
                    if (Place(mesh, a) is var (p, n, _, _)) Bow(meshes, p, n, size, length);
                    break;
                }
                case AccessoryTypes.Ribbon when !posed:
                {
                    if (Place(mesh, a) is not var (p, n, u, w)) break;
                    var way = u * (float)(b.X - a.X) + w * (float)(b.Y - a.Y);
                    if (way.Y < -0.7f * length) meshes.Add(Strip(Hang(p, n, length, 0.25f), size, n));
                    else _straps.Add((acc, p, n, way.Y > 0.7f * length, length));
                    break;
                }
            }
            if (meshes.Count > 0) scene.Objects.Add(new SceneObject { Name = acc.Name, Mesh = GarmentScene.Merge(meshes), Material = Cloth(acc) });
        }
    }

    /// <summary>Straps go in pairs: from one side up round the neck, or from the waist round the back, to the other side.</summary>
    public void AddStraps(Scene scene)
    {
        if (_body == null) return;
        foreach (var kind in _straps.GroupBy(s => s.Up))
        {
            var rest = kind.OrderBy(s => s.At.X).ToList();
            while (rest.Count > 0)
            {
                var first = rest[0];
                rest.RemoveAt(0);
                var k = rest.FindLastIndex(s => s.At.X * first.At.X < 0);
                var meshes = new List<TriMesh>();
                if (k >= 0)
                {
                    var second = rest[k];
                    rest.RemoveAt(k);
                    var path = Taut(kind.Key ? RoundNeck(first.At, second.At) : RoundWaist(first.At, second.At));
                    meshes.Add(Strip(path, (float)first.Acc.Size, null));
                    if (!kind.Key)
                    {
                        // tied behind the back
                        var knot = path[path.Count / 2];
                        _body.Sample(knot, out var n);
                        Bow(meshes, knot, n, (float)first.Acc.Size * 0.8f, 16);
                    }
                }
                else
                {
                    // a single strap goes as far as its length reaches
                    var other = first.At with { X = -first.At.X };
                    var path = Taut(kind.Key ? OverShoulder(first.At) : RoundWaist(first.At, other));
                    meshes.Add(Strip(Cut(path, first.Length), (float)first.Acc.Size, null));
                }
                scene.Objects.Add(new SceneObject { Name = first.Acc.Name, Mesh = GarmentScene.Merge(meshes), Material = Cloth(first.Acc) });
            }
        }
    }

    // ================================================================== shapes

    private Vec2? EyeletNear(EvaluatedPiece piece, Vec2 at)
    {
        var holes = project.Accessories.Where(r => r.PieceId == piece.Source.Id && (r.Type is AccessoryTypes.Rivet or AccessoryTypes.Snap))
            .SelectMany(r => AccessoryGeometry.Positions(project, r)).Where(q => Vec2.Distance(q, at) < 4).ToList();
        return holes.Count > 0 ? holes.MinBy(q => Vec2.Distance(q, at)) : null;
    }

    private void Drawstring(List<TriMesh> meshes, Vector3 p, Vector3 n, float length, float r)
    {
        var path = Hang(p, n, length, r);
        meshes.Add(Tube(path, _ => r));
        // a knot a little above the end, and the end below it opens out
        var end = path[^1];
        var along = path.Count > 1 ? Vector3.Normalize(end - path[^2]) : -Vector3.UnitY;
        meshes.Add(Tube([end - along * r * 1.6f, end - along * r, end, end + along * r, end + along * r * 1.6f], t => r * (0.6f + 1.5f * MathF.Sin(MathF.PI * Math.Clamp(t, 0.02f, 0.98f)))));
        meshes.Add(Tube([end + along * r * 1.2f, end + along * (r * 1.2f + 0.6f), end + along * (r * 1.2f + 1.3f)], t => r * (0.8f + 0.5f * t)));
    }

    private void Fringe(List<TriMesh> meshes, EvaluatedPiece piece, TriMesh mesh, Vec2 a, Vec2 b, float length)
    {
        const double spacing = 0.7;
        var total = Vec2.Distance(a, b);
        if (total < 0.1) return;
        var dir = (b - a) * (1 / total);
        var nrm = new Vec2(-dir.Y, dir.X);
        // the threads leave the cloth: away from the piece when the line runs along its edge
        var mid = Vec2.Lerp(a, b, 0.5);
        if (!Polygon.Contains(piece.SeamLine, mid - nrm * 0.6) && Polygon.Contains(piece.SeamLine, mid + nrm * 0.6)) nrm = nrm * -1;
        var count = Math.Min(400, Math.Max(1, (int)(total / spacing)));
        for (var i = 0; i < count; i++)
        {
            var at = a + dir * ((i + 0.5) * total / count);
            if (!Near(piece, at) || Place(mesh, at) is not var (p, n, u, w)) continue;
            var way = Vector3.Normalize(u * (float)nrm.X + w * (float)nrm.Y);
            // no two tassels hang quite alike
            var sway = u * (0.10f * MathF.Sin(i * 2.4f)) + n * (0.08f * MathF.Sin(i * 1.7f + 1));
            var path = Hang(p, n, length * (0.96f + 0.04f * MathF.Sin(i * 5.1f)), 0.12f, way + sway, body: true, cloth: false);
            // a twisted tassel: tied near the cloth, a little fuller at the end
            meshes.Add(Tube(path, t => 0.13f + 0.09f * MathF.Sin(MathF.PI * Math.Min(1, t * 1.6f)) + 0.05f * t, 5));
        }
    }

    private static bool Near(EvaluatedPiece piece, Vec2 at)
    {
        var line = piece.SeamLine;
        if (Polygon.Contains(line, at)) return true;
        for (int i = 0, j = line.Count - 1; i < line.Count; j = i++)
            if (PieceMesher.DistanceToSegment(V(at), V(line[j]), V(line[i])) < 0.6f) return true;
        return false;
    }

    private void Bow(List<TriMesh> meshes, Vector3 p, Vector3 n, float width, float tail)
    {
        n = Vector3.Normalize(new Vector3(n.X, n.Y * 0.3f, n.Z) + new Vector3(0, 0, 1e-4f));
        var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n));
        var c = p + n * 0.7f;
        foreach (var s in new[] { -1f, 1f })
        {
            // a loop seen from the front, drooping a little, and a tail under it
            var loop = new List<Vector3>();
            for (var i = 0; i <= 18; i++)
            {
                var t = i / 18f * MathF.Tau;
                var reach = (1 - MathF.Cos(t)) / 2;
                loop.Add(c + side * (s * width * 2f * reach) - Vector3.UnitY * (width * 0.7f * reach * reach) + n * (0.5f * width * MathF.Sin(t) * reach + 0.25f * reach));
            }
            meshes.Add(Strip(loop, width * 1.1f, null, _ => Vector3.UnitY, t => 0.35f + 0.65f * MathF.Sin(MathF.PI * t)));
            var tailPath = Hang(c, n, tail, 0.3f, side * (s * 1.6f) - Vector3.UnitY * 0.8f);
            meshes.Add(Strip(tailPath, width * 0.8f, n, null, t => Math.Min(1, 0.45f + 3 * t)));
        }
        meshes.Add(Tube([c + Vector3.UnitY * width * 0.5f, c + Vector3.UnitY * width * 0.3f, c, c - Vector3.UnitY * width * 0.3f, c - Vector3.UnitY * width * 0.5f],
            t => width * (0.16f + 0.2f * MathF.Sin(MathF.PI * t)), 10));
    }

    // ================================================================== paths

    private List<(Vector3 A, Vector3 B, Vector3 C)>? _cloth;

    /// <summary>A cord let go at a place on the garment: it starts along <paramref name="start"/>, falls and lies on the cloth and the body below.</summary>
    private List<Vector3> Hang(Vector3 p, Vector3 n, float length, float r, Vector3? start = null, bool body = true, bool cloth = true)
    {
        const float step = 0.6f;
        var pts = new List<Vector3> { p + n * (r * 0.5f) };
        var dir = Vector3.Normalize(start ?? n * 0.6f - Vector3.UnitY);
        var near = cloth ? ClothNear(p, length + 4) : [];
        for (float done = 0; done < length - 1e-3f;)
        {
            var ds = Math.Min(step, length - done);
            dir = Vector3.Normalize(dir * 0.72f - Vector3.UnitY * 0.28f);
            var next = pts[^1] + dir * ds;
            if (body && _body != null && _body.Sample(next, out var bn) is var d && d < r + 0.3f) next += bn * (r + 0.3f - d);
            float best = (r + 1.5f) * (r + 1.5f);
            var push = Vector3.Zero;
            foreach (var (a, b, c) in near)
            {
                var (q, _) = GarmentDrape.ClosestOnTriangle(next, a, b, c);
                var gap = next - q;
                var d2 = gap.LengthSquared();
                if (d2 >= best) continue;
                best = d2;
                var tn = Vector3.Normalize(Vector3.Cross(b - a, c - a) + new Vector3(0, 0, 1e-9f));
                if (Outward(q, tn) < 0) tn = -tn;
                var above = Vector3.Dot(gap, tn);
                push = above < r + 0.12f ? tn * (r + 0.12f - above) : Vector3.Zero;
            }
            next += push;
            if (next.Y < r) next.Y = r;
            var moved = next - pts[^1];
            if (moved.LengthSquared() < 1e-8f) break;
            moved = Vector3.Normalize(moved);
            pts.Add(pts[^1] + moved * ds);
            dir = moved;
            done += ds;
        }
        return pts;
    }

    private float Outward(Vector3 at, Vector3 n)
    {
        if (_body == null) return 1;
        _body.Sample(at, out var g);
        return Vector3.Dot(n, g);
    }

    private List<(Vector3, Vector3, Vector3)> ClothNear(Vector3 p, float reach)
    {
        if (_cloth == null)
        {
            _cloth = [];
            foreach (var dp in drape.Pieces)
                for (var t = 0; t < dp.Indices.Length; t += 3)
                    _cloth.Add((dp.Positions[dp.Indices[t]], dp.Positions[dp.Indices[t + 1]], dp.Positions[dp.Indices[t + 2]]));
        }
        return _cloth.Where(t => Math.Abs(t.A.X - p.X) < 8 && Math.Abs(t.A.Z - p.Z) < 14 && t.A.Y < p.Y + 4 && t.A.Y > p.Y - reach).ToList();
    }

    private List<Vector3> RoundNeck(Vector3 a, Vector3 b)
    {
        var m = _body!.Body;
        var r = (float)m.NeckRadius;
        var top = (float)m.NeckBaseY;
        Vector3 Shoulder(float x) => new(Math.Sign(x) * Math.Min(r + 2.2f, Math.Max(r + 1.2f, Math.Abs(x))), top + 1.5f, -0.5f);
        return Curve([a, Shoulder(a.X), new Vector3(0, top + 0.5f, -r - 2.5f), Shoulder(b.X), b]);
    }

    private List<Vector3> OverShoulder(Vector3 a)
    {
        var m = _body!.Body;
        var (_, depth, z) = m.TorsoSection(m.ShoulderY);
        return Curve([a, new Vector3(a.X, (float)m.ShoulderY + 4, -1), new Vector3(a.X * 0.8f, (float)m.ShoulderY - 6, (float)(z - depth) - 1), new Vector3(a.X * 0.5f, (float)m.WaistY, (float)(z - depth))]);
    }

    private List<Vector3> RoundWaist(Vector3 a, Vector3 b)
    {
        var (w, d, z) = _body!.Body.TorsoSection((a.Y + b.Y) / 2);
        Vector3 Side(Vector3 p) => new(Math.Sign(p.X) * ((float)w + 0.5f), p.Y, Math.Min(p.Z, (float)z - 0.35f * (float)d));
        return Curve([a, Side(a), new Vector3(0, (a.Y + b.Y) / 2, (float)(z - d) - 1), Side(b), b]);
    }

    private static List<Vector3> Curve(Vector3[] c)
    {
        var pts = new List<Vector3>();
        for (var i = 0; i + 1 < c.Length; i++)
        {
            var n = Math.Max(4, (int)(Vector3.Distance(c[i], c[i + 1]) / 0.8f));
            for (var k = 0; k < n; k++)
                pts.Add(CatmullRom(c[Math.Max(0, i - 1)], c[i], c[i + 1], c[Math.Min(c.Length - 1, i + 2)], k / (float)n));
        }
        pts.Add(c[^1]);
        return pts;
    }

    private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
        0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));

    /// <summary>Pulls a strap tight over the body: it runs straight where it can and lies on the skin where it must.</summary>
    private List<Vector3> Taut(List<Vector3> path)
    {
        const float clearance = 0.35f;
        for (var it = 0; it < 120; it++)
        {
            for (var k = 1; k + 1 < path.Count; k++)
            {
                var q = path[k] * 0.4f + (path[k - 1] + path[k + 1]) * 0.3f;
                if (_body!.Sample(q, out var n) is var d && d < clearance) q += n * (clearance - d);
                path[k] = q;
            }
        }
        return path;
    }

    private static List<Vector3> Cut(List<Vector3> path, float length)
    {
        var result = new List<Vector3> { path[0] };
        for (var k = 1; k < path.Count && length > 0; k++)
        {
            result.Add(path[k]);
            length -= Vector3.Distance(path[k], path[k - 1]);
        }
        return result;
    }

    // ================================================================== meshes

    private static Vector3 Tangent(IReadOnlyList<Vector3> path, int k)
    {
        var t = path[Math.Min(path.Count - 1, k + 1)] - path[Math.Max(0, k - 1)];
        return t.LengthSquared() > 1e-10f ? Vector3.Normalize(t) : -Vector3.UnitY;
    }

    /// <summary>A round cord along a path; the radius may change from its start (0) to its end (1).</summary>
    private static TriMesh Tube(IReadOnlyList<Vector3> path, Func<float, float> radius, int sides = 8)
    {
        var pos = new List<Vector3>();
        var uv = new List<Vector2>();
        var idx = new List<int>();
        var frame = Vector3.Cross(Tangent(path, 0), MathF.Abs(Tangent(path, 0).X) < 0.8f ? Vector3.UnitX : Vector3.UnitZ);
        float along = 0;
        for (var k = 0; k < path.Count; k++)
        {
            var t = Tangent(path, k);
            frame -= t * Vector3.Dot(frame, t);
            frame = frame.LengthSquared() > 1e-8f ? Vector3.Normalize(frame) : Vector3.Normalize(Vector3.Cross(t, new Vector3(0.3f, 0.5f, 0.8f)));
            var other = Vector3.Cross(t, frame);
            var r = radius(path.Count > 1 ? k / (float)(path.Count - 1) : 0);
            if (k > 0) along += Vector3.Distance(path[k], path[k - 1]);
            for (var s = 0; s < sides; s++)
            {
                var a = s * MathF.Tau / sides;
                pos.Add(path[k] + (frame * MathF.Cos(a) + other * MathF.Sin(a)) * r);
                uv.Add(new Vector2(s * MathF.Tau * r / sides, along));
            }
        }
        for (var k = 0; k + 1 < path.Count; k++)
            for (var s = 0; s < sides; s++)
            {
                int i0 = k * sides + s, i1 = k * sides + (s + 1) % sides, i2 = i0 + sides, i3 = i1 + sides;
                idx.AddRange([i0, i1, i2, i1, i3, i2]);
            }
        foreach (var (row, tip, flip) in new[] { (0, path[0], true), ((path.Count - 1) * sides, path[^1], false) })
        {
            var c = pos.Count;
            pos.Add(tip);
            uv.Add(Vector2.Zero);
            for (var s = 0; s < sides; s++)
            {
                int i0 = row + s, i1 = row + (s + 1) % sides;
                if (flip) idx.AddRange([c, i1, i0]);
                else idx.AddRange([c, i0, i1]);
            }
        }
        var m = new TriMesh { Positions = [.. pos], Uvs = [.. uv], Indices = [.. idx] };
        m.ComputeNormals();
        return m;
    }

    /// <summary>A flat ribbon along a path, lying on the body (or facing a direction, or with its width along a given direction).</summary>
    private TriMesh Strip(IReadOnlyList<Vector3> path, float width, Vector3? face, Func<Vector3, Vector3>? across = null, Func<float, float>? taper = null)
    {
        const float thick = 0.09f;
        var pos = new List<Vector3>();
        var nor = new List<Vector3>();
        var uv = new List<Vector2>();
        var idx = new List<int>();
        float along = 0;
        for (var k = 0; k < path.Count; k++)
        {
            var t = Tangent(path, k);
            var n = face ?? Vector3.UnitZ;
            if (face == null && _body != null) _body.Sample(path[k], out n);
            var w = across != null ? across(t) : Vector3.Cross(n, t);
            w -= t * Vector3.Dot(w, t);
            w = w.LengthSquared() > 1e-6f ? Vector3.Normalize(w) : Vector3.Normalize(Vector3.Cross(t, new Vector3(0.2f, 0.4f, 0.9f)));
            n = Vector3.Normalize(Vector3.Cross(t, w));
            if (k > 0) along += Vector3.Distance(path[k], path[k - 1]);
            var wide = width * (taper?.Invoke(k / (float)Math.Max(1, path.Count - 1)) ?? 1);
            foreach (var side in new[] { 1f, -1f })
                foreach (var edge in new[] { -0.5f, 0.5f })
                {
                    pos.Add(path[k] + w * (edge * wide) + n * (side * thick));
                    nor.Add(n * side);
                    uv.Add(new Vector2(edge * width, along));
                }
        }
        for (var k = 0; k + 1 < path.Count; k++)
        {
            int a = k * 4, b = a + 4;
            Quad(a, a + 1, b, b + 1);
            Quad(a + 2, a + 3, b + 2, b + 3);
            Quad(a, a + 2, b, b + 2);
            Quad(a + 1, a + 3, b + 1, b + 3);
        }
        void Quad(int i0, int i1, int i2, int i3)
        {
            // wound to agree with the vertex normals
            var fn = Vector3.Cross(pos[i1] - pos[i0], pos[i2] - pos[i0]);
            var outward = i0 % 4 == 0 && i1 % 4 == 1 || i0 % 4 == 2 && i1 % 4 == 3 ? nor[i0] : pos[i0] + pos[i1] - pos[i0 ^ 1] - pos[i1 ^ 1];
            if (Vector3.Dot(fn, outward) >= 0) idx.AddRange([i0, i1, i2, i1, i3, i2]);
            else idx.AddRange([i0, i2, i1, i1, i2, i3]);
        }
        return new TriMesh { Positions = [.. pos], Normals = [.. nor], Uvs = [.. uv], Indices = [.. idx] };
    }

    /// <summary>A metal eyelet lying on the cloth.</summary>
    private static TriMesh Ring(Vector3 p, Vector3 n, Vector3 u, float radius, float r)
    {
        var v = Vector3.Cross(n, u);
        const int around = 20;
        const int sides = 8;
        var pos = new List<Vector3>();
        var idx = new List<int>();
        for (var k = 0; k < around; k++)
        {
            var a = k * MathF.Tau / around;
            var dir = u * MathF.Cos(a) + v * MathF.Sin(a);
            for (var s = 0; s < sides; s++)
            {
                var b = s * MathF.Tau / sides;
                pos.Add(p + n * (0.1f + r * 0.6f * MathF.Sin(b)) + dir * (radius + r * MathF.Cos(b)));
                int i0 = k * sides + s, i1 = k * sides + (s + 1) % sides, i2 = (k + 1) % around * sides + s, i3 = (k + 1) % around * sides + (s + 1) % sides;
                idx.AddRange([i0, i2, i1, i1, i2, i3]);
            }
        }
        var m = new TriMesh { Positions = [.. pos], Uvs = new Vector2[pos.Count], Indices = [.. idx] };
        m.ComputeNormals();
        return m;
    }

    private static SceneMaterial Metal() => new() { BaseColor = new Vector3(0.62f, 0.6f, 0.56f), Roughness = 0.35f, Metallic = 1 };

    private static SceneMaterial Cloth(Accessory acc) => new()
    {
        BaseColor = ColorSpace.HexToLinear(acc.Color), TwoSided = true, BackFactor = 0.9f,
        Roughness = acc.Finish == "leather" ? 0.5f : 0.85f, Sheen = acc.Finish == "leather" ? 0 : 0.25f,
    };
}
