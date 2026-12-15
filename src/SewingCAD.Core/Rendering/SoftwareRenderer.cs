using System.Numerics;
using System.Runtime.CompilerServices;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// CPU renderer for <see cref="Scene"/> (used for exports, the MCP server, tests and as a fallback when OpenGL is not
/// available). Deferred shading: triangles are rasterised into a visibility buffer, then every sample is shaded once with
/// the same physically based fabric model as the OpenGL view (<c>GlGarmentRenderer</c>), with shadow mapping,
/// screen-space ambient occlusion and supersampling.
/// </summary>
public sealed class SoftwareRenderer
{
    private readonly Scene _scene;
    private readonly OrbitCamera _cam;
    private readonly int _w, _h, _ss;
    private readonly int _sw, _sh;

    private Matrix4x4 _viewProj, _view;
    private Vector3 _eye;
    private Vector3 _keyW, _fillW, _rimW;

    // visibility buffer
    private float[] _depth = [];
    private short[] _obj = [];
    private int[] _tri = [];
    private float[] _b1 = [], _b2 = [];
    private float[] _viewZ = [];

    // per object screen data
    private Vector4[][] _clip = [];
    private float[][] _triTexels = [];
    private bool[][] _triFront = [];

    // shadow map
    private const int ShadowSize = 1536;
    private float[] _shadow = [];
    private Matrix4x4 _lightViewProj;
    private float _shadowTexel;

    public SoftwareRenderer(Scene scene, OrbitCamera cam, int width, int height, int supersample = 2)
    {
        _scene = scene;
        _cam = cam;
        _w = width;
        _h = height;
        _ss = Math.Clamp(supersample, 1, 3);
        _sw = _w * _ss;
        _sh = _h * _ss;
    }

    public static RasterImage Render(Scene scene, OrbitCamera cam, int width, int height, int supersample = 2) =>
        new SoftwareRenderer(scene, cam, width, height, supersample).Run();

    private RasterImage Run()
    {
        _view = _cam.View;
        _viewProj = _view * _cam.Projection(_w / (float)_h);
        _eye = _cam.Eye;
        Matrix4x4.Invert(_view, out var invView);
        _keyW = Vector3.Normalize(Vector3.TransformNormal(_scene.Lights.KeyDir, invView));
        _fillW = Vector3.Normalize(Vector3.TransformNormal(_scene.Lights.FillDir, invView));
        _rimW = Vector3.Normalize(Vector3.TransformNormal(_scene.Lights.RimDir, invView));

        BuildShadowMap();
        Rasterize();
        var ao = ComputeAo();
        var color = new Vector3[_sw * _sh];
        Parallel.For(0, _sh, y =>
        {
            for (var x = 0; x < _sw; x++)
            {
                var i = y * _sw + x;
                color[i] = _obj[i] < 0 ? Background(x, y) : ShadeSample(x, y, i, ao[i]);
            }
        });
        return Resolve(color);
    }

    // ================================================================== rasterisation

