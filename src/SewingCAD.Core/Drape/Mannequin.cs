using System.Numerics;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Drape;

/// <summary>Triangle mesh with per-vertex normals (and optional texture coordinates).</summary>
public sealed class TriMesh
{
    public Vector3[] Positions { get; set; } = [];
    public Vector3[] Normals { get; set; } = [];
    /// <summary>Texture coordinates (for garments: piece coordinates in cm).</summary>
    public Vector2[] Uvs { get; set; } = [];
    public int[] Indices { get; set; } = [];
    public int TriangleCount => Indices.Length / 3;

    public void ComputeNormals()
    {
        var n = new Vector3[Positions.Length];
        for (var t = 0; t < Indices.Length; t += 3)
        {
            int a = Indices[t], b = Indices[t + 1], c = Indices[t + 2];
            var fn = Vector3.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a]);
            n[a] += fn;
            n[b] += fn;
            n[c] += fn;
        }
        for (var i = 0; i < n.Length; i++)
        {
            var l = n[i].Length();
            n[i] = l > 1e-12f ? n[i] / l : Vector3.UnitZ;
        }
        Normals = n;
    }
}

/// <summary>
/// A smooth, stylised display mannequin built from the body measurements (same proportions as <see cref="BodyModel"/>).
/// The shape is a signed distance field made of lofted torso sections, tapered limbs and smooth blends; it is sampled
/// on a grid that is used both for cloth collisions and to build the visible mesh (surface nets).
/// </summary>
public sealed class Mannequin
{
    public BodyModel Body { get; }
    private readonly float _cell;
    private readonly Vector3 _origin;
    private readonly int _nx, _ny, _nz;
    private readonly float[] _sdf;
    private TriMesh? _mesh;

    /// <summary>Half the gap between the thighs just below the crotch, cm.</summary>
    private const float LegGap = 1.2f;
    /// <summary>Half the gap between the trunk and the arm just below the armpit, cm.</summary>
    private const float ArmGap = 1f;

    /// <summary>
    /// Blend of the two halves of a limb at the elbow or knee, cm. They meet in one sphere, so a wide blend would only swell the joint
    /// (by a quarter of its size) into a ball that shows through tight sleeves and leggings.
    /// </summary>
    private const float JointBlend = 0.8f;

    // limb key points
    private readonly Vector3[] _shoulder = new Vector3[2], _elbow = new Vector3[2], _wrist = new Vector3[2], _hand = new Vector3[2];
    private readonly Vector3[] _hip = new Vector3[2], _knee = new Vector3[2], _ankle = new Vector3[2], _foot = new Vector3[2];
    private readonly float _rUpper, _rElbow, _rWrist, _rThigh, _rKnee, _rAnkle;

    public Mannequin(BodyModel body, float cell = 0.8f)
    {
        Body = body;
        _cell = cell;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var j = V(body.ShoulderJoint(side));
            var d = V(body.ArmDirection(side));
            _shoulder[i] = j;
            _elbow[i] = j + d * (float)(body.ArmLength * 0.47);
            _wrist[i] = j + d * (float)body.ArmLength;
            _hand[i] = _wrist[i] + d * 8.5f;
            var h = V(body.HipJoint(side));
            var len = (float)h.Y;
            _hip[i] = h;
            _knee[i] = new Vector3(h.X + side * len * 0.48f * 0.03f, h.Y - len * 0.48f, h.Z + 0.3f);
            _ankle[i] = new Vector3(h.X + side * (len - 7) * 0.03f, 7.5f, h.Z - 0.5f);
            _foot[i] = new Vector3(_ankle[i].X + side * 0.6f, 3.2f, _ankle[i].Z + 6.5f);
        }
        _rUpper = (float)body.UpperArmRadius;
        _rElbow = _rUpper * 0.78f;
        _rWrist = (float)body.WristRadius;
        _rThigh = (float)body.ThighRadius;
        _rKnee = _rThigh * 0.6f;
        _rAnkle = _rThigh * 0.36f;

