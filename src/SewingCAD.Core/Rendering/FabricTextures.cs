using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// Procedural fabric textures (no external assets, so licensing is clean and everything scales to any resolution).
/// Each fabric is a small repeating tile in piece coordinates (cm) giving colour, bump (for lighting) and shininess.
/// Weave scales are exaggerated slightly so the structure stays visible at screen resolution.
/// </summary>
public sealed class FabricTexture
{
    private const int Size = 256;
    private readonly Rgb[] _color = new Rgb[Size * Size];
    private readonly float[] _bump = new float[Size * Size];
    private Rgb[] _colorBlur = [];

    /// <summary>Size of one tile in cm.</summary>
    public float TileCm { get; }
    public float Shininess { get; }
    public float Specular { get; }
    /// <summary>Soft fabrics scatter light (sheen at grazing angles, e.g. velvet-like fleece/wool).</summary>
    public float Sheen { get; }

    private FabricTexture(float tile, float shininess, float specular, float sheen)
    {
        TileCm = tile;
        Shininess = shininess;
        Specular = specular;
        Sheen = sheen;
    }

    /// <summary>Texels per cm of the full-resolution tile.</summary>
    public double TexelsPerCm => Size / TileCm;

    /// <summary>Samples with a simple level-of-detail choice to avoid moiré when the weave is smaller than a pixel.</summary>
    public (Rgb Color, float Bump) Sample(double u, double v, double pixelsPerCm)
    {
        if (pixelsPerCm * 5 >= TexelsPerCm || _colorBlur.Length == 0) return Sample(u, v);
        var fu = u / TileCm;
        var fv = v / TileCm;
        var x = (int)Math.Floor((fu - Math.Floor(fu)) * Size) & (Size - 1);
        var y = (int)Math.Floor((fv - Math.Floor(fv)) * Size) & (Size - 1);
        return (_colorBlur[y * Size + x], 0.5f);
    }

