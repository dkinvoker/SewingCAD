using System.Numerics;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>
/// Appearance of each fabric type in the 3D preview: photographed (CC0) weave maps shipped as embedded resources,
/// physical shading parameters and procedural print tiles (stripes, checks, dots, herringbone).
/// </summary>
public static class FabricLibrary
{
    /// <summary>Real size of one tile of each fabric scan (cm) and shading parameters.</summary>
    /// <remarks>Roughness is multiplied by the map (relative to 0.8): the satin scan is smooth itself, a lower value looks like wet vinyl.</remarks>
    private static readonly Dictionary<string, (float TileCm, float Roughness, float Sheen, float F0, float Normal, float Detail)> Params = new()
    {
        [FabricTypes.Cotton] = (5, 0.85f, 0.25f, 0.04f, 1.4f, 1.0f),
        [FabricTypes.Denim] = (9, 0.9f, 0.15f, 0.04f, 1.5f, 1.7f),
        [FabricTypes.Linen] = (8, 0.9f, 0.2f, 0.04f, 1.0f, 1.0f),
        [FabricTypes.Wool] = (10, 1.0f, 0.55f, 0.03f, 0.9f, 1.0f),
        [FabricTypes.Tweed] = (8, 1.0f, 0.45f, 0.03f, 1.1f, 1.0f),
        [FabricTypes.Silk] = (5, 0.5f, 0.4f, 0.045f, 0.4f, 0.6f),
        [FabricTypes.Satin] = (6, 0.88f, 0.35f, 0.045f, 0.35f, 0.5f),
        [FabricTypes.Jersey] = (4, 0.9f, 0.35f, 0.04f, 1.8f, 1.0f),
        [FabricTypes.Fleece] = (8, 1.0f, 0.7f, 0.03f, 0.7f, 1.0f),
        [FabricTypes.Leather] = (14, 0.55f, 0.0f, 0.05f, 1.0f, 0.7f),
        [FabricTypes.Corduroy] = (6, 0.9f, 0.6f, 0.04f, 1.3f, 1.0f),
        [FabricTypes.Canvas] = (4, 0.95f, 0.1f, 0.04f, 1.0f, 0.55f),
        [FabricTypes.Oxford] = (3, 0.85f, 0.2f, 0.04f, 0.9f, 0.6f),
        [FabricTypes.Flannel] = (6, 1.0f, 0.6f, 0.03f, 0.8f, 0.6f),
        [FabricTypes.Knit] = (5, 0.95f, 0.5f, 0.03f, 1.2f, 1.0f),
        // a flat, matt non-woven; it is inside the garment and only shows when a material is given this type
        [FabricTypes.Interfacing] = (3, 0.95f, 0.15f, 0.03f, 0.5f, 0.5f),
    };

    public const float WeaveScale = 2.5f;

    private static readonly Dictionary<string, FabricMaps?> Maps = [];
    private static readonly Dictionary<string, Texture2D> Patterns = [];

    /// <summary>The weave maps of a fabric type (null if the type is unknown).</summary>
    public static FabricMaps? GetMaps(string fabric)
    {
        lock (Maps)
        {
            if (Maps.TryGetValue(fabric, out var m)) return m;
            m = Load(fabric);
            Maps[fabric] = m;
            return m;
        }
    }

    private static FabricMaps? Load(string fabric)
    {
        var asm = typeof(FabricLibrary).Assembly;
        using var ds = asm.GetManifestResourceStream($"fabrics.{fabric}_detail.jpg");
        using var ns = asm.GetManifestResourceStream($"fabrics.{fabric}_normal.jpg");
        if (ds == null || ns == null) return null;
        // the weave is shown about 2.5x larger than life so that it still reads at catalogue zoom levels
        var tile = (Params.TryGetValue(fabric, out var p) ? p.TileCm : 6) * WeaveScale;
        return new FabricMaps { Name = fabric, Detail = Texture2D.Load(ReadAll(ds)), Normal = Texture2D.Load(ReadAll(ns)), TileCm = tile };
    }

    private static byte[] ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>Scene material for a project material (weave maps, colour, print).</summary>
    public static SceneMaterial For(Material? m)
    {
        m ??= new Material();
        var p = Params.TryGetValue(m.Fabric, out var v) ? v : Params[FabricTypes.Cotton];
        var mat = new SceneMaterial
        {
            BaseColor = ColorSpace.HexToLinear(m.Color),
            Fabric = GetMaps(m.Fabric),
            Roughness = p.Roughness,
            Sheen = p.Sheen,
            F0 = p.F0,
            NormalStrength = p.Normal,
            DetailStrength = p.Detail,
            TwoSided = true,
        };
        if (PatternTile(m) is { } tile)
        {
            mat.Pattern = tile.Texture;
            mat.PatternTileCm = tile.TileCm;
        }
        return mat;
    }

