using System.Diagnostics;
using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Rendering;

// Development tool for the cloth simulation and renderer: renders samples to PNG with timings.
//   dotnet run --project tools/DrapeLab -- body out.png
var mode = args.Length > 0 ? args[0] : "body";
var output = args.Length > 1 ? args[1] : "/tmp/drapelab.png";
var sw = Stopwatch.StartNew();
if (mode == "body")
{
    var project = LoadProject(args.Length > 2 ? args[2] : "mens-tshirt");
    var ev = ProjectEvaluator.Evaluate(project);
    var body = new BodyModel(ev.Values, project.Audience == "women");
    var man = new Mannequin(body);
    Console.WriteLine($"sdf {sw.ElapsedMilliseconds} ms");
    sw.Restart();
    var mesh = man.Mesh;
    Console.WriteLine($"mesh {sw.ElapsedMilliseconds} ms, {mesh.TriangleCount} tris");
    var scene = new Scene();
    scene.Objects.Add(new SceneObject { Mesh = mesh, Material = new SceneMaterial { BaseColor = new Vector3(0.5f, 0.47f, 0.43f), Roughness = 0.45f } });
    var images = new List<RasterImage>();
    foreach (var yaw in new[] { 20f, 90f, 200f })
    {
        var cam = new OrbitCamera { Target = new Vector3(0, (float)body.Height / 2, 0), Yaw = yaw, Pitch = 6 };
        cam.Distance = OrbitCamera.FitDistance((float)body.Height * 0.55f, 50, 0.8f, cam.FovY);
        sw.Restart();
        images.Add(SoftwareRenderer.Render(scene, cam, 480, 600));
        Console.WriteLine($"render {sw.ElapsedMilliseconds} ms");
    }
    Save(images, output);
}

if (mode == "drape")
{
    var project = LoadProject(args.Length > 2 ? args[2] : "mens-tshirt");
    var frames = args.Length > 3 ? int.Parse(args[3]) : 150;
    var substeps = args.Length > 4 ? int.Parse(args[4]) : 10;
    var result = GarmentDrape.Simulate(project, new DrapeOptions { Frames = frames, Substeps = substeps });
    Console.WriteLine($"drape {result.Milliseconds:0} ms, {result.Particles} particles, {result.Pieces.Count} pieces");
    foreach (var l in result.Log) Console.WriteLine("  " + l);
    foreach (var p in result.Pieces)
    {
        double a3 = 0, a2 = 0, minY = 1e9;
        for (var t = 0; t < p.Indices.Length; t += 3)
        {
            int i0 = p.Indices[t], i1 = p.Indices[t + 1], i2 = p.Indices[t + 2];
            a3 += Vector3.Cross(p.Positions[i1] - p.Positions[i0], p.Positions[i2] - p.Positions[i0]).Length() / 2;
            var r0 = p.Mesh.Rest[i0]; var r1 = p.Mesh.Rest[i1]; var r2 = p.Mesh.Rest[i2];
            a2 += Math.Abs((r1.X - r0.X) * (r2.Y - r0.Y) - (r1.Y - r0.Y) * (r2.X - r0.X)) / 2;
        }
        foreach (var q in p.Positions) minY = Math.Min(minY, q.Y);
        Console.WriteLine($"  {p.Instance.Piece.Source.Name}{(p.Instance.Side > 0 ? "+" : "-")}: area ratio {a3 / a2:0.000}, top {p.Positions.Max(q => q.Y):0.0} bottom {minY:0.0}");
    }
    var scene = new Scene();
    scene.Objects.Add(new SceneObject { Mesh = result.Mannequin.Mesh, Material = new SceneMaterial { BaseColor = new Vector3(0.5f, 0.47f, 0.43f), Roughness = 0.45f } });
    foreach (var p in result.Pieces)
    {
        var mat = project.FindMaterial(p.Instance.Piece.Source.MaterialId);
        var mesh = p.ToMesh();
        var color = ColorSpace.HexToLinear(mat?.Color ?? "#cccccc");
        if (Environment.GetEnvironmentVariable("PIECECOLORS") == "1")
        {
            var h = p.Instance.Index * 0.618f % 1;
            color = new Vector3(0.5f + 0.4f * MathF.Cos(6.28f * h), 0.5f + 0.4f * MathF.Cos(6.28f * (h + 0.33f)), 0.5f + 0.4f * MathF.Cos(6.28f * (h + 0.67f))) * 0.6f;
        }
        var so = new SceneObject { Mesh = mesh, Material = new SceneMaterial { BaseColor = color, TwoSided = true, Sheen = 0.3f } };
        scene.Objects.Add(so);
    }
    var body = result.Mannequin.Body;
    var images = new List<RasterImage>();
    foreach (var yaw in new[] { 20f, 90f, 200f })
    {
        var cam = new OrbitCamera { Target = new Vector3(0, (float)body.Height / 2, 0), Yaw = yaw, Pitch = 6 };
        cam.Distance = OrbitCamera.FitDistance((float)body.Height * 0.55f, 50, 0.8f, cam.FovY);
        images.Add(SoftwareRenderer.Render(scene, cam, 480, 600));
    }
    var zoomY = float.TryParse(Environment.GetEnvironmentVariable("ZOOMY"), out var zy) ? zy : (float)body.ShoulderY - 12;
    var zoomR = float.TryParse(Environment.GetEnvironmentVariable("ZOOMR"), out var zr) ? zr : 30;
    var zoomYaw = float.TryParse(Environment.GetEnvironmentVariable("ZOOMYAW"), out var zyw) ? zyw : 30;
    var close = new OrbitCamera { Target = new Vector3(0, zoomY, 0), Yaw = zoomYaw, Pitch = 12 };
    close.Distance = OrbitCamera.FitDistance(zoomR, zoomR, 0.8f, close.FovY);
    images.Add(SoftwareRenderer.Render(scene, close, 480, 600));
    Save(images, output);
}

