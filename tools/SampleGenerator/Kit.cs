using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SampleGenerator;

/// <summary>Helpers shared by the sample projects.</summary>
public static class Kit
{
    public static Project New(string name, string category, string audience, int difficulty, string summary, string description,
        string mannequin = "male")
    {
        var p = ProjectTemplates.Blank(polish: true, audience == "kids" ? "men" : audience);
        p.Materials.Clear();
        p.Name = name;
        p.Category = category;
        p.Audience = audience;
        p.Difficulty = difficulty;
        p.Summary = summary;
        p.Description = description;
        p.Author = "SewingCAD";
        p.Preview.Mannequin = audience == "women" ? "female" : mannequin;
        if (audience == "kids")
        {
            // average 8-year-old
            var kid = new Dictionary<string, double>
            {
                ["height"] = 128, ["chest"] = 64, ["waist"] = 58, ["hip"] = 68, ["neck"] = 29, ["shoulder"] = 9.5,
                ["backWidth"] = 27, ["backLength"] = 30, ["armLength"] = 43, ["upperArm"] = 20, ["wrist"] = 13.5,
                ["inseam"] = 56, ["thigh"] = 40, ["rise"] = 20, ["head"] = 52,
            };
            foreach (var (k, v) in kid) ProjectEditor.SetMeasurement(p, k, v);
        }
        return p;
    }

    public static Material Mat(Project p, string id, string name, string fabric, string color, double? gsm,
        string pattern = "none", string? patternColor = null, double width = 150, string notes = "")
    {
        var m = ProjectEditor.AddMaterial(p, name, fabric, color, gsm, id);
        m.Pattern = pattern;
        m.PatternColor = patternColor;
        m.Width = width;
        m.Notes = notes;
        return m;
    }

    public static void Vars(Project p, params (string Name, string Formula, string Description)[] vars)
    {
        foreach (var (n, f, d) in vars) ProjectEditor.SetVariable(p, n, f, d);
    }

    /// <summary>Adds size profiles from a compact table: name → (chest, waist, hip, neck, height).</summary>
    public static void MenSizes(Project p, params string[] sizes)
    {
        var table = new Dictionary<string, Dictionary<string, double>>
        {
            ["S"] = new() { ["chest"] = 92, ["waist"] = 78, ["hip"] = 94, ["neck"] = 38, ["height"] = 174, ["upperArm"] = 30, ["thigh"] = 54 },
            ["M"] = new() { ["chest"] = 100, ["waist"] = 86, ["hip"] = 100, ["neck"] = 40, ["height"] = 178, ["upperArm"] = 32, ["thigh"] = 58 },
            ["L"] = new() { ["chest"] = 108, ["waist"] = 96, ["hip"] = 106, ["neck"] = 42, ["height"] = 182, ["upperArm"] = 34, ["thigh"] = 62 },
            ["XL"] = new() { ["chest"] = 116, ["waist"] = 106, ["hip"] = 112, ["neck"] = 44, ["height"] = 184, ["upperArm"] = 36, ["thigh"] = 66 },
            ["36"] = new() { ["chest"] = 84, ["waist"] = 68, ["hip"] = 92, ["neck"] = 34, ["height"] = 164 },
            ["38"] = new() { ["chest"] = 88, ["waist"] = 72, ["hip"] = 96, ["neck"] = 35, ["height"] = 166 },
            ["40"] = new() { ["chest"] = 92, ["waist"] = 76, ["hip"] = 100, ["neck"] = 36, ["height"] = 168 },
            ["42"] = new() { ["chest"] = 96, ["waist"] = 80, ["hip"] = 104, ["neck"] = 37, ["height"] = 170 },
        };
        foreach (var s in sizes) ProjectEditor.SetProfile(p, s, table[s]);
    }

    public static Seam Sew(Project p, PieceBuilder a, string fromA, PieceBuilder b, string fromB, string name,
        int topstitch = 0, string? thread = null) =>
        ProjectEditor.AddSeam(p, a.Id, a.EdgeFrom(fromA), b.Id, b.EdgeFrom(fromB), thread, topstitch, name);

    public static InstructionStep Step(Project p, string title, string body, PieceBuilder[] pieces, Seam[]? seams = null)
    {
        var s = ProjectEditor.AddInstruction(p, title, body, pieces.Select(x => x.Id), seams?.Select(x => x.Id));
        return s;
    }

    public static InstructionStep Pose(this InstructionStep step, PieceBuilder piece, double rotY = 0, double rotX = 0, double rotZ = 0,
        double lift = 0, bool flipped = false)
    {
        step.Poses[piece.Id] = new PieceTransform { RotY = rotY, RotX = rotX, RotZ = rotZ, Z = lift, Flipped = flipped };
        return step;
    }

    public static void Text(Project p, PieceBuilder piece, string text, double x, double y, double height, string color,
        string stitch = "satin", double width = 1.5)
    {
        foreach (var stroke in SewingCAD.Core.Rendering.StrokeFont.Layout(text, x, y, height))
            ProjectEditor.AddEmbroideryStroke(p, piece.Id, stroke, color, stitch, width, false, "Napis: " + text);
    }

    public static void Stroke(Project p, PieceBuilder piece, string name, string color, string stitch, double width, bool closed,
        params double[] pts) =>
        ProjectEditor.AddEmbroideryStroke(p, piece.Id, pts, color, stitch, width, closed, name);

    /// <summary>Points of a regular star centred at (cx, cy), alternating outer/inner radius.</summary>
    public static double[] Star(double cx, double cy, double r, int arms = 5, double inner = 0.45)
    {
        var list = new List<double>();
        for (var i = 0; i < arms * 2; i++)
        {
            var a = -Math.PI / 2 + i * Math.PI / arms;
            var rr = i % 2 == 0 ? r : r * inner;
            list.Add(Math.Round(cx + Math.Cos(a) * rr, 2));
            list.Add(Math.Round(cy + Math.Sin(a) * rr, 2));
        }
        return [.. list];
    }

    public static double[] Circle(double cx, double cy, double r, int n = 24)
    {
        var list = new List<double>();
        for (var i = 0; i < n; i++)
        {
            var a = i * 2 * Math.PI / n;
            list.Add(Math.Round(cx + Math.Cos(a) * r, 2));
            list.Add(Math.Round(cy + Math.Sin(a) * r, 2));
        }
        return [.. list];
    }

    /// <summary>Lays pieces out left to right in rows for a tidy initial canvas.</summary>
    public static void Layout(Project p)
    {
        var ev = SewingCAD.Core.Evaluation.ProjectEvaluator.Evaluate(p);
        double x = 0, y = 0, rowH = 0;
        foreach (var piece in p.Pieces)
        {
            var e = ev.Piece(piece.Id);
            if (e == null || e.CutLine.Count == 0) continue;
            var minX = e.CutLine.Min(q => q.X);
            var minY = e.CutLine.Min(q => q.Y);
            var w = e.CutLine.Max(q => q.X) - minX;
            var h = e.CutLine.Max(q => q.Y) - minY;
            if (x > 0 && x + w > 180)
            {
                x = 0;
                y += rowH + 8;
                rowH = 0;
            }
            piece.LayoutX = Math.Round(x - minX, 1);
            piece.LayoutY = Math.Round(y - minY, 1);
            x += w + 8;
            rowH = Math.Max(rowH, h);
        }
    }
}