    /// <summary>A colour tile for printed or woven patterns (sRGB), or null for plain fabric.</summary>
    public static (Texture2D Texture, float TileCm)? PatternTile(Material m)
    {
        if (m.Pattern is "none" or "" || string.IsNullOrEmpty(m.PatternColor)) return null;
        var key = $"{m.Pattern}|{m.Fabric}|{m.Color}|{m.PatternColor}";
        var heavy = m.Fabric is FabricTypes.Flannel or FabricTypes.Wool or FabricTypes.Tweed or FabricTypes.Fleece;
        // flannel and wool checks are plaids with a large repeat; shirting checks are small gingham
        var tileCm = m.Pattern switch
        {
            "checks" when heavy => 12f,
            "checks" => 1.2f,
            "stripes" => 1.2f,
            "dots" => 1.2f,
            "herringbone" => 1.6f,
            _ => 2f,
        };
        lock (Patterns)
        {
            if (!Patterns.TryGetValue(key, out var tex))
            {
                tex = BuildPattern(m, heavy);
                if (Patterns.Count > 64) Patterns.Clear();
                Patterns[key] = tex;
            }
            return (tex, tileCm);
        }
    }

    private static Texture2D BuildPattern(Material m, bool heavy)
    {
        const int size = 256;
        var a = ColorSpace.HexToLinear(m.Color);
        var b = ColorSpace.HexToLinear(m.PatternColor);
        var dark = Vector3.Lerp(b, Vector3.Zero, 0.55f);
        var data = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
            Vector3 c;
            switch (m.Pattern)
            {
                case "stripes":
                    c = Vector3.Lerp(a, b, Smooth(Frac(u), 0.0f, 0.3f, 0.012f));
                    break;
                case "checks" when heavy:
                {
                    // two-colour plaid: wide bands of the pattern colour, narrow dark over-checks, woven mixing where bands cross
                    float BandW(float t) => Smooth(Frac(t), 0.0f, 0.5f, 0.004f) * 0.85f + Smooth(Frac(t), 0.68f, 0.7f, 0.002f) * 0.6f;
                    float BandD(float t) => Smooth(Frac(t), 0.2f, 0.3f, 0.003f);
                    var warp = BandW(u);
                    var weft = BandW(v);
                    var twill = ((x + y) / 2 % 2) == 0 ? 0.6f : 0.4f;
                    var k = warp * twill + weft * (1 - twill);
                    c = Vector3.Lerp(a, b, Math.Clamp(k, 0, 1));
                    var dk = BandD(u) * twill + BandD(v) * (1 - twill);
                    c = Vector3.Lerp(c, dark, dk * 0.8f);
                    break;
                }
                case "checks":
                {
                    var k = (Smooth(Frac(u), 0, 0.5f, 0.01f) + Smooth(Frac(v), 0, 0.5f, 0.01f)) * 0.5f;
                    c = Vector3.Lerp(a, b, k * 0.92f);
                    break;
                }
                case "dots":
                {
                    var du = Frac(u * 2) - 0.5f;
                    var dv = Frac(v * 2 + (Frac(u) < 0.5f ? 0 : 0.5f)) - 0.5f;
                    var r = MathF.Sqrt(du * du + dv * dv);
                    c = Vector3.Lerp(a, b, Math.Clamp((0.2f - r) / 0.03f + 0.5f, 0, 1));
                    break;
                }
                case "herringbone":
                {
                    var band = Frac(u * 2) < 0.5f;
                    var d = Frac((band ? u + v : u - v) * 8);
                    c = Vector3.Lerp(a, b, Smooth(d, 0, 0.5f, 0.05f) * 0.75f);
                    break;
                }
                default:
                    c = a;
                    break;
            }
            var i = (y * size + x) * 4;
            data[i] = (byte)(ColorSpace.ToSrgb(Math.Clamp(c.X, 0, 1)) * 255 + 0.5f);
            data[i + 1] = (byte)(ColorSpace.ToSrgb(Math.Clamp(c.Y, 0, 1)) * 255 + 0.5f);
            data[i + 2] = (byte)(ColorSpace.ToSrgb(Math.Clamp(c.Z, 0, 1)) * 255 + 0.5f);
            data[i + 3] = 255;
        }
        return new Texture2D(size, size, data);
    }

    private static float Frac(float v) => v - MathF.Floor(v);

    /// <summary>1 inside [a, b] with soft edges of width w, 0 outside.</summary>
    private static float Smooth(float t, float a, float b, float w)
    {
        var s0 = Math.Clamp((t - a) / w + 0.5f, 0, 1);
        var s1 = Math.Clamp((b - t) / w + 0.5f, 0, 1);
        return Math.Min(s0, s1);
    }
}