if (mode == "batch")
{
    var ids = args.Length > 2 ? args[2].Split(',') : ["mens-tshirt", "mens-shirt", "mens-hoodie", "mens-jeans", "womens-shift-dress", "womens-a-line-skirt"];
    var yaw = args.Length > 3 ? float.Parse(args[3]) : 25;
    var images = new List<RasterImage>();
    foreach (var id in ids)
    {
        var project = LoadProject(id);
        var result = GarmentDrape.Simulate(project, new DrapeOptions());
        Console.WriteLine($"{id}: {result.Milliseconds:0} ms, {result.Particles} particles");
        foreach (var l in result.Log) Console.WriteLine("    " + l);
        images.Add(RenderSimple(project, result, yaw, 360, 460));
    }
    Save(images, output);
}

if (mode == "final")
{
    // final look through the public renderer: final out [ids] [angles] [width] [height] [zoom]
    var ids = (args.Length > 2 ? args[2] : "mens-tshirt").Split(',');
    var angles = (args.Length > 3 ? args[3] : "20").Split(',').Select(a => double.Parse(a, System.Globalization.CultureInfo.InvariantCulture)).ToList();
    var w = args.Length > 4 ? int.Parse(args[4]) : 420;
    var h = args.Length > 5 ? int.Parse(args[5]) : 560;
    var zoom = args.Length > 6 ? double.Parse(args[6], System.Globalization.CultureInfo.InvariantCulture) : 1;
    var images = new List<RasterImage>();
    foreach (var id in ids)
    {
        var project = LoadProject(id);
        if (Environment.GetEnvironmentVariable("HOODDOWN") == "1") project.Preview.HoodDown = true;
        sw.Restart();
        var drape = GarmentDrape.GetOrSimulate(project);
        var t1 = sw.ElapsedMilliseconds;
        sw.Restart();
        foreach (var angle in angles)
        {
            var opts = new GarmentRenderOptions { Width = w, Height = h, Angle = angle, Zoom = zoom };
            if (Environment.GetEnvironmentVariable("STEP") is { } st) opts.Step = int.Parse(st);
            images.Add(GarmentRenderer.Render(project, drape, opts));
        }
        Console.WriteLine($"{id}: drape {t1} ms, render {sw.ElapsedMilliseconds} ms");
    }
    Save(images, output);
}

