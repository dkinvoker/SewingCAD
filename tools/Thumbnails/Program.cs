using System.Numerics;
using System.Runtime.InteropServices;
using SewingCAD.Core.Drape;
using SewingCAD.Core.IO;
using SewingCAD.Core.Rendering;
using SkiaSharp;

// Draws the 3D pictures of the sample projects shown on the start page. Run after the samples change:
//   dotnet run -c Release --project tools/Thumbnails
// Optional arguments: output directory and sample ids (default: all of them, into the app's Assets/Thumbs).
const int Width = 300, Height = 360;

var output = args.Length > 0 ? args[0] : DefaultOutput();
Directory.CreateDirectory(output);
var all = SampleLibrary.List().Select(s => s.Id).ToList();
var ids = args.Length > 1 ? args[1..].ToList() : all;
if (args.Length <= 1)
    foreach (var stale in Directory.GetFiles(output, "*.webp").Where(f => !all.Contains(Path.GetFileNameWithoutExtension(f))))
        File.Delete(stale);

foreach (var id in ids)
{
    var project = SampleLibrary.Load(id);
    var drape = GarmentDrape.GetOrSimulate(project);
    // the same picture over black and over white tells how transparent every pixel is
    var black = Render(Vector3.Zero);
    var white = Render(Vector3.One);
    var path = Path.Combine(output, id + ".webp");
    File.WriteAllBytes(path, Encode(black, white));
    Console.WriteLine($"{id}: {new FileInfo(path).Length / 1024} kB");

    RasterImage Render(Vector3 backdrop)
    {
        var options = new GarmentRenderOptions { Width = Width, Height = Height, Angle = 20 };
        var scene = GarmentScene.Build(project, drape, GarmentRenderer.SceneOptions(options));
        scene.BackgroundTop = scene.BackgroundBottom = backdrop;
        scene.FloorY = null;
        return SoftwareRenderer.Render(scene, GarmentRenderer.FrameCamera(scene, drape, options), Width, Height);
    }
}
Console.WriteLine($"total {Directory.GetFiles(output, "*.webp").Sum(f => new FileInfo(f).Length) / 1024} kB in {output}");

static byte[] Encode(RasterImage black, RasterImage white)
{
    // the corner is bare backdrop in both
    var low = Green(black.Pixels[0]);
    var range = Math.Max(1, Green(white.Pixels[0]) - low);
    var pixels = new int[black.Pixels.Length];
    for (var i = 0; i < pixels.Length; i++)
    {
        var (b, w) = (black.Pixels[i], white.Pixels[i]);
        var alpha = Math.Clamp(1 - (Green(w) - Green(b)) / (float)range, 0, 1);
        if (alpha < 0.02f) continue;
        int Channel(int shift) => Math.Clamp((int)(((b >> shift & 255) - low * (1 - alpha)) / alpha + 0.5f), 0, 255);
        pixels[i] = (int)(alpha * 255 + 0.5f) << 24 | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
    var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
    try
    {
        var info = new SKImageInfo(black.Width, black.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var pixmap = new SKPixmap(info, handle.AddrOfPinnedObject(), black.Width * 4);
        using var data = pixmap.Encode(SKEncodedImageFormat.Webp, 85);
        return data.ToArray();
    }
    finally { handle.Free(); }

    static int Green(uint pixel) => (int)(pixel >> 8 & 255);
}

static string DefaultOutput()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SewingCAD.slnx"))) dir = dir.Parent;
    return dir == null ? throw new DirectoryNotFoundException("Run inside the repository or give the output directory")
        : Path.Combine(dir.FullName, "src", "SewingCAD.App", "Assets", "Thumbs");
}
