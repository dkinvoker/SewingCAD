using System.IO.Compression;
using System.Runtime.CompilerServices;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Rendering;

/// <summary>Linear RGB colour with components 0..1.</summary>
public readonly record struct Rgb(float R, float G, float B)
{
    public static Rgb FromHex(string? hex)
    {
        var (r, g, b) = Export.ColorUtil.Parse(hex);
        return new Rgb((float)r, (float)g, (float)b);
    }

    public static Rgb operator *(Rgb c, float k) => new(c.R * k, c.G * k, c.B * k);
    public static Rgb operator *(Rgb a, Rgb b) => new(a.R * b.R, a.G * b.G, a.B * b.B);
    public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public static Rgb Lerp(Rgb a, Rgb b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    public float Luminance => 0.299f * R + 0.587f * G + 0.114f * B;

    public uint ToBgra()
    {
        static uint C(float v) => (uint)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);
        return 0xFF000000u | (C(R) << 16) | (C(G) << 8) | C(B);
    }
}

/// <summary>A software raster target with a depth buffer. Pixels are stored as BGRA (0xAARRGGBB in a uint).</summary>
public sealed class RasterImage
{
    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }
    public float[] Depth { get; }

    public RasterImage(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new uint[width * height];
        Depth = new float[width * height];
        Array.Fill(Depth, float.MaxValue);
    }

    public void Clear(Rgb top, Rgb bottom)
    {
        for (var y = 0; y < Height; y++)
        {
            var c = Rgb.Lerp(top, bottom, y / (float)Math.Max(1, Height - 1)).ToBgra();
            Array.Fill(Pixels, c, y * Width, Width);
        }
        Array.Fill(Depth, float.MaxValue);
    }

    public void Clear(Rgb color) => Clear(color, color);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Blend(int x, int y, Rgb c, float alpha)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height || alpha <= 0) return;
        var i = y * Width + x;
        if (alpha >= 1)
        {
            Pixels[i] = c.ToBgra();
            return;
        }
        var p = Pixels[i];
        var r = ((p >> 16) & 255) / 255f;
        var g = ((p >> 8) & 255) / 255f;
        var b = (p & 255) / 255f;
        Pixels[i] = new Rgb(r + (c.R - r) * alpha, g + (c.G - g) * alpha, b + (c.B - b) * alpha).ToBgra();
    }

    /// <summary>Anti-aliased thick line (no depth test).</summary>
    public void Line(double x0, double y0, double x1, double y1, double width, Rgb c, float alpha = 1)
    {
        var minX = (int)Math.Floor(Math.Min(x0, x1) - width - 1);
        var maxX = (int)Math.Ceiling(Math.Max(x0, x1) + width + 1);
        var minY = (int)Math.Floor(Math.Min(y0, y1) - width - 1);
        var maxY = (int)Math.Ceiling(Math.Max(y0, y1) + width + 1);
        minX = Math.Max(0, minX);
        minY = Math.Max(0, minY);
        maxX = Math.Min(Width - 1, maxX);
        maxY = Math.Min(Height - 1, maxY);
        var dx = x1 - x0;
        var dy = y1 - y0;
        var len2 = dx * dx + dy * dy;
        var hw = width / 2;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            var px = x + 0.5 - x0;
            var py = y + 0.5 - y0;
            var t = len2 < 1e-9 ? 0 : Math.Clamp((px * dx + py * dy) / len2, 0, 1);
            var ex = px - t * dx;
            var ey = py - t * dy;
            var d = Math.Sqrt(ex * ex + ey * ey);
            var cov = Math.Clamp(hw + 0.5 - d, 0, 1);
            if (cov > 0) Blend(x, y, c, (float)cov * alpha);
        }
    }

    public void Polyline(IReadOnlyList<Vec2> pts, bool closed, double width, Rgb c, float alpha = 1)
    {
        for (var i = 0; i + 1 < pts.Count; i++) Line(pts[i].X, pts[i].Y, pts[i + 1].X, pts[i + 1].Y, width, c, alpha);
        if (closed && pts.Count > 2) Line(pts[^1].X, pts[^1].Y, pts[0].X, pts[0].Y, width, c, alpha);
    }

    /// <summary>Even-odd scanline polygon fill (no depth test).</summary>
    public void FillPolygon(IReadOnlyList<Vec2> pts, Rgb c, float alpha = 1)
    {
        if (pts.Count < 3) return;
        var minY = Math.Max(0, (int)Math.Floor(pts.Min(p => p.Y)));
        var maxY = Math.Min(Height - 1, (int)Math.Ceiling(pts.Max(p => p.Y)));
        var xs = new List<double>();
        for (var y = minY; y <= maxY; y++)
        {
            var sy = y + 0.5;
            xs.Clear();
            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
            {
                var a = pts[i];
                var b = pts[j];
                if ((a.Y > sy) != (b.Y > sy)) xs.Add(a.X + (sy - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            xs.Sort();
            for (var k = 0; k + 1 < xs.Count; k += 2)
            {
                var x0 = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5));
                var x1 = Math.Min(Width - 1, (int)Math.Floor(xs[k + 1] - 0.5));
                for (var x = x0; x <= x1; x++) Blend(x, y, c, alpha);
            }
        }
    }

    public void FillCircle(double cx, double cy, double r, Rgb c, float alpha = 1)
    {
        var x0 = Math.Max(0, (int)(cx - r - 1));
        var x1 = Math.Min(Width - 1, (int)(cx + r + 1));
        var y0 = Math.Max(0, (int)(cy - r - 1));
        var y1 = Math.Min(Height - 1, (int)(cy + r + 1));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
            var cov = Math.Clamp(r + 0.5 - d, 0, 1);
            if (cov > 0) Blend(x, y, c, (float)cov * alpha);
        }
    }

    /// <summary>Encodes the image as PNG (RGB, 8 bit).</summary>
    public byte[] ToPng()
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)Width);
        WriteBE(ihdr, 4, (uint)Height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // RGB
        WriteChunk(ms, "IHDR", ihdr);

        var raw = new byte[(Width * 3 + 1) * Height];
        var o = 0;
        for (var y = 0; y < Height; y++)
        {
            raw[o++] = 0;
            for (var x = 0; x < Width; x++)
            {
                var p = Pixels[y * Width + x];
                raw[o++] = (byte)(p >> 16);
                raw[o++] = (byte)(p >> 8);
                raw[o++] = (byte)p;
            }
        }
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true)) zs.Write(raw);
            WriteChunk(ms, "IDAT", z.ToArray());
        }
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static void WriteBE(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBE(len, 0, (uint)data.Length);
        s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t);
        s.Write(data);
        var crc = 0xFFFFFFFFu;
        foreach (var b in t.Concat(data)) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        var c = new byte[4];
        WriteBE(c, 0, crc ^ 0xFFFFFFFFu);
        s.Write(c);
    }
}