if (mode == "close")
{
    // a detail through the public scene: close out id yaw,pitch,x,y,z,radius [yaw,pitch,...]... (y from the neck base)
    var project = LoadProject(args[2]);
    if (Environment.GetEnvironmentVariable("HOODDOWN") == "1") project.Preview.HoodDown = true;
    var drape = GarmentDrape.GetOrSimulate(project);
    Console.WriteLine($"{args[2]}: drape {drape.Milliseconds:0} ms");
    if (Environment.GetEnvironmentVariable("SEAMLOG") == "1") foreach (var l in drape.Log) Console.WriteLine("  " + l);
    var scene = GarmentScene.Build(project, drape);
    var images = new List<RasterImage>();
    foreach (var view in args.Skip(3))
    {
        var v = view.Split(',').Select(t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var cam = new OrbitCamera { Target = new Vector3(v[2], (float)drape.Mannequin.Body.NeckBaseY + v[3], v[4]), Yaw = v[0], Pitch = v[1] };
        cam.Distance = OrbitCamera.FitDistance(v[5], v[5], 0.9f, cam.FovY);
        images.Add(SoftwareRenderer.Render(scene, cam, 480, 530));
    }
    Save(images, output);
}

// a sample id, or the path of a .swcad file
static SewingCAD.Core.Model.Project LoadProject(string id) =>
    File.Exists(id) ? SewingCAD.Core.IO.ProjectSerializer.Load(id) : SampleLibrary.Load(id);

static RasterImage RenderSimple(SewingCAD.Core.Model.Project project, DrapeResult result, float yaw, int w, int h)
{
    var scene = new Scene();
    scene.Objects.Add(new SceneObject { Mesh = result.Mannequin.Mesh, Material = new SceneMaterial { BaseColor = new Vector3(0.5f, 0.47f, 0.43f), Roughness = 0.45f } });
    foreach (var p in result.Pieces)
    {
        var mat = project.FindMaterial(p.Instance.Piece.Source.MaterialId);
        var color = ColorSpace.HexToLinear(mat?.Color ?? "#cccccc");
        scene.Objects.Add(new SceneObject { Mesh = p.ToMesh(), Material = new SceneMaterial { BaseColor = color, TwoSided = true, Sheen = 0.3f } });
    }
    var body = result.Mannequin.Body;
    var cam = new OrbitCamera { Target = new Vector3(0, (float)body.Height / 2, 0), Yaw = yaw, Pitch = 6 };
    cam.Distance = OrbitCamera.FitDistance((float)body.Height * 0.55f, 50, w / (float)h, cam.FovY);
    return SoftwareRenderer.Render(scene, cam, w, h);
}

if (mode == "probe")
{
    var project = LoadProject(args[2]);
    var ev = ProjectEvaluator.Evaluate(project);
    foreach (var k in new[] { "waist", "hip", "chest", "talia", "biodra", "klatka" }) Console.WriteLine($"{k} = {(ev.Values.TryGetValue(k, out var v) ? v : double.NaN)}");
    var body = new BodyModel(ev.Values, project.Audience == "women");
    var man = Mannequin.For(body);
    Console.WriteLine($"WaistY {body.WaistY:0.0} HipY {body.HipY:0.0} CrotchY {body.CrotchY:0.0}");
    for (var y = 124; y >= 60; y -= 4)
    {
        float front = 0, back = 0;
        while (man.Distance(new Vector3(3, y, front)) < 0) front += 0.1f;
        while (man.Distance(new Vector3(3, y, back)) < 0) back -= 0.1f;
        Console.WriteLine($"y {y}: girth {man.Girth(y):0.0}, front {front:0.0}, back {back:0.0}");
    }
    foreach (var p in ev.Pieces) Console.WriteLine($"{p.Source.Name}: " + string.Join(", ", p.Edges.Select((e, i) => $"[{i}] {e.Length:0.0}")));
}

if (mode == "collar")
{
    // collar profile at the centre back: rest height above the neck seam vs. 3D height and depth
    var project = LoadProject(args[2]);
    var drape = Environment.GetEnvironmentVariable("FRAMES") is { } fr ? GarmentDrape.Simulate(project, new DrapeOptions { Frames = int.Parse(fr) }) : GarmentDrape.GetOrSimulate(project);
    foreach (var p in drape.Pieces.Where(p => p.Instance.Region == "collar"))
    {
        Console.WriteLine($"{p.Instance.Piece.Source.Name}{(p.Instance.Side > 0 ? "+" : "-")}");
        var bottom = p.Mesh.Rest.Max(r => r.Y);
        var rows = p.Positions.Select((q, i) => (q, r: p.Mesh.Rest[i])).Where(t => MathF.Abs(t.q.X) < 2 && t.q.Z < 0).OrderByDescending(t => t.r.Y);
        foreach (var (q, r) in rows) Console.WriteLine($"  h {bottom - r.Y:0.0}: y {q.Y:0.0} z {q.Z:0.0}");
    }
}

static void Save(List<RasterImage> images, string path)
{
    var w = images.Sum(i => i.Width);
    var h = images.Max(i => i.Height);
    var all = new RasterImage(w, h);
    var x0 = 0;
    foreach (var img in images)
    {
        for (var y = 0; y < img.Height; y++)
            Array.Copy(img.Pixels, y * img.Width, all.Pixels, y * w + x0, img.Width);
        x0 += img.Width;
    }
    File.WriteAllBytes(path, all.ToPng());
}
