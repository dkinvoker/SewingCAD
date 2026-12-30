using System.IO.Compression;

namespace SewingCAD.Core.Rendering;

/// <summary>Minimal image helpers for pictures embedded in projects: JPEG size probing and PNG decoding (8-bit, non-interlaced).</summary>
public static class ImageCodec
{
    public static bool IsJpeg(byte[] data) => data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8;

    public static bool IsPng(byte[] data) =>
        data.Length > 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;

    /// <summary>Width, height and colour components of a JPEG (reads the SOF marker).</summary>
    public static (int Width, int Height, int Components)? ProbeJpeg(byte[] data)
    {
        if (!IsJpeg(data)) return null;
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF) { i++; continue; }
            var marker = data[i + 1];
            if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) { i += 2; continue; }
            var len = (data[i + 2] << 8) | data[i + 3];
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                var h = (data[i + 5] << 8) | data[i + 6];
                var w = (data[i + 7] << 8) | data[i + 8];
                var comps = data[i + 9];
                return (w, h, comps);
            }
            i += 2 + len;
        }
        return null;
    }

    /// <summary>Width and height of a PNG.</summary>
    public static (int Width, int Height)? ProbePng(byte[] data)
    {
        if (!IsPng(data) || data.Length < 24) return null;
        return (ReadInt(data, 16), ReadInt(data, 20));
    }

    /// <summary>Decodes an 8-bit non-interlaced PNG to RGB, compositing transparency over white; null when it is another kind or damaged.</summary>
    public static (int Width, int Height, byte[] Rgb)? DecodePng(byte[] data)
    {
        try
        {
            return Decode(data);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private static (int Width, int Height, byte[] Rgb)? Decode(byte[] data)
    {
        if (!IsPng(data)) return null;
        int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        byte[]? paletteAlpha = null;
        using var idat = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= data.Length)
        {
            var len = ReadInt(data, pos);
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var body = pos + 8;
            if (len < 0 || len > data.Length - body) break;
            switch (type)
            {
                case "IHDR":
                    width = ReadInt(data, body);
                    height = ReadInt(data, body + 4);
                    bitDepth = data[body + 8];
                    colorType = data[body + 9];
                    interlace = data[body + 12];
                    break;
                case "PLTE":
                    palette = data[body..(body + len)];
                    break;
                case "tRNS":
                    paletteAlpha = data[body..(body + len)];
                    break;
                case "IDAT":
                    idat.Write(data, body, len);
                    break;
            }
            if (type == "IEND") break;
            pos = body + len + 4;
        }
        if (width <= 0 || height <= 0 || bitDepth != 8 || interlace != 0) return null;
        var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (channels == 0) return null;

        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        var stride = width * channels;
        if (bytes.Length < height * (stride + 1)) return null;

        var prev = new byte[stride];
        var cur = new byte[stride];
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            var filter = bytes[y * (stride + 1)];
            Array.Copy(bytes, y * (stride + 1) + 1, cur, 0, stride);
            for (var x = 0; x < stride; x++)
            {
                int a = x >= channels ? cur[x - channels] : 0;
                int b = prev[x];
                int c = x >= channels ? prev[x - channels] : 0;
                cur[x] = filter switch
                {
                    1 => (byte)(cur[x] + a),
                    2 => (byte)(cur[x] + b),
                    3 => (byte)(cur[x] + ((a + b) >> 1)),
                    4 => (byte)(cur[x] + Paeth(a, b, c)),
                    _ => cur[x],
                };
            }
            for (var x = 0; x < width; x++)
            {
                byte r, g, bl;
                var alpha = 255;
                var o = x * channels;
                switch (colorType)
                {
                    case 0: r = g = bl = cur[o]; break;
                    case 2: r = cur[o]; g = cur[o + 1]; bl = cur[o + 2]; break;
                    case 3:
                    {
                        var idx = cur[o];
                        r = palette != null && idx * 3 + 2 < palette.Length ? palette[idx * 3] : (byte)0;
                        g = palette != null && idx * 3 + 2 < palette.Length ? palette[idx * 3 + 1] : (byte)0;
                        bl = palette != null && idx * 3 + 2 < palette.Length ? palette[idx * 3 + 2] : (byte)0;
                        if (paletteAlpha != null && idx < paletteAlpha.Length) alpha = paletteAlpha[idx];
                        break;
                    }
                    case 4: r = g = bl = cur[o]; alpha = cur[o + 1]; break;
                    default: r = cur[o]; g = cur[o + 1]; bl = cur[o + 2]; alpha = cur[o + 3]; break;
                }
                var t = (y * width + x) * 3;
                rgb[t] = (byte)((r * alpha + 255 * (255 - alpha)) / 255);
                rgb[t + 1] = (byte)((g * alpha + 255 * (255 - alpha)) / 255);
                rgb[t + 2] = (byte)((bl * alpha + 255 * (255 - alpha)) / 255);
            }
            (prev, cur) = (cur, prev);
        }
        return (width, height, rgb);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static int ReadInt(byte[] d, int i) => (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];
}