    private void BuildBlur(int radius)
    {
        var tmp = new Rgb[Size * Size];
        _colorBlur = new Rgb[Size * Size];
        var n = 2 * radius + 1;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            float r = 0, g = 0, b = 0;
            for (var k = -radius; k <= radius; k++)
            {
                var c = _color[y * Size + ((x + k) & (Size - 1))];
                r += c.R; g += c.G; b += c.B;
            }
            tmp[y * Size + x] = new Rgb(r / n, g / n, b / n);
        }
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            float r = 0, g = 0, b = 0;
            for (var k = -radius; k <= radius; k++)
            {
                var c = tmp[((y + k) & (Size - 1)) * Size + x];
                r += c.R; g += c.G; b += c.B;
            }
            _colorBlur[y * Size + x] = new Rgb(r / n, g / n, b / n);
        }
    }

    public (Rgb Color, float Bump) Sample(double u, double v)
    {
        var fu = u / TileCm;
        var fv = v / TileCm;
        var x = (int)Math.Floor((fu - Math.Floor(fu)) * Size) & (Size - 1);
        var y = (int)Math.Floor((fv - Math.Floor(fv)) * Size) & (Size - 1);
        var i = y * Size + x;
        return (_color[i], _bump[i]);
    }

    private static readonly Dictionary<string, FabricTexture> Cache = [];

    public static FabricTexture For(Material? m)
    {
        m ??= new Material();
        var key = $"{m.Fabric}|{m.Color}|{m.Pattern}|{m.PatternColor}";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var t)) return t;
            t = Build(m);
            if (Cache.Count > 64) Cache.Clear();
            Cache[key] = t;
            return t;
        }
    }

    // ------------------------------------------------------------------ noise helpers

    private static float Hash(int x, int y, int seed = 0)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    /// <summary>Tileable value noise with period p (in grid cells).</summary>
    private static float Noise(float x, float y, int period, int seed)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        int W(int a) => ((a % period) + period) % period;
        var a00 = Hash(W(x0), W(y0), seed);
        var a10 = Hash(W(x0 + 1), W(y0), seed);
        var a01 = Hash(W(x0), W(y0 + 1), seed);
        var a11 = Hash(W(x0 + 1), W(y0 + 1), seed);
        return a00 + (a10 - a00) * fx + (a01 - a00) * fy + (a00 - a10 - a01 + a11) * fx * fy;
    }

    private static float Fbm(float x, float y, int period, int seed, int octaves = 3)
    {
        float sum = 0, amp = 0.5f, norm = 0;
        for (var o = 0; o < octaves; o++)
        {
            sum += Noise(x, y, period, seed + o) * amp;
            norm += amp;
            x *= 2;
            y *= 2;
            period *= 2;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    private static float Frac(float v) => v - MathF.Floor(v);

    /// <summary>Thread profile across a yarn: 0 at the gap, 1 at the yarn centre.</summary>
    private static float Yarn(float p) => MathF.Sin(Frac(p) * MathF.PI);

    // ------------------------------------------------------------------ builders

    private static FabricTexture Build(Material m)
    {
        var baseColor = Rgb.FromHex(m.Color);
        var white = new Rgb(0.93f, 0.92f, 0.88f);
        var (tile, shin, spec, sheen) = m.Fabric switch
        {
            FabricTypes.Silk => (2f, 40f, 0.55f, 0.1f),
            FabricTypes.Satin => (2f, 60f, 0.7f, 0.05f),
            FabricTypes.Leather => (6f, 25f, 0.35f, 0f),
            FabricTypes.Denim => (2f, 8f, 0.08f, 0.05f),
            FabricTypes.Fleece => (4f, 4f, 0.02f, 0.35f),
            FabricTypes.Wool or FabricTypes.Flannel => (4f, 5f, 0.04f, 0.3f),
            FabricTypes.Tweed => (4f, 5f, 0.03f, 0.25f),
            FabricTypes.Corduroy => (4f, 10f, 0.12f, 0.2f),
            FabricTypes.Jersey or FabricTypes.Knit => (2f, 6f, 0.05f, 0.15f),
            _ => (2f, 10f, 0.07f, 0.08f),
        };
        // pattern repeat must divide the tile, so make tile large enough for prints
        if (m.Pattern != "none") tile = Math.Max(tile, 4f);
        var tex = new FabricTexture(tile, shin, spec, sheen);
        var threadsPerTile = m.Fabric switch
        {
            FabricTypes.Canvas => 24,
            FabricTypes.Oxford => 32,
            FabricTypes.Linen => 28,
            FabricTypes.Denim => 32,
            FabricTypes.Knit => 12,
            FabricTypes.Jersey => 32,
            _ => 40,
        } * (int)(tile / 2);

        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var u = x / (float)Size; // 0..1 across the tile
            var v = y / (float)Size;
            var tu = u * threadsPerTile;
            var tv = v * threadsPerTile;
            float shade, bump;
            var color = baseColor;
            switch (m.Fabric)
            {
                case FabricTypes.Denim:
                {
                    // 3/1 twill: diagonal ribs, white weft peeking through, slubby warp
                    var diag = Yarn((tu + tv) / 2f * 1.5f);
                    var slub = Fbm(u * 8, v * 64, 8, 3);
                    var weft = MathF.Pow(1 - diag, 3) * 0.35f;
                    color = Rgb.Lerp(baseColor * (0.85f + slub * 0.3f), white, weft);
                    shade = 0.9f + diag * 0.12f;
                    bump = diag;
                    break;
                }
                case FabricTypes.Oxford:
                {
                    // basket weave: coloured warp, white weft in pairs
                    var warp = Yarn(tu / 2f);
                    var weft = Yarn(tv / 2f);
                    var over = ((int)(tu / 2) + (int)(tv / 2)) % 2 == 0;
                    color = over ? baseColor : Rgb.Lerp(baseColor, white, 0.55f);
                    shade = 0.88f + (over ? warp : weft) * 0.14f;
                    bump = over ? warp : weft;
                    break;
                }
                case FabricTypes.Linen:
                {
                    var slubU = Fbm(u * 4, v * 40, 4, 7);
                    var slubV = Fbm(u * 40, v * 4, 40, 9);
                    var over = ((int)tu + (int)tv) % 2 == 0;
                    var yarn = over ? Yarn(tu) : Yarn(tv);
                    shade = 0.84f + yarn * 0.12f + (slubU - 0.5f) * 0.12f + (slubV - 0.5f) * 0.1f;
                    bump = yarn;
                    break;
                }
                case FabricTypes.Canvas:
                {
                    var over = ((int)tu + (int)tv) % 2 == 0;
                    var yarn = over ? Yarn(tu) : Yarn(tv);
                    shade = 0.8f + yarn * 0.22f + (Fbm(u * 16, v * 16, 16, 2) - 0.5f) * 0.08f;
                    bump = yarn;
                    break;
                }
                case FabricTypes.Tweed:
                {
                    var herr = Yarn((tu + (((int)(tv / 6)) % 2 == 0 ? tv : -tv)) / 2f);
                    var fleck = Hash(x, y, 5);
                    color = fleck > 0.985f ? new Rgb(0.75f, 0.35f, 0.2f) : fleck > 0.97f ? new Rgb(0.85f, 0.8f, 0.55f) : fleck < 0.02f ? baseColor * 0.5f : baseColor;
                    shade = 0.82f + herr * 0.15f + (Fbm(u * 24, v * 24, 24, 4) - 0.5f) * 0.2f;
                    bump = herr;
                    break;
                }
                case FabricTypes.Wool:
                case FabricTypes.Flannel:
                {
                    var fuzz = Fbm(u * 32, v * 32, 32, 11, 4);
                    var weave = 0.5f * (Yarn(tu / 2) + Yarn(tv / 2));
                    shade = 0.86f + fuzz * 0.18f + weave * 0.04f;
                    bump = fuzz;
                    break;
                }
                case FabricTypes.Fleece:
                {
                    var fuzz = Fbm(u * 24, v * 24, 24, 13, 4);
                    shade = 0.88f + fuzz * 0.16f;
                    bump = fuzz;
                    break;
                }
                case FabricTypes.Jersey:
                case FabricTypes.Knit:
                {
                    // columns of V-shaped loops
                    var col = Frac(tu);
                    var row = Frac(tv + MathF.Abs(col - 0.5f) * 0.8f);
                    var loop = Yarn(col * 2) * (0.6f + 0.4f * Yarn(row));
                    if (m.Fabric == FabricTypes.Knit)
                    {
                        // chunky cable-ish ribs
                        loop = loop * 0.7f + Yarn(tu / 3f) * 0.3f;
                    }
                    shade = 0.82f + loop * 0.2f;
                    bump = loop;
                    break;
                }
                case FabricTypes.Corduroy:
                {
                    var wale = Yarn(tu / 4f);
                    var pile = Fbm(u * 64, v * 64, 64, 17) * 0.1f;
                    shade = 0.68f + wale * 0.34f + pile;
                    bump = wale;
                    break;
                }
                case FabricTypes.Leather:
                {
                    var grain = Fbm(u * 20, v * 20, 20, 21, 4);
                    var cell = MathF.Abs(Fbm(u * 10, v * 10, 10, 23) - 0.5f) < 0.03f ? 0.85f : 1f;
                    shade = (0.85f + grain * 0.2f) * cell;
                    bump = grain;
                    break;
                }
                case FabricTypes.Silk:
                case FabricTypes.Satin:
                {
                    var sheenLines = Fbm(u * 2, v * 30, 2, 31) * 0.06f;
                    shade = 0.96f + sheenLines;
                    bump = 0.5f;
                    break;
                }
                default: // cotton / poplin
                {
                    var over = ((int)tu + (int)tv) % 2 == 0;
                    var yarn = over ? Yarn(tu) : Yarn(tv);
                    shade = 0.9f + yarn * 0.1f + (Fbm(u * 8, v * 8, 8, 1) - 0.5f) * 0.04f;
                    bump = yarn;
                    break;
                }
            }

            color = ApplyPattern(m, color, u, v, tile);
            var i = y * Size + x;
            tex._color[i] = color * shade;
            tex._bump[i] = bump;
        }
        // blur radius ≈ one thread so the weave averages out at low zoom while prints/stripes stay visible
        tex.BuildBlur(Math.Max(1, Size / threadsPerTile));
        return tex;
    }

    private static Rgb ApplyPattern(Material m, Rgb color, float u, float v, float tile)
    {
        if (m.Pattern is "none" or "" || string.IsNullOrEmpty(m.PatternColor)) return color;
        var pc = Rgb.FromHex(m.PatternColor);
        var cmU = u * tile;
        var cmV = v * tile;
        switch (m.Pattern)
        {
            case "stripes":
            {
                // 1 cm repeat, 0.3 cm stripe
                var s = Frac(cmU / 1f) < 0.3f;
                return s ? Rgb.Lerp(color, pc, 0.85f) : color;
            }
            case "checks":
            {
                // gingham: 1 cm squares
                var a = Frac(cmU / 1f) < 0.5f;
                var b = Frac(cmV / 1f) < 0.5f;
                var k = (a ? 0.5f : 0) + (b ? 0.5f : 0);
                return Rgb.Lerp(color, pc, k * 0.9f);
            }
            case "dots":
            {
                var du = Frac(cmU / 1f) - 0.5f;
                var dv = Frac(cmV / 1f) - 0.5f;
                return du * du + dv * dv < 0.04f ? pc : color;
            }
            case "herringbone":
            {
                var band = (int)(cmU / 0.5f) % 2 == 0;
                var d = Frac((band ? cmU + cmV : cmU - cmV) * 3f);
                return d < 0.5f ? Rgb.Lerp(color, pc, 0.7f) : color;
            }
            default:
                return color;
        }
    }
}
