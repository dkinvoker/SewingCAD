using System.Numerics;
using SewingCAD.Core.Drape;

namespace SewingCAD.Core.Rendering;

/// <summary>Physically based fabric maps (from CC0 scans): detail/roughness/AO and a tangent-space normal map.</summary>
public sealed class FabricMaps
{
    public required string Name { get; init; }
    /// <summary>R = albedo detail (luminance ratio, 128 = 1.0), G = roughness, B = ambient occlusion.</summary>
    public required Texture2D Detail { get; init; }
    /// <summary>OpenGL convention tangent-space normal map.</summary>
    public required Texture2D Normal { get; init; }
    /// <summary>Real-world size of one texture tile in cm.</summary>
    public float TileCm { get; init; } = 20;
}

public sealed class SceneMaterial
{
    /// <summary>Linear base colour.</summary>
    public Vector3 BaseColor { get; set; } = new(0.8f);
    /// <summary>Optional colour tile (prints, stripes, checks) in sRGB; replaces the base colour.</summary>
    public Texture2D? Pattern { get; set; }
    public float PatternTileCm { get; set; } = 2;
    public FabricMaps? Fabric { get; set; }
    /// <summary>Scale of the fabric maps relative to their real size (1 = real size).</summary>
    public float FabricScale { get; set; } = 1;
    public float NormalStrength { get; set; } = 1;
    /// <summary>How strongly the weave map modulates the colour (0 = flat colour, 1 = as scanned).</summary>
    public float DetailStrength { get; set; } = 1;
    /// <summary>Roughness when there is no map; otherwise multiplies the map.</summary>
    public float Roughness { get; set; } = 0.85f;
    /// <summary>Fabric sheen (soft retro-reflection at grazing angles), 0..1.</summary>
    public float Sheen { get; set; }
    /// <summary>Specular reflectance at normal incidence (0.04 for most fabrics).</summary>
    public float F0 { get; set; } = 0.04f;
    public float Metallic { get; set; }
    /// <summary>Decals in texture space (topstitching, embroidery, labels): straight-alpha RGBA, A = coverage.</summary>
    public Texture2D? Overlay { get; set; }
    /// <summary>Height of the decals (R channel) for raised stitches and embroidery.</summary>
    public Texture2D? OverlayHeight { get; set; }
    /// <summary>Texture coordinate rectangle covered by the overlay: x, y, width, height (cm).</summary>
    public Vector4 OverlayRect { get; set; }
    public bool TwoSided { get; set; }
    /// <summary>Colour multiplier of the back side (inside of a garment).</summary>
    public float BackFactor { get; set; } = 0.72f;
}

public sealed class SceneObject
{
    public required TriMesh Mesh { get; init; }
    public required SceneMaterial Material { get; init; }
    /// <summary>Per-vertex tangents (xyz) and handedness (w), from the texture coordinates.</summary>
    public Vector4[]? Tangents { get; set; }
    public bool CastShadow { get; init; } = true;
    /// <summary>Optional per-vertex ambient occlusion (1 = open), used by the OpenGL view.</summary>
    public float[]? Ao { get; set; }
    public string Name { get; init; } = "";

