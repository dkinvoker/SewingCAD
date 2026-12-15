using System.Numerics;
using System.Runtime.CompilerServices;

namespace SewingCAD.Core.Rendering;

/// <summary>RGBA8 texture with a mip chain, sampled with wrapping (tiles) or clamping (overlays).</summary>
public sealed class Texture2D
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Mip levels, level 0 = full size. Pixels are RGBA bytes.</summary>
    public List<(int W, int H, byte[] Data)> Levels { get; } = [];
    public bool Wrap { get; init; } = true;

    public Texture2D(int width, int height, byte[] rgba, bool buildMips = true, bool wrap = true)
    {
        Width = width;
        Height = height;
        Wrap = wrap;
        Levels.Add((width, height, rgba));
        if (buildMips) BuildMips();
    }

    public byte[] Data => Levels[0].Data;

    public void BuildMips()
    {
        Levels.RemoveRange(1, Levels.Count - 1);
        var (w, h, d) = Levels[0];
        while (w > 1 || h > 1)
        {
            var nw = Math.Max(1, w / 2);
            var nh = Math.Max(1, h / 2);
            var nd = new byte[nw * nh * 4];
            for (var y = 0; y < nh; y++)
            for (var x = 0; x < nw; x++)
            for (var c = 0; c < 4; c++)
            {
                int x0 = Math.Min(w - 1, x * 2), x1 = Math.Min(w - 1, x * 2 + 1), y0 = Math.Min(h - 1, y * 2), y1 = Math.Min(h - 1, y * 2 + 1);
                var s = d[(y0 * w + x0) * 4 + c] + d[(y0 * w + x1) * 4 + c] + d[(y1 * w + x0) * 4 + c] + d[(y1 * w + x1) * 4 + c];
                nd[(y * nw + x) * 4 + c] = (byte)((s + 2) >> 2);
            }
            Levels.Add((nw, nh, nd));
            (w, h, d) = (nw, nh, nd);
        }
    }

    /// <summary>Loads a JPEG/PNG image.</summary>
    public static Texture2D Load(byte[] file, bool wrap = true)
    {
        var img = StbImageSharp.ImageResult.FromMemory(file, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        return new Texture2D(img.Width, img.Height, img.Data, true, wrap);
    }

    /// <summary>Bilinear sample of one mip level; u, v in texture units (1 = full width).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector4 SampleLevel(int level, float u, float v)
    {
        var (w, h, d) = Levels[level];
        var x = u * w - 0.5f;
        var y = v * h - 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        int x1 = x0 + 1, y1 = y0 + 1;
        if (Wrap)
        {
            x0 = Mod(x0, w); x1 = Mod(x1, w); y0 = Mod(y0, h); y1 = Mod(y1, h);
        }
        else
        {
            x0 = Math.Clamp(x0, 0, w - 1); x1 = Math.Clamp(x1, 0, w - 1); y0 = Math.Clamp(y0, 0, h - 1); y1 = Math.Clamp(y1, 0, h - 1);
        }
        var a = Px(d, (y0 * w + x0) * 4);
        var b = Px(d, (y0 * w + x1) * 4);
        var c = Px(d, (y1 * w + x0) * 4);
        var e = Px(d, (y1 * w + x1) * 4);
        return Vector4.Lerp(Vector4.Lerp(a, b, fx), Vector4.Lerp(c, e, fx), fy);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Px(byte[] d, int i) => new Vector4(d[i], d[i + 1], d[i + 2], d[i + 3]) * (1f / 255f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Mod(int a, int m)
    {
        var r = a % m;
        return r < 0 ? r + m : r;
    }

    /// <summary>Trilinear sample. <paramref name="texelsPerPixel"/> is the footprint of one screen pixel in level-0 texels.</summary>
    public Vector4 Sample(float u, float v, float texelsPerPixel)
    {
        var lod = texelsPerPixel <= 1 ? 0 : MathF.Log2(texelsPerPixel);
        var max = Levels.Count - 1;
        if (lod >= max) return SampleLevel(max, u, v);
        var l0 = (int)lod;
        var f = lod - l0;
        var s0 = SampleLevel(l0, u, v);
        if (f < 0.02f) return s0;
        return Vector4.Lerp(s0, SampleLevel(l0 + 1, u, v), f);
    }
}