        var halfW = (float)(body.ShoulderHalfWidth + (body.ArmLength + 18) * Math.Sin(body.ArmAngle * Math.PI / 180) + 7);
        _origin = new Vector3(-halfW, -2, -24);
        _nx = (int)Math.Ceiling(2 * halfW / cell) + 1;
        _ny = (int)Math.Ceiling((body.Height + 6) / cell) + 1;
        _nz = (int)Math.Ceiling(52 / cell) + 1;
        _sdf = new float[_nx * _ny * _nz];
        Parallel.For(0, _ny, y =>
        {
            for (var z = 0; z < _nz; z++)
            for (var x = 0; x < _nx; x++)
                _sdf[(y * _nz + z) * _nx + x] = Evaluate(_origin + new Vector3(x, y, z) * cell);
        });
    }

    private static Vector3 V(Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    // ------------------------------------------------------------------ analytic field

    private static float SmoothMin(float a, float b, float k)
    {
        var h = Math.Max(k - Math.Abs(a - b), 0) / k;
        return Math.Min(a, b) - h * h * k * 0.25f;
    }

    private static float SmoothMax(float a, float b, float k) => -SmoothMin(-a, -b, k);

    /// <summary>Distance to a cone between two spheres (iq's round cone).</summary>
    private static float RoundCone(Vector3 p, Vector3 a, Vector3 b, float r1, float r2)
    {
        var ba = b - a;
        var l2 = Vector3.Dot(ba, ba);
        var rr = r1 - r2;
        var a2 = l2 - rr * rr;
        var il2 = 1f / l2;
        var pa = p - a;
        var y = Vector3.Dot(pa, ba);
        var z = y - l2;
        var xv = pa * l2 - ba * y;
        var x2 = Vector3.Dot(xv, xv);
        var y2 = y * y * l2;
        var z2 = z * z * l2;
        var k = Math.Sign(rr) * rr * rr * x2;
        if (Math.Sign(z) * a2 * z2 > k) return MathF.Sqrt(x2 + z2) * il2 - r2;
        if (Math.Sign(y) * a2 * y2 < k) return MathF.Sqrt(x2 + y2) * il2 - r1;
        return (MathF.Sqrt(x2 * a2 * il2) + y * rr) * il2 - r1;
    }

    private static float Ellipsoid(Vector3 p, Vector3 c, Vector3 r)
    {
        var q = p - c;
        var k0 = (q / r).Length();
        var k1 = (q / (r * r)).Length();
        return k1 < 1e-6f ? -Math.Min(r.X, Math.Min(r.Y, r.Z)) : k0 * (k0 - 1) / k1;
    }

    private static float Ellipse2(float x, float z, float a, float b)
    {
        var k0 = MathF.Sqrt(x * x / (a * a) + z * z / (b * b));
        var k1 = MathF.Sqrt(x * x / (a * a * a * a) + z * z / (b * b * b * b));
        return k1 < 1e-6f ? -Math.Min(a, b) : k0 * (k0 - 1) / k1;
    }

    /// <summary>Signed distance (cm) of a point to the mannequin surface (negative inside).</summary>
    public float Evaluate(Vector3 p)
    {
        var b = Body;
        // torso: lofted elliptic sections between the crotch and the neck
        var (sa, sb, sz) = b.TorsoSection(p.Y);
        var torso = Ellipse2(p.X, p.Z - (float)sz, (float)sa, (float)sb);
        torso = SmoothMax(torso, (float)(b.CrotchY - 1) - p.Y, 6);
        torso = SmoothMax(torso, p.Y - (float)(b.NeckBaseY + 1), 2);
        {
            // buttocks and (for men) chest muscles give the profile some shape
            var (ha, hb, hz) = b.TorsoSection(b.HipY);
            var (ca, cb, cz) = b.TorsoSection(b.ChestY);
            for (var s = -1; s <= 1; s += 2)
            {
                var glute = Ellipsoid(p, new Vector3(s * (float)ha * 0.42f, (float)b.HipY - 1.5f, (float)(hz - hb * 0.5)), new Vector3((float)ha * 0.46f, 8.5f, (float)hb * 0.66f));
                torso = SmoothMin(torso, glute, 6);
                if (!b.Female)
                {
                    var pec = Ellipsoid(p, new Vector3(s * (float)ca * 0.42f, (float)b.ChestY + 3, (float)(cz + cb * 0.52)), new Vector3(7f, 5f, (float)cb * 0.4f));
                    torso = SmoothMin(torso, pec, 6);
                }
            }
        }
        if (b.Female)
        {
            for (var s = -1; s <= 1; s += 2)
            {
                var bust = Ellipsoid(p, new Vector3(s * (float)(sa * 0.42), (float)b.ChestY + 1.5f, (float)(sz + sb * 0.62)), new Vector3(6.5f, 6f, 5.5f));
                torso = SmoothMin(torso, bust, 4);
            }
        }
        // The arms part from the trunk at the armpit: cloth lies there in several layers and needs room between them.
        var ribs = (float)sa;
        var down = _shoulder[1].Y - p.Y;
        var axis = _shoulder[1].X + down * (_elbow[1].X - _shoulder[1].X) / (_shoulder[1].Y - _elbow[1].Y);
        var inner = axis - _rUpper - Math.Clamp(down / (_shoulder[1].Y - _elbow[1].Y), 0, 1) * (_rElbow - _rUpper);
        var split = (ribs + inner) / 2;
        var arch = ArmGap - 10 * Math.Max(0, (p.Y - (float)b.ChestY + 2) / 6);
        torso = SmoothMax(torso, Math.Abs(p.X) - split + arch, 2.5f);
        var d = torso;

        // neck and head
        var nb = (float)b.NeckBaseY;
        var neck = RoundCone(p, new Vector3(0, nb - 4, -1.2f), new Vector3(0, nb + 8, 0.2f), (float)b.NeckRadius * 0.98f, (float)b.NeckRadius * 0.86f);
        d = SmoothMin(d, neck, 3.5f);
        var hc = V(b.HeadCenter);
        var hr = (float)b.HeadRadius;
        // a skull, a narrower face and a chin; the bridge of the nose is only hinted at, a display head has no features
        var skull = Ellipsoid(p, hc + new Vector3(0, hr * 0.13f, -hr * 0.06f), new Vector3(hr * 0.79f, hr * 0.95f, hr * 0.92f));
        var face = Ellipsoid(p, hc + new Vector3(0, -hr * 0.36f, hr * 0.2f), new Vector3(hr * 0.6f, hr * 0.74f, hr * 0.68f));
        var head = SmoothMin(skull, face, hr * 0.4f);
        var chin = Ellipsoid(p, hc + new Vector3(0, -hr * 0.86f, hr * 0.46f), new Vector3(hr * 0.32f, hr * 0.24f, hr * 0.32f));
        head = SmoothMin(head, chin, hr * 0.35f);
        var bridge = RoundCone(p, hc + new Vector3(0, hr * 0.02f, hr * 0.78f), hc + new Vector3(0, -hr * 0.25f, hr * 0.83f), hr * 0.06f, hr * 0.09f);
        head = SmoothMin(head, bridge, hr * 0.4f);
        d = SmoothMin(d, head, 2.5f);

        for (var i = 0; i < 2; i++)
        {
            // arms
            var arm = RoundCone(p, _shoulder[i], _elbow[i], _rUpper, _rElbow);
            arm = SmoothMin(arm, RoundCone(p, _elbow[i], _wrist[i], _rElbow, _rWrist), JointBlend);
            var side = i == 0 ? -1f : 1f;
            if (Vector3.DistanceSquared(p, _hand[i]) < 24 * 24) arm = SmoothMin(arm, Hand(p, i, side), 1.6f);
            var deltoid = Ellipsoid(p, _shoulder[i] + new Vector3(side * 0.6f, 0.3f, 0), new Vector3(_rUpper * 1.12f, _rUpper * 1.08f, _rUpper * 1.12f));
            arm = SmoothMin(arm, deltoid, 3f);
            arm = SmoothMax(arm, split + arch - side * p.X, 2.5f);
            d = SmoothMin(d, arm, 3.5f);

            // legs
            var leg = RoundCone(p, _hip[i], _knee[i], _rThigh * 0.94f, _rKnee);
            leg = SmoothMin(leg, RoundCone(p, _knee[i], _ankle[i], _rKnee, _rAnkle), JointBlend);
            var foot = Ellipsoid(p, _foot[i], new Vector3(4.2f, 3.4f, 11.5f));
            leg = SmoothMin(leg, foot, 3);
            // the legs part at the crotch: without a gap between the thighs trousers could not close under the body
            var parted = LegGap - 8 * Math.Max(0, (p.Y - (float)b.CrotchY + 3) / 6);
            leg = SmoothMax(leg, parted - (i == 0 ? -1 : 1) * p.X, 2);
            d = SmoothMin(d, leg, 4);
        }
        return d;
    }

    /// <summary>A relaxed hand: a flat palm, four fingers held together and slightly bent, the thumb in front.</summary>
    private float Hand(Vector3 p, int i, float side)
    {
        var k = Math.Clamp((float)Body.ArmLength / 62, 0.6f, 1.1f);
        var down = Vector3.Normalize(_wrist[i] - _elbow[i]);
        var thigh = Vector3.Normalize(new Vector3(-side, 0, 0) - down * (-side * down.X));
        // the hand in its own directions: across the palm, towards the finger tips, to the front
        var q = p - _wrist[i];
        q = new Vector3(Vector3.Dot(q, thigh), Vector3.Dot(q, down), q.Z) / k;
        var hand = Ellipsoid(q, new Vector3(0.1f, 4.4f, 0), new Vector3(1.8f, 5.6f, 4.1f));
        // (the visible surface lies 0.4 cm further in, see Mesh)
        ReadOnlySpan<(float Z, float Length, float Radius)> fingers = [(2.75f, 7f, 1.15f), (0.95f, 7.8f, 1.2f), (-0.9f, 7.2f, 1.15f), (-2.65f, 5.6f, 1.05f)];
        foreach (var (z, length, radius) in fingers)
        {
            var (knuckle, joint) = (new Vector3(0.1f, 7.6f, z), new Vector3(0.45f, 7.6f + length * 0.5f, z * 0.97f));
            var finger = Math.Min(RoundCone(q, knuckle, joint, radius * 1.1f, radius), RoundCone(q, joint, new Vector3(1.5f, 7.6f + length, z * 0.9f), radius, radius * 0.85f));
            hand = SmoothMin(hand, finger, 0.5f);
        }
        var thumb = SmoothMin(RoundCone(q, new Vector3(0.5f, 1.8f, 2f), new Vector3(1.4f, 5.4f, 4.9f), 1.6f, 1.35f), RoundCone(q, new Vector3(1.4f, 5.4f, 4.9f), new Vector3(1.8f, 8.6f, 5.6f), 1.35f, 1.1f), 0.5f);
        return SmoothMin(hand, thumb, 1.2f) * k;
    }

    // ------------------------------------------------------------------ grid queries

    /// <summary>Signed distance and outward gradient (normalised) at p, from the sampled grid.</summary>
    public float Sample(Vector3 p, out Vector3 normal)
    {
        var g = (p - _origin) / _cell;
        var x0 = (int)MathF.Floor(g.X);
        var y0 = (int)MathF.Floor(g.Y);
        var z0 = (int)MathF.Floor(g.Z);
        if (x0 < 0 || y0 < 0 || z0 < 0 || x0 >= _nx - 1 || y0 >= _ny - 1 || z0 >= _nz - 1)
        {
            normal = Vector3.UnitY;
            return 100;
        }
        float fx = g.X - x0, fy = g.Y - y0, fz = g.Z - z0;
        var i000 = (y0 * _nz + z0) * _nx + x0;
        var sx = 1;
        var sz = _nx;
        var sy = _nx * _nz;
        float c000 = _sdf[i000], c100 = _sdf[i000 + sx], c010 = _sdf[i000 + sy], c110 = _sdf[i000 + sy + sx];
        float c001 = _sdf[i000 + sz], c101 = _sdf[i000 + sz + sx], c011 = _sdf[i000 + sy + sz], c111 = _sdf[i000 + sy + sz + sx];
        // trilinear value
        var c00 = c000 + (c100 - c000) * fx;
        var c10 = c010 + (c110 - c010) * fx;
        var c01 = c001 + (c101 - c001) * fx;
        var c11 = c011 + (c111 - c011) * fx;
        var c0 = c00 + (c10 - c00) * fy;
        var c1 = c01 + (c11 - c01) * fy;
        var v = c0 + (c1 - c0) * fz;
        // analytic derivatives of the trilinear interpolant
        var dx = ((c100 - c000) * (1 - fy) + (c110 - c010) * fy) * (1 - fz) + ((c101 - c001) * (1 - fy) + (c111 - c011) * fy) * fz;
        var dy = (c10 - c00) * (1 - fz) + (c11 - c01) * fz;
        var dz = c1 - c0;
        var grad = new Vector3(dx, dy, dz) / _cell;
        var len = grad.Length();
        if (len < 1e-5f)
        {
            normal = Vector3.UnitY;
            return v;
        }
        normal = grad / len;
        // a lofted field is not an exact distance; dividing by the gradient length corrects it to first order
        return v / Math.Max(len, 0.35f);
    }

    public float Distance(Vector3 p) => Sample(p, out _);

    /// <summary>Tape measure round the trunk (without the arms) at a height, held a little off the surface.</summary>
    public float Girth(float y, float off = 0)
    {
        const int rays = 90;
        var c = new Vector3(0, y, (float)Body.TorsoSection(y).Z);
        var ring = new Vector2[rays];
        for (var k = 0; k < rays; k++)
        {
            var (sin, cos) = MathF.SinCos(k * MathF.Tau / rays);
            var r = 2f;
            while (r < 40 && Distance(c + new Vector3(sin * r, 0, cos * r)) < off) r += 0.25f;
            ring[k] = new Vector2(sin, cos) * r;
        }
        float sum = 0;
        for (var k = 0; k < rays; k++) sum += Vector2.Distance(ring[k], ring[(k + 1) % rays]);
        return sum;
    }

    // ------------------------------------------------------------------ mesh

    /// <summary>The visible mannequin surface (built once, lazily). It is drawn slightly inside the collision surface
    /// so that the body never shows through tight cloth between simulation vertices.</summary>
    public TriMesh Mesh => _mesh ??= Inset(BuildMesh(), 0.4f);

    private static TriMesh Inset(TriMesh m, float d)
    {
        for (var i = 0; i < m.Positions.Length; i++) m.Positions[i] -= m.Normals[i] * d;
        return m;
    }

    private float At(int x, int y, int z) => _sdf[(y * _nz + z) * _nx + x];

    /// <summary>Naive surface nets: one vertex per surface cell, a quad per sign-changing grid edge.</summary>
    private TriMesh BuildMesh()
    {
        var cellVertex = new int[(_nx - 1) * (_ny - 1) * (_nz - 1)];
        Array.Fill(cellVertex, -1);
        var positions = new List<Vector3>();
        int CellIndex(int x, int y, int z) => (y * (_nz - 1) + z) * (_nx - 1) + x;

        for (var y = 0; y < _ny - 1; y++)
        for (var z = 0; z < _nz - 1; z++)
        for (var x = 0; x < _nx - 1; x++)
        {
            var inside = 0;
            for (var k = 0; k < 8; k++)
                if (At(x + (k & 1), y + ((k >> 1) & 1), z + ((k >> 2) & 1)) < 0) inside++;
            if (inside == 0 || inside == 8) continue;
            // average of edge crossings
            var sum = Vector3.Zero;
            var n = 0;
            for (var e = 0; e < 12; e++)
            {
                var (a, b) = CubeEdges[e];
                var pa = new Vector3(a & 1, (a >> 1) & 1, (a >> 2) & 1);
                var pb = new Vector3(b & 1, (b >> 1) & 1, (b >> 2) & 1);
                var va = At(x + (int)pa.X, y + (int)pa.Y, z + (int)pa.Z);
                var vb = At(x + (int)pb.X, y + (int)pb.Y, z + (int)pb.Z);
                if (va < 0 == vb < 0) continue;
                var t = va / (va - vb);
                sum += pa + (pb - pa) * t;
                n++;
            }
            var local = sum / n;
            var p = _origin + (new Vector3(x, y, z) + local) * _cell;
            // project onto the exact surface (two Newton steps on the analytic field)
            for (var it = 0; it < 2; it++)
            {
                const float h = 0.05f;
                var d0 = Evaluate(p);
                var gx = Evaluate(p + new Vector3(h, 0, 0)) - d0;
                var gy = Evaluate(p + new Vector3(0, h, 0)) - d0;
                var gz = Evaluate(p + new Vector3(0, 0, h)) - d0;
                var g = new Vector3(gx, gy, gz) / h;
                var l2 = g.LengthSquared();
                if (l2 < 1e-8f) break;
                var step = g * (d0 / l2);
                if (step.Length() > _cell) break;
                p -= step;
            }
            cellVertex[CellIndex(x, y, z)] = positions.Count;
            positions.Add(p);
        }

        var indices = new List<int>();
        // edges along each axis: the four cells sharing the edge form a quad
        for (var y = 1; y < _ny - 1; y++)
        for (var z = 1; z < _nz - 1; z++)
        for (var x = 1; x < _nx - 1; x++)
        {
            var v0 = At(x, y, z);
            // x edge (x,y,z)-(x+1,y,z): cells (x, y-1..y, z-1..z)
            if (x < _nx - 1)
            {
                var v1 = At(x + 1, y, z);
                if (v0 < 0 != v1 < 0)
                    Quad(indices, cellVertex[CellIndex(x, y - 1, z - 1)], cellVertex[CellIndex(x, y, z - 1)], cellVertex[CellIndex(x, y, z)], cellVertex[CellIndex(x, y - 1, z)], v0 < 0);
            }
            if (y < _ny - 1)
            {
                var v1 = At(x, y + 1, z);
                if (v0 < 0 != v1 < 0)
                    Quad(indices, cellVertex[CellIndex(x - 1, y, z - 1)], cellVertex[CellIndex(x - 1, y, z)], cellVertex[CellIndex(x, y, z)], cellVertex[CellIndex(x, y, z - 1)], v0 < 0);
            }
            if (z < _nz - 1)
            {
                var v1 = At(x, y, z + 1);
                if (v0 < 0 != v1 < 0)
                    Quad(indices, cellVertex[CellIndex(x - 1, y - 1, z)], cellVertex[CellIndex(x, y - 1, z)], cellVertex[CellIndex(x, y, z)], cellVertex[CellIndex(x - 1, y, z)], v0 < 0);
            }
        }

        var mesh = new TriMesh { Positions = positions.ToArray(), Indices = indices.ToArray() };
        // normals from the field gradient are smoother than face normals
        var normals = new Vector3[mesh.Positions.Length];
        Parallel.For(0, normals.Length, i =>
        {
            var p = mesh.Positions[i];
            const float h = 0.08f;
            var g = new Vector3(Evaluate(p + new Vector3(h, 0, 0)) - Evaluate(p - new Vector3(h, 0, 0)),
                Evaluate(p + new Vector3(0, h, 0)) - Evaluate(p - new Vector3(0, h, 0)),
                Evaluate(p + new Vector3(0, 0, h)) - Evaluate(p - new Vector3(0, 0, h)));
            normals[i] = g.LengthSquared() > 1e-12f ? Vector3.Normalize(g) : Vector3.UnitY;
        });
        mesh.Normals = normals;
        // make every triangle face outwards (agree with the field gradient)
        var ind = mesh.Indices;
        for (var t = 0; t < ind.Length; t += 3)
        {
            var fn = Vector3.Cross(mesh.Positions[ind[t + 1]] - mesh.Positions[ind[t]], mesh.Positions[ind[t + 2]] - mesh.Positions[ind[t]]);
            if (Vector3.Dot(fn, normals[ind[t]] + normals[ind[t + 1]] + normals[ind[t + 2]]) < 0)
                (ind[t + 1], ind[t + 2]) = (ind[t + 2], ind[t + 1]);
        }
        return mesh;
    }

    private static void Quad(List<int> idx, int a, int b, int c, int d, bool flip)
    {
        if (a < 0 || b < 0 || c < 0 || d < 0) return;
        if (flip)
        {
            idx.Add(a); idx.Add(c); idx.Add(b);
            idx.Add(a); idx.Add(d); idx.Add(c);
        }
        else
        {
            idx.Add(a); idx.Add(b); idx.Add(c);
            idx.Add(a); idx.Add(c); idx.Add(d);
        }
    }

    private static readonly (int, int)[] CubeEdges =
    [
        (0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7),
    ];

    // ------------------------------------------------------------------ cache

    private static readonly Dictionary<string, Mannequin> Cache = [];

    public static Mannequin For(BodyModel body)
    {
        var key = body.Key;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var m)) return m;
            m = new Mannequin(body);
            if (Cache.Count > 8) Cache.Clear();
            Cache[key] = m;
            return m;
        }
    }
}
