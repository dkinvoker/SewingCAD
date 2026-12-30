using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>Options for the 3D garment preview.</summary>
public sealed class GarmentRenderOptions
{
    public int Width { get; set; } = 900;
    public int Height { get; set; } = 1100;
    /// <summary>Orbit angle around the body in degrees (0 = front view, 90 = mannequin's left side, 180 = back).</summary>
    public double Angle { get; set; } = 20;
    /// <summary>Camera elevation in degrees.</summary>
    public double Elevation { get; set; } = 6;
    /// <summary>Extra zoom factor (1 = frame the garment).</summary>
    public double Zoom { get; set; } = 1;
    /// <summary>Instruction step to visualise (null = finished garment). Only pieces of the step (if listed) are shown, with their poses.</summary>
    public int? Step { get; set; }
    public bool ShowMannequin { get; set; } = true;
    public bool ShowSeams { get; set; } = true;
    public bool ShowAccessories { get; set; } = true;
    public bool ShowEmbroidery { get; set; } = true;
    /// <summary>Lower quality for interactive rotation.</summary>
    public bool Draft { get; set; }
    /// <summary>Stops the simulation and throws <see cref="OperationCanceledException"/>.</summary>
    public CancellationToken Cancel { get; set; }
}

/// <summary>
/// 3D preview of a garment: the pieces are sewn together and draped on a mannequin by a cloth simulation
/// (<see cref="GarmentDrape"/>), then rendered with physically based fabric shading, shadows and ambient occlusion
/// (<see cref="SoftwareRenderer"/>). The drape is cached, so new angles and colours render quickly.
/// </summary>
public static class GarmentRenderer
{
    /// <summary>Body regions a piece can be placed on.</summary>
    public static IReadOnlyList<string> Regions => GarmentLayout.Regions;

    public static byte[] RenderPng(Project project, int width, int height, double angle, int? step = null, CancellationToken cancel = default) =>
        Render(project, new GarmentRenderOptions { Width = width, Height = height, Angle = angle, Step = step, Cancel = cancel }).ToPng();

    public static RasterImage Render(Project project, GarmentRenderOptions options)
    {
        var drape = GarmentDrape.GetOrSimulate(project, new DrapeOptions { Cancel = options.Cancel });
        options.Cancel.ThrowIfCancellationRequested();
        return Render(project, drape, options);
    }

    public static RasterImage Render(Project project, DrapeResult drape, GarmentRenderOptions options)
    {
        var scene = GarmentScene.Build(project, drape, SceneOptions(options));
        var camera = FrameCamera(scene, drape, options);
        return SoftwareRenderer.Render(scene, camera, options.Width, options.Height, options.Draft ? 1 : 2);
    }

    public static GarmentSceneOptions SceneOptions(GarmentRenderOptions o) => new()
    {
        ShowMannequin = o.ShowMannequin,
        ShowSeams = o.ShowSeams,
        ShowAccessories = o.ShowAccessories,
        ShowEmbroidery = o.ShowEmbroidery,
        Step = o.Step,
        OverlayPxPerCm = o.Draft ? 8 : 14,
    };

    /// <summary>Frames the garment (and the head above it) like a catalogue photo.</summary>
    public static OrbitCamera FrameCamera(Scene scene, DrapeResult drape, GarmentRenderOptions o)
    {
        var body = drape.Mannequin.Body;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var obj in scene.Objects)
        {
            if (obj.Name == "mannequin") continue;
            foreach (var p in obj.Mesh.Positions)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }
        var headTop = (float)(body.HeadCenter.Y + body.HeadRadius) + 4;
        if (min.X == float.MaxValue)
        {
            min = new Vector3(-30, 0, -20);
            max = new Vector3(30, headTop, 20);
        }
        // trousers and skirts are framed from the waist, everything else with the head
        var fromWaist = !drape.IsObject && max.Y < body.WaistY + 12;
        var top = o.Step != null || drape.IsObject ? max.Y + 6 : fromWaist ? max.Y + 9 : Math.Max(max.Y, headTop);
        var bottom = drape.IsObject ? Math.Min(min.Y, 0) - 3 : Math.Max(-2, min.Y - 10);
        // a sewn object is framed on its own, a garment together with the mannequin
        var minHalf = drape.IsObject ? 12f : 30f;
        var halfH = Math.Max(minHalf, (top - bottom) / 2) * 1.06f;
        if (drape.IsObject) halfH = Math.Max(halfH, (max.Z - min.Z) / 2 * 0.9f); // depth shows when seen from above
        var halfW = Math.Max(Math.Max(Math.Abs(min.X), Math.Abs(max.X)) + (drape.IsObject ? 6 : 8), drape.IsObject ? 15 : fromWaist ? 26 : 40);
        var aspect = o.Width / (float)Math.Max(1, o.Height);
        var cam = new OrbitCamera
        {
            Target = new Vector3(0, (top + bottom) / 2, 0),
            Yaw = (float)o.Angle,
            // something lying flat (a blanket, a placemat) is seen from above
            Pitch = drape.IsObject && max.Y - min.Y < 8 ? Math.Max((float)o.Elevation, 40) : (float)o.Elevation,
        };
        cam.Distance = OrbitCamera.FitDistance(halfH, halfW, aspect, cam.FovY) / (float)Math.Max(0.2, o.Zoom) + 25;
        return cam;
    }
}