    public void ComputeTangents()
    {
        var m = Mesh;
        if (m.Uvs.Length != m.Positions.Length) return;
        var tan = new Vector3[m.Positions.Length];
        var bit = new Vector3[m.Positions.Length];
        for (var t = 0; t < m.Indices.Length; t += 3)
        {
            int a = m.Indices[t], b = m.Indices[t + 1], c = m.Indices[t + 2];
            var e1 = m.Positions[b] - m.Positions[a];
            var e2 = m.Positions[c] - m.Positions[a];
            var d1 = m.Uvs[b] - m.Uvs[a];
            var d2 = m.Uvs[c] - m.Uvs[a];
            var r = d1.X * d2.Y - d2.X * d1.Y;
            if (MathF.Abs(r) < 1e-12f) continue;
            r = 1 / r;
            var sdir = (e1 * d2.Y - e2 * d1.Y) * r;
            var tdir = (e2 * d1.X - e1 * d2.X) * r;
            tan[a] += sdir; tan[b] += sdir; tan[c] += sdir;
            bit[a] += tdir; bit[b] += tdir; bit[c] += tdir;
        }
        var result = new Vector4[tan.Length];
        for (var i = 0; i < tan.Length; i++)
        {
            var n = m.Normals[i];
            var t = tan[i] - n * Vector3.Dot(n, tan[i]);
            t = t.LengthSquared() > 1e-12f ? Vector3.Normalize(t) : Vector3.Normalize(Vector3.Cross(n, Math.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var w = Vector3.Dot(Vector3.Cross(n, t), bit[i]) < 0 ? -1f : 1f;
            result[i] = new Vector4(t, w);
        }
        Tangents = result;
    }
}

/// <summary>Orbit camera around a target point.</summary>
public sealed class OrbitCamera
{
    public Vector3 Target { get; set; }
    /// <summary>Degrees; 0 = looking at the front of the mannequin.</summary>
    public float Yaw { get; set; }
    /// <summary>Degrees above the horizon.</summary>
    public float Pitch { get; set; }
    public float Distance { get; set; } = 400;
    /// <summary>Vertical field of view in degrees.</summary>
    public float FovY { get; set; } = 24;

    public Vector3 Eye
    {
        get
        {
            var y = Yaw * MathF.PI / 180;
            var p = Pitch * MathF.PI / 180;
            return Target + new Vector3(MathF.Sin(y) * MathF.Cos(p), MathF.Sin(p), MathF.Cos(y) * MathF.Cos(p)) * Distance;
        }
    }

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitY);

    public Matrix4x4 Projection(float aspect) =>
        Matrix4x4.CreatePerspectiveFieldOfView(FovY * MathF.PI / 180, aspect, Math.Max(5, Distance - 300), Distance + 300);

    /// <summary>Distance at which a box of the given half extents fits the view.</summary>
    public static float FitDistance(float halfHeight, float halfWidth, float aspect, float fovY)
    {
        var t = MathF.Tan(fovY * MathF.PI / 360);
        return Math.Max(halfHeight / t, halfWidth / (t * aspect));
    }
}

/// <summary>Studio lighting (directions in camera space, so the visible side is always well lit).</summary>
public sealed class StudioLights
{
    public Vector3 KeyDir { get; init; } = Vector3.Normalize(new Vector3(-0.55f, 0.75f, 0.55f));
    public Vector3 KeyColor { get; init; } = new Vector3(1.0f, 0.96f, 0.9f) * 1.6f;
    public Vector3 FillDir { get; init; } = Vector3.Normalize(new Vector3(0.8f, 0.15f, 0.45f));
    public Vector3 FillColor { get; init; } = new Vector3(0.78f, 0.86f, 1.0f) * 0.4f;
    public Vector3 RimDir { get; init; } = Vector3.Normalize(new Vector3(0.3f, 0.5f, -0.85f));
    public Vector3 RimColor { get; init; } = new Vector3(1f, 1f, 1f) * 0.7f;
    public Vector3 SkyColor { get; init; } = new(0.34f, 0.36f, 0.4f);
    public Vector3 GroundColor { get; init; } = new(0.17f, 0.155f, 0.15f);
}

public sealed class Scene
{
    public List<SceneObject> Objects { get; } = [];
    /// <summary>Linear background colours (top, bottom).</summary>
    public Vector3 BackgroundTop { get; set; } = new(0.85f);
    public Vector3 BackgroundBottom { get; set; } = new(0.7f);
    /// <summary>Height of the floor (shadow catcher), or null for none.</summary>
    public float? FloorY { get; set; } = 0;
    public StudioLights Lights { get; set; } = new();

    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var o in Objects)
        foreach (var p in o.Mesh.Positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }
}

public static class ColorSpace
{
    public static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    public static float ToSrgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f;
    public static Vector3 ToLinear(Rgb c) => new(ToLinear(c.R), ToLinear(c.G), ToLinear(c.B));
    public static Vector3 HexToLinear(string? hex) => ToLinear(Rgb.FromHex(hex));
}
