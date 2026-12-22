using System.Numerics;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// Anti-aliased 2D drawing in a piece's own coordinates (cm), producing a decal texture (colour + coverage) and a
/// height map. Stitches, embroidery, labels and patches are painted here, so on the 3D garment they stay fixed to the
/// fabric and bend with it.
/// </summary>
public sealed class OverlayCanvas
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Area covered, in cm: x, y, width, height.</summary>
    public Vector4 Rect { get; }
    public float PxPerCm { get; }
    private readonly Vector3[] _color; // premultiplied, linear
    private readonly float[] _alpha;
    private readonly float[] _height;
    public bool IsEmpty { get; private set; } = true;

    public OverlayCanvas(float x, float y, float w, float h, float pxPerCm, int maxSize = 2048)
    {
        PxPerCm = Math.Min(pxPerCm, maxSize / Math.Max(w, h));
        Width = Math.Max(4, (int)MathF.Ceiling(w * PxPerCm));
        Height = Math.Max(4, (int)MathF.Ceiling(h * PxPerCm));
        Rect = new Vector4(x, y, Width / PxPerCm, Height / PxPerCm);
        _color = new Vector3[Width * Height];
        _alpha = new float[Width * Height];
        _height = new float[Width * Height];
    }

    /// <summary>Paints everything as seen from the other side of the vertical line at this x (cm); null paints it as given.</summary>
    public float? MirrorAt { get; set; }

    private Vector2 ToPx(Vector2 cm) => new(((MirrorAt is { } at ? 2 * at - cm.X : cm.X) - Rect.X) * PxPerCm, (cm.Y - Rect.Y) * PxPerCm);

    private void Put(int x, int y, Vector3 c, float a, float h)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height || a <= 0) return;
        var i = y * Width + x;
        a = Math.Min(1, a);
        _color[i] = _color[i] * (1 - a) + c * a;
        _alpha[i] = _alpha[i] * (1 - a) + a;
        if (h > 0) _height[i] = Math.Max(_height[i], h * a);
        else if (h < 0) _height[i] += h * a;
        IsEmpty = false;
    }

    /// <summary>Only changes the height (a seam's ditch, a fold).</summary>
    public void Groove(Vector2 a, Vector2 b, float widthCm, float depth) => Segment(a, b, widthCm, Vector3.Zero, 0, -depth, true);

    /// <summary>A round-capped line segment. Colour is linear RGB.</summary>
    public void Segment(Vector2 a, Vector2 b, float widthCm, Vector3 color, float alpha, float height = 0, bool heightOnly = false)
    {
        var pa = ToPx(a);
        var pb = ToPx(b);
        var r = Math.Max(0.35f, widthCm * PxPerCm / 2);
        var x0 = (int)MathF.Floor(Math.Min(pa.X, pb.X) - r - 1);
        var x1 = (int)MathF.Ceiling(Math.Max(pa.X, pb.X) + r + 1);
        var y0 = (int)MathF.Floor(Math.Min(pa.Y, pb.Y) - r - 1);
        var y1 = (int)MathF.Ceiling(Math.Max(pa.Y, pb.Y) + r + 1);
        x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(Width - 1, x1); y1 = Math.Min(Height - 1, y1);
        var ab = pb - pa;
        var l2 = ab.LengthSquared();
        // thin lines fade instead of getting thinner than a pixel
        var fade = Math.Min(1, widthCm * PxPerCm);
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            var t = l2 < 1e-8f ? 0 : Math.Clamp(Vector2.Dot(p - pa, ab) / l2, 0, 1);
            var d = Vector2.Distance(p, pa + ab * t);
            var cov = Math.Clamp(r + 0.5f - d, 0, 1) * fade;
            if (cov <= 0) continue;
            // rounded profile: higher in the middle of the thread
            var prof = MathF.Sqrt(Math.Max(0, 1 - d * d / (r * r + 1e-6f)));
            if (heightOnly)
            {
                var i = y * Width + x;
                _height[i] += height * cov * (0.5f + 0.5f * prof);
                IsEmpty = false;
            }
            else Put(x, y, color * (0.8f + 0.2f * prof), cov * alpha, height * (0.4f + 0.6f * prof));
        }
    }

    public void Polyline(IReadOnlyList<Vector2> pts, float widthCm, Vector3 color, float alpha, float height = 0, float dashCm = 0, float gapCm = 0)
    {
        if (dashCm <= 0)
        {
            for (var i = 0; i + 1 < pts.Count; i++) Segment(pts[i], pts[i + 1], widthCm, color, alpha, height);
            return;
        }
        // dashed (machine stitches): stitch of dashCm, gap of gapCm, laid along the arc length of the whole line
        var period = dashCm + gapCm;
        var arc = new float[pts.Count];
        for (var i = 1; i < pts.Count; i++) arc[i] = arc[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
        var total = arc[^1];
        Vector2 At(float d)
        {
            var k = Array.BinarySearch(arc, d);
            if (k >= 0) return pts[k];
            k = ~k;
            if (k <= 0) return pts[0];
            if (k >= pts.Count) return pts[^1];
            var l = arc[k] - arc[k - 1];
            return l < 1e-9f ? pts[k] : Vector2.Lerp(pts[k - 1], pts[k], (d - arc[k - 1]) / l);
        }
        var count = (int)MathF.Ceiling(total / period);
        for (var n = 0; n < count; n++)
        {
            var d0 = n * period;
            var d1 = Math.Min(total, d0 + dashCm);
            if (d1 <= d0) break;
            // a stitch follows the line; split it at corners
            var prev = At(d0);
            var pieces = Math.Max(1, (int)MathF.Ceiling((d1 - d0) / 0.25f));
            for (var k = 1; k <= pieces; k++)
            {
                var cur = At(d0 + (d1 - d0) * k / pieces);
                Segment(prev, cur, widthCm, color, alpha, height);
                prev = cur;
            }
        }
    }

    public void FillPolygon(IReadOnlyList<Vector2> pts, Vector3 color, float alpha, float height = 0)
    {
        if (pts.Count < 3) return;
        var px = pts.Select(ToPx).ToArray();
        var x0 = Math.Max(0, (int)MathF.Floor(px.Min(p => p.X)));
        var x1 = Math.Min(Width - 1, (int)MathF.Ceiling(px.Max(p => p.X)));
        var y0 = Math.Max(0, (int)MathF.Floor(px.Min(p => p.Y)));
        var y1 = Math.Min(Height - 1, (int)MathF.Ceiling(px.Max(p => p.Y)));
        if (x1 < x0 || y1 < y0 || px.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y))) return;
        // 4x4 supersampled coverage along scanlines
        const int ss = 4;
        var cover = new float[x1 - x0 + 2];
        var xs = new List<float>();
        for (var y = y0; y <= y1; y++)
        {
            Array.Clear(cover);
            for (var sy = 0; sy < ss; sy++)
            {
                var fy = y + (sy + 0.5f) / ss;
                xs.Clear();
                for (int i = 0, j = px.Length - 1; i < px.Length; j = i++)
                    if (px[i].Y > fy != px[j].Y > fy)
                        xs.Add(px[i].X + (fy - px[i].Y) / (px[j].Y - px[i].Y) * (px[j].X - px[i].X));
                xs.Sort();
                for (var k = 0; k + 1 < xs.Count; k += 2)
                {
                    var a = Math.Max(x0, xs[k]);
                    var b = Math.Min(x1 + 1, xs[k + 1]);
                    for (var x = (int)MathF.Floor(a); x < b && x <= x1; x++)
                    {
                        var l = Math.Max(a, x);
                        var r = Math.Min(b, x + 1);
                        if (r > l) cover[x - x0] += (r - l) / ss;
                    }
                }
            }
            for (var x = x0; x <= x1; x++)
                if (cover[x - x0] > 0) Put(x, y, color, cover[x - x0] * alpha, height);
        }
    }

    public void FillCircle(Vector2 c, float r, Vector3 color, float alpha, float height = 0)
    {
        var pts = new List<Vector2>();
        var n = Math.Clamp((int)(r * PxPerCm * 2), 12, 96);
        for (var i = 0; i < n; i++)
        {
            var t = i * MathF.Tau / n;
            pts.Add(c + new Vector2(MathF.Cos(t), MathF.Sin(t)) * r);
        }
        FillPolygon(pts, color, alpha, height);
    }

    public void Text(string text, Vector2 center, float heightCm, Vector3 color, float strokeCm, float raise = 0.3f)
    {
        var w = (float)StrokeFont.MeasureWidth(text, heightCm);
        foreach (var stroke in StrokeFont.LayoutPoints(text, center.X - w / 2, center.Y - heightCm / 2, heightCm))
            Polyline(stroke.Select(p => new Vector2((float)p.X, (float)p.Y)).ToList(), strokeCm, color, 1, raise);
    }

    /// <summary>Decal texture (sRGB, straight alpha) and height map (R).</summary>
    public (Texture2D Color, Texture2D Height) ToTextures()
    {
        var c = new byte[Width * Height * 4];
        var h = new byte[Width * Height * 4];
        for (var i = 0; i < _alpha.Length; i++)
        {
            var a = _alpha[i];
            var col = a > 1e-4f ? _color[i] / a : Vector3.Zero;
            c[i * 4] = (byte)(ColorSpace.ToSrgb(Math.Clamp(col.X, 0, 1)) * 255 + 0.5f);
            c[i * 4 + 1] = (byte)(ColorSpace.ToSrgb(Math.Clamp(col.Y, 0, 1)) * 255 + 0.5f);
            c[i * 4 + 2] = (byte)(ColorSpace.ToSrgb(Math.Clamp(col.Z, 0, 1)) * 255 + 0.5f);
            c[i * 4 + 3] = (byte)(Math.Clamp(a, 0, 1) * 255 + 0.5f);
            var hv = (byte)(Math.Clamp(0.5f + _height[i] * 0.5f, 0, 1) * 255 + 0.5f);
            h[i * 4] = h[i * 4 + 1] = h[i * 4 + 2] = hv;
            h[i * 4 + 3] = 255;
        }
        // colour bleeds into transparent texels so filtering at the edges of decals does not darken them
        Dilate(c);
        return (new Texture2D(Width, Height, c, true, false), new Texture2D(Width, Height, h, true, false));
    }

    private void Dilate(byte[] c)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            var src = (byte[])c.Clone();
            for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var i = (y * Width + x) * 4;
                if (src[i + 3] > 0) continue;
                int r = 0, g = 0, b = 0, n = 0;
                for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if ((uint)xx >= (uint)Width || (uint)yy >= (uint)Height) continue;
                    var j = (yy * Width + xx) * 4;
                    if (src[j + 3] == 0) continue;
                    r += src[j]; g += src[j + 1]; b += src[j + 2]; n++;
                }
                if (n == 0) continue;
                c[i] = (byte)(r / n); c[i + 1] = (byte)(g / n); c[i + 2] = (byte)(b / n);
            }
        }
    }
}