    private void Rasterize()
    {
        var n = _sw * _sh;
        _depth = new float[n];
        _obj = new short[n];
        _tri = new int[n];
        _b1 = new float[n];
        _b2 = new float[n];
        Array.Fill(_depth, float.MaxValue);
        Array.Fill(_obj, (short)-1);

        var objs = _scene.Objects;
        _clip = new Vector4[objs.Count][];
        _triTexels = new float[objs.Count][];
        _triFront = new bool[objs.Count][];
        for (var o = 0; o < objs.Count; o++)
        {
            var m = objs[o].Mesh;
            var clip = new Vector4[m.Positions.Length];
            for (var i = 0; i < clip.Length; i++)
            {
                var c = Vector4.Transform(new Vector4(m.Positions[i], 1), _viewProj);
                var iw = 1 / c.W;
                // screen x, y (pixels), z/w (depth), 1/w
                clip[i] = new Vector4((c.X * iw * 0.5f + 0.5f) * _sw, (0.5f - c.Y * iw * 0.5f) * _sh, c.Z * iw, iw);
            }
            _clip[o] = clip;
            var tc = m.Indices.Length / 3;
            var texels = new float[tc];
            var front = new bool[tc];
            var hasUv = m.Uvs.Length == m.Positions.Length;
            for (var t = 0; t < tc; t++)
            {
                var a = clip[m.Indices[t * 3]];
                var b = clip[m.Indices[t * 3 + 1]];
                var c = clip[m.Indices[t * 3 + 2]];
                var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                front[t] = area < 0; // counter-clockwise in a y-down screen
                if (hasUv)
                {
                    var ua = m.Uvs[m.Indices[t * 3]];
                    var ub = m.Uvs[m.Indices[t * 3 + 1]];
                    var uc = m.Uvs[m.Indices[t * 3 + 2]];
                    var uvArea = MathF.Abs((ub.X - ua.X) * (uc.Y - ua.Y) - (ub.Y - ua.Y) * (uc.X - ua.X));
                    texels[t] = MathF.Sqrt(uvArea / Math.Max(1e-6f, MathF.Abs(area))); // cm per pixel
                }
            }
            _triTexels[o] = texels;
            _triFront[o] = front;
        }

        var bands = Math.Max(1, Environment.ProcessorCount * 4);
        var bandH = (_sh + bands - 1) / bands;
        Parallel.For(0, bands, band =>
        {
            var y0 = band * bandH;
            var y1 = Math.Min(_sh, y0 + bandH);
            if (y0 >= y1) return;
            for (var o = 0; o < objs.Count; o++)
            {
                var m = objs[o].Mesh;
                var clip = _clip[o];
                var cull = !objs[o].Material.TwoSided;
                var idx = m.Indices;
                for (var t = 0; t < idx.Length / 3; t++)
                {
                    if (cull && !_triFront[o][t]) continue;
                    RasterTri(clip[idx[t * 3]], clip[idx[t * 3 + 1]], clip[idx[t * 3 + 2]], y0, y1, (short)o, t,
                        _sw, _depth, _obj, _tri, _b1, _b2);
                }
            }
        });

        _viewZ = new float[n];
        Parallel.For(0, _sh, y =>
        {
            for (var x = 0; x < _sw; x++)
            {
                var i = y * _sw + x;
                if (_obj[i] < 0) { _viewZ[i] = float.MaxValue; continue; }
                _viewZ[i] = -Vector3.Transform(WorldPos(i), _view).Z;
            }
        });
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RasterTri(Vector4 a, Vector4 b, Vector4 c, int bandY0, int bandY1, short obj, int tri, int width,
        float[] depth, short[]? objBuf, int[]? triBuf, float[]? b1Buf, float[]? b2Buf)
    {
        if (a.W <= 0 || b.W <= 0 || c.W <= 0) return;
        var minY = Math.Max(bandY0, (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        var maxY = Math.Min(bandY1 - 1, (int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        if (minY > maxY) return;
        var minX = Math.Max(0, (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
        var maxX = Math.Min(width - 1, (int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        if (minX > maxX) return;
        var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (MathF.Abs(area) < 1e-8f) return;
        var inv = 1 / area;
        for (var y = minY; y <= maxY; y++)
        {
            var py = y + 0.5f;
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5f;
                var w0 = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) * inv;
                var w1 = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) * inv;
                var w2 = 1 - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                var z = a.Z * w0 + b.Z * w1 + c.Z * w2;
                var i = y * width + x;
                if (z >= depth[i]) continue;
                depth[i] = z;
                if (objBuf == null) continue;
                objBuf[i] = obj;
                triBuf![i] = tri;
                // perspective-correct barycentrics
                var q0 = w0 * a.W;
                var q1 = w1 * b.W;
                var q2 = w2 * c.W;
                var s = 1 / (q0 + q1 + q2);
                b1Buf![i] = q1 * s;
                b2Buf![i] = q2 * s;
            }
        }
    }

    private Vector3 WorldPos(int i)
    {
        var m = _scene.Objects[_obj[i]].Mesh;
        var t = _tri[i] * 3;
        float b1 = _b1[i], b2 = _b2[i];
        return m.Positions[m.Indices[t]] * (1 - b1 - b2) + m.Positions[m.Indices[t + 1]] * b1 + m.Positions[m.Indices[t + 2]] * b2;
    }

    // ================================================================== shadows

    private void BuildShadowMap()
    {
        var (min, max) = _scene.Bounds();
        if (min.X > max.X) return;
        var center = (min + max) / 2;
        var radius = (max - min).Length() / 2 + 5;
        var lightView = Matrix4x4.CreateLookAt(center + _keyW * (radius + 50), center, Math.Abs(_keyW.Y) > 0.95f ? Vector3.UnitZ : Vector3.UnitY);
        var lightProj = Matrix4x4.CreateOrthographic(radius * 2, radius * 2, 1, radius * 2 + 100);
        _lightViewProj = lightView * lightProj;
        _shadowTexel = radius * 2 / ShadowSize;
        _shadow = new float[ShadowSize * ShadowSize];
        Array.Fill(_shadow, float.MaxValue);
        var objs = _scene.Objects.Where(o => o.CastShadow).ToList();
        var verts = objs.Select(o => o.Mesh.Positions.Select(p =>
        {
            var c = Vector4.Transform(new Vector4(p, 1), _lightViewProj);
            return new Vector4((c.X * 0.5f + 0.5f) * ShadowSize, (0.5f - c.Y * 0.5f) * ShadowSize, c.Z, 1);
        }).ToArray()).ToList();
        var bands = Math.Max(1, Environment.ProcessorCount * 2);
        var bandH = (ShadowSize + bands - 1) / bands;
        Parallel.For(0, bands, band =>
        {
            var y0 = band * bandH;
            var y1 = Math.Min(ShadowSize, y0 + bandH);
            for (var o = 0; o < objs.Count; o++)
            {
                var idx = objs[o].Mesh.Indices;
                var v = verts[o];
                for (var t = 0; t < idx.Length; t += 3)
                    RasterTri(v[idx[t]], v[idx[t + 1]], v[idx[t + 2]], y0, y1, 0, 0, ShadowSize, _shadow, null, null, null, null);
            }
        });
    }

    /// <summary>Fraction of key light reaching p (soft PCF).</summary>
    private float ShadowFactor(Vector3 p, Vector3 n)
    {
        if (_shadow.Length == 0) return 1;
        var pp = p + n * (_shadowTexel * 1.5f);
        var c = Vector4.Transform(new Vector4(pp, 1), _lightViewProj);
        var sx = (c.X * 0.5f + 0.5f) * ShadowSize;
        var sy = (0.5f - c.Y * 0.5f) * ShadowSize;
        var z = c.Z - 0.0015f;
        float lit = 0;
        var count = 0;
        for (var k = 0; k < PoissonDisk.Length; k++)
        {
            var o = PoissonDisk[k] * 2.2f;
            var x = (int)(sx + o.X);
            var y = (int)(sy + o.Y);
            count++;
            if ((uint)x >= ShadowSize || (uint)y >= ShadowSize) { lit++; continue; }
            if (z <= _shadow[y * ShadowSize + x]) lit++;
        }
        return lit / count;
    }

    private static readonly Vector2[] PoissonDisk =
    [
        new(-0.94f, -0.40f), new(0.95f, -0.77f), new(-0.09f, -0.93f), new(0.34f, 0.29f),
        new(-0.92f, 0.46f), new(-0.38f, 0.83f), new(0.97f, 0.57f), new(0.45f, -0.55f),
        new(-0.26f, -0.16f), new(0.11f, 0.97f), new(-0.6f, 0.05f), new(0.7f, 0.1f),
    ];

    // ================================================================== ambient occlusion

    private float[] ComputeAo()
    {
        var ao = new float[_sw * _sh];
        // radius ~ 6 cm in screen pixels at the target distance
        var pxPerCm = _sh / (2 * _cam.Distance * MathF.Tan(_cam.FovY * MathF.PI / 360));
        var radius = 6 * pxPerCm;
        var step = Math.Max(1, _ss);
        Parallel.For(0, _sh, y =>
        {
            for (var x = 0; x < _sw; x++)
            {
                var i = y * _sw + x;
                if (_obj[i] < 0) { ao[i] = 1; continue; }
                var z0 = _viewZ[i];
                float occ = 0;
                var hash = (uint)(x * 73856093 ^ y * 19349663);
                var rot = (hash % 628) / 100f;
                for (var k = 0; k < AoKernel.Length; k++)
                {
                    var kv = AoKernel[k];
                    var (s, c) = MathF.SinCos(rot);
                    var ox = (kv.X * c - kv.Y * s) * radius;
                    var oy = (kv.X * s + kv.Y * c) * radius;
                    var sx = x + (int)ox;
                    var sy = y + (int)oy;
                    if ((uint)sx >= _sw || (uint)sy >= _sh) continue;
                    var zs = _viewZ[sy * _sw + sx];
                    var dz = z0 - zs; // positive: neighbour is closer to the camera
                    if (dz > 0.15f && dz < 8f) occ += 1 - dz / 8f;
                }
                ao[i] = Math.Clamp(1 - occ / AoKernel.Length * 1.6f, 0.25f, 1);
            }
        });
        _ = step;
        return ao;
    }

    private static readonly Vector2[] AoKernel = Enumerable.Range(0, 16).Select(k =>
    {
        var a = k * 2.399963f;
        var r = MathF.Sqrt((k + 0.5f) / 16f);
        return new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
    }).ToArray();

    // ================================================================== shading

    private Vector3 Background(int x, int y)
    {
        var t = y / (float)Math.Max(1, _sh - 1);
        var bg = Vector3.Lerp(_scene.BackgroundTop, _scene.BackgroundBottom, t);
        if (_scene.FloorY is not { } fy) return bg;
        // ray to the floor plane: soft shadow catcher
        Matrix4x4.Invert(_viewProj, out var inv);
        var nx = (x + 0.5f) / _sw * 2 - 1;
        var ny = 1 - (y + 0.5f) / _sh * 2;
        var p0 = Vector4.Transform(new Vector4(nx, ny, 0, 1), inv);
        var p1 = Vector4.Transform(new Vector4(nx, ny, 1, 1), inv);
        var a = new Vector3(p0.X, p0.Y, p0.Z) / p0.W;
        var b = new Vector3(p1.X, p1.Y, p1.Z) / p1.W;
        var d = b - a;
        if (MathF.Abs(d.Y) < 1e-6f) return bg;
        var tt = (fy - a.Y) / d.Y;
        if (tt <= 0) return bg;
        var hit = a + d * tt;
        var sh = ShadowFactor(hit, Vector3.UnitY);
        // contact darkening under the feet
        var r = new Vector2(hit.X, hit.Z).Length();
        var contact = MathF.Exp(-r * r / (2 * 18 * 18)) * 0.25f;
        var dark = (1 - sh) * 0.32f + contact;
        return bg * (1 - Math.Clamp(dark, 0, 0.6f));
    }

    private Vector3 ShadeSample(int x, int y, int i, float ao)
    {
        var oi = _obj[i];
        var so = _scene.Objects[oi];
        var m = so.Mesh;
        var mat = so.Material;
        var t = _tri[i];
        int ia = m.Indices[t * 3], ib = m.Indices[t * 3 + 1], ic = m.Indices[t * 3 + 2];
        float b1 = _b1[i], b2 = _b2[i], b0 = 1 - b1 - b2;
        var p = m.Positions[ia] * b0 + m.Positions[ib] * b1 + m.Positions[ic] * b2;
        var n = Vector3.Normalize(m.Normals[ia] * b0 + m.Normals[ib] * b1 + m.Normals[ic] * b2);
        var front = _triFront[oi][t];
        var v = Vector3.Normalize(_eye - p);

        var albedo = mat.BaseColor;
        var rough = mat.Roughness;
        var texAo = 1f;
        var hasUv = m.Uvs.Length == m.Positions.Length;
        Vector2 uv = default;
        if (hasUv)
        {
            uv = m.Uvs[ia] * b0 + m.Uvs[ib] * b1 + m.Uvs[ic] * b2;
            var cmPerPx = _triTexels[oi][t];
            if (mat.Pattern is { } pat)
            {
                var s = pat.Sample(uv.X / mat.PatternTileCm, uv.Y / mat.PatternTileCm, cmPerPx / mat.PatternTileCm * pat.Width);
                albedo = new Vector3(ColorSpace.ToLinear(s.X), ColorSpace.ToLinear(s.Y), ColorSpace.ToLinear(s.Z));
            }
            if (mat.Fabric is { } fab)
            {
                var tile = fab.TileCm * mat.FabricScale;
                var fu = uv.X / tile;
                var fv = uv.Y / tile;
                var footprint = cmPerPx / tile * fab.Detail.Width;
                var d = fab.Detail.Sample(fu, fv, footprint);
                albedo *= 1 + (d.X * 2 - 1) * mat.DetailStrength;
                rough = Math.Clamp(d.Y * mat.Roughness / 0.8f, 0.2f, 1);
                texAo = 1 - (0.45f - 0.45f * d.Z) * mat.DetailStrength;
                if (so.Tangents is { } tans)
                {
                    var nm = fab.Normal.Sample(fu, fv, footprint);
                    var tan4 = tans[ia] * b0 + tans[ib] * b1 + tans[ic] * b2;
                    var tan = new Vector3(tan4.X, tan4.Y, tan4.Z);
                    tan = Vector3.Normalize(tan - n * Vector3.Dot(n, tan));
                    var bit = Vector3.Cross(n, tan) * (tan4.W < 0 ? -1 : 1);
                    var nx = (nm.X * 2 - 1) * mat.NormalStrength;
                    var ny = -(nm.Y * 2 - 1) * mat.NormalStrength; // image rows grow with v: GL green points to -v
                    var nz = nm.Z * 2 - 1;
                    n = Vector3.Normalize(tan * nx + bit * ny + n * Math.Max(0.2f, nz));
                }
            }
            if (mat.Overlay is { } ov && mat.OverlayRect.Z > 0)
            {
                var ou = (uv.X - mat.OverlayRect.X) / mat.OverlayRect.Z;
                var ovv = (uv.Y - mat.OverlayRect.Y) / mat.OverlayRect.W;
                if (ou is >= 0 and <= 1 && ovv is >= 0 and <= 1)
                {
                    var fp = cmPerPx / mat.OverlayRect.Z * ov.Width;
                    var s = ov.Sample(ou, ovv, fp);
                    if (s.W > 0.003f)
                    {
                        var c = new Vector3(ColorSpace.ToLinear(s.X), ColorSpace.ToLinear(s.Y), ColorSpace.ToLinear(s.Z));
                        albedo = Vector3.Lerp(albedo, c, s.W);
                        rough = rough + (0.6f - rough) * s.W;
                    }
                    if (mat.OverlayHeight is { } oh && so.Tangents is { } tans2)
                    {
                        var du = 1f / oh.Width;
                        var h0 = oh.Sample(ou, ovv, fp).X;
                        var hx = oh.Sample(ou + du, ovv, fp).X;
                        var hy = oh.Sample(ou, ovv + du, fp).X;
                        var tan4 = tans2[ia] * b0 + tans2[ib] * b1 + tans2[ic] * b2;
                        var tan = Vector3.Normalize(new Vector3(tan4.X, tan4.Y, tan4.Z));
                        var bit = Vector3.Cross(n, tan) * (tan4.W < 0 ? -1 : 1);
                        var k = 1.6f;
                        n = Vector3.Normalize(n - tan * ((hx - h0) * k) - bit * ((hy - h0) * k));
                    }
                }
            }
        }

        if (!front)
        {
            n = -n;
            albedo *= mat.BackFactor;
        }
        if (Vector3.Dot(n, v) < 0) n = Vector3.Normalize(n - v * (Vector3.Dot(n, v) * 1.05f));

        var shadow = ShadowFactor(p, n);
        var lights = _scene.Lights;
        var col = Shading.Ambient(albedo, n, lights.SkyColor, lights.GroundColor) * (ao * texAo);
        col += Shading.Direct(albedo, n, v, _keyW, lights.KeyColor * shadow, rough, mat.F0, mat.Metallic, mat.Sheen);
        col += Shading.Direct(albedo, n, v, _fillW, lights.FillColor, rough, mat.F0, mat.Metallic, mat.Sheen) * (0.5f + 0.5f * ao);
        col += Shading.Direct(albedo, n, v, _rimW, lights.RimColor, rough, mat.F0, mat.Metallic, mat.Sheen) * ao;
        return col;
    }

    // ================================================================== output

    private RasterImage Resolve(Vector3[] color)
    {
        var img = new RasterImage(_w, _h);
        var inv = 1f / (_ss * _ss);
        Parallel.For(0, _h, y =>
        {
            for (var x = 0; x < _w; x++)
            {
                var sum = Vector3.Zero;
                for (var sy = 0; sy < _ss; sy++)
                for (var sx = 0; sx < _ss; sx++)
                    sum += Shading.ToneMap(color[(y * _ss + sy) * _sw + x * _ss + sx]);
                var c = sum * inv;
                img.Pixels[y * _w + x] = new Rgb(c.X, c.Y, c.Z).ToBgra();
            }
        });
        return img;
    }
}

/// <summary>Lighting model shared with the OpenGL shaders (keep both in sync).</summary>
public static class Shading
{
    public static Vector3 Ambient(Vector3 albedo, Vector3 n, Vector3 sky, Vector3 ground)
    {
        var t = n.Y * 0.5f + 0.5f;
        return albedo * Vector3.Lerp(ground, sky, t);
    }

    public static Vector3 Direct(Vector3 albedo, Vector3 n, Vector3 v, Vector3 l, Vector3 lightColor, float rough, float f0, float metallic, float sheen)
    {
        var nl = Vector3.Dot(n, l);
        // wrapped diffuse: light bleeds softly around folds, like real cloth
        const float wrap = 0.3f;
        var diff = Math.Max(0, (nl + wrap) / (1 + wrap));
        var nv = Math.Max(1e-3f, Vector3.Dot(n, v));
        var h = Vector3.Normalize(l + v);
        var nh = Math.Max(0, Vector3.Dot(n, h));
        var vh = Math.Max(0, Vector3.Dot(v, h));
        var nlc = Math.Max(0, nl);
        var color = albedo * (diff * (1 - metallic));
        if (nlc > 0)
        {
            var a = Math.Max(0.05f, rough * rough);
            var a2 = a * a;
            var dd = nh * nh * (a2 - 1) + 1;
            var dGgx = a2 / (MathF.PI * dd * dd);
            var k = a / 2;
            var g = nlc / (nlc * (1 - k) + k) * (nv / (nv * (1 - k) + k));
            var specF0 = Vector3.Lerp(new Vector3(f0), albedo, metallic);
            var fres = specF0 + (Vector3.One - specF0) * MathF.Pow(1 - vh, 5);
            color += fres * (dGgx * g / (4 * nlc * nv) * nlc);
            if (sheen > 0)
            {
                // Charlie sheen distribution with a soft visibility term
                const float sr = 0.45f;
                var inv = 1 / sr;
                var sin2 = Math.Max(0, 1 - nh * nh);
                var dCharlie = (2 + inv) * MathF.Pow(sin2, inv * 0.5f) / (2 * MathF.PI);
                var vis = 1 / (4 * (nlc + nv - nlc * nv));
                var sheenColor = Vector3.Lerp(albedo, Vector3.One, 0.5f) * sheen;
                color += sheenColor * (dCharlie * vis * nlc);
            }
        }
        return color * lightColor;
    }

    /// <summary>Filmic tone mapping (ACES fit) and sRGB encoding.</summary>
    public static Vector3 ToneMap(Vector3 c)
    {
        c *= 0.85f;
        var x = (c * (c * 2.51f + new Vector3(0.03f))) / (c * (c * 2.43f + new Vector3(0.59f)) + new Vector3(0.14f));
        x = Vector3.Clamp(x, Vector3.Zero, Vector3.One);
        return new Vector3(ColorSpace.ToSrgb(x.X), ColorSpace.ToSrgb(x.Y), ColorSpace.ToSrgb(x.Z));
    }
}
