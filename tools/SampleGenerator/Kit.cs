using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SampleGenerator;

/// <summary>Helpers shared by the sample projects.</summary>
public static class Kit
{
    public static Project New(string name, string category, string audience, int difficulty, string summary, string description,
        string mannequin = "male")
    {
        var p = ProjectTemplates.Blank(polish: true, audience == "kids" ? "men" : audience, localizedNames: false);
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
            // average 8-year-old (the size 128 of the table below)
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
        string pattern = "none", string? patternColor = null, double width = 150, string notes = "", bool folded = false)
    {
        var m = ProjectEditor.AddMaterial(p, name, fabric, color, gsm, id);
        m.Pattern = pattern;
        m.PatternColor = patternColor;
        m.Width = width;
        m.Notes = notes;
        m.CutFolded = folded;
        return m;
    }

    public static void Vars(Project p, params (string Name, string Formula, string Description)[] vars)
    {
        foreach (var (n, f, d) in vars) ProjectEditor.SetVariable(p, n, f, d);
    }

    /// <summary>Adds size profiles from a table with every standard measurement (a size without its own arm would keep the default sleeve).</summary>
    public static void Sizes(Project p, params string[] sizes)
    {
        var table = new Dictionary<string, Dictionary<string, double>>
        {
            ["S"] = new() { ["chest"] = 92, ["waist"] = 78, ["hip"] = 94, ["neck"] = 38, ["height"] = 174, ["upperArm"] = 30, ["thigh"] = 54, ["shoulder"] = 15, ["armLength"] = 62, ["wrist"] = 17.5, ["inseam"] = 80, ["rise"] = 26, ["backLength"] = 44, ["head"] = 56.5, ["backWidth"] = 38.5 },
            ["M"] = new() { ["chest"] = 100, ["waist"] = 86, ["hip"] = 100, ["neck"] = 40, ["height"] = 178, ["upperArm"] = 32, ["thigh"] = 58, ["shoulder"] = 15.5, ["armLength"] = 63, ["wrist"] = 18, ["inseam"] = 81, ["rise"] = 27, ["backLength"] = 45, ["head"] = 57, ["backWidth"] = 40 },
            ["L"] = new() { ["chest"] = 108, ["waist"] = 96, ["hip"] = 106, ["neck"] = 42, ["height"] = 182, ["upperArm"] = 34, ["thigh"] = 62, ["shoulder"] = 16, ["armLength"] = 64, ["wrist"] = 18.5, ["inseam"] = 82, ["rise"] = 28, ["backLength"] = 46, ["head"] = 57.5, ["backWidth"] = 41.5 },
            ["XL"] = new() { ["chest"] = 116, ["waist"] = 106, ["hip"] = 112, ["neck"] = 44, ["height"] = 184, ["upperArm"] = 36, ["thigh"] = 66, ["shoulder"] = 16.5, ["armLength"] = 65, ["wrist"] = 19, ["inseam"] = 82.5, ["rise"] = 29, ["backLength"] = 47, ["head"] = 58, ["backWidth"] = 43 },
            ["36"] = new() { ["chest"] = 84, ["waist"] = 68, ["hip"] = 92, ["neck"] = 34, ["height"] = 164, ["upperArm"] = 26, ["thigh"] = 52, ["shoulder"] = 12.6, ["armLength"] = 57, ["wrist"] = 15.4, ["inseam"] = 75.5, ["rise"] = 25.2, ["backLength"] = 40.4, ["head"] = 54.5, ["backWidth"] = 34 },
            ["38"] = new() { ["chest"] = 88, ["waist"] = 72, ["hip"] = 96, ["neck"] = 35, ["height"] = 166, ["upperArm"] = 27, ["thigh"] = 54, ["shoulder"] = 12.8, ["armLength"] = 57.5, ["wrist"] = 15.7, ["inseam"] = 76, ["rise"] = 25.6, ["backLength"] = 40.7, ["head"] = 54.8, ["backWidth"] = 34.5 },
            ["40"] = new() { ["chest"] = 92, ["waist"] = 76, ["hip"] = 100, ["neck"] = 36, ["height"] = 168, ["upperArm"] = 28, ["thigh"] = 56, ["shoulder"] = 13, ["armLength"] = 58, ["wrist"] = 16, ["inseam"] = 76.5, ["rise"] = 26, ["backLength"] = 41, ["head"] = 55, ["backWidth"] = 35 },
            ["42"] = new() { ["chest"] = 96, ["waist"] = 80, ["hip"] = 104, ["neck"] = 37, ["height"] = 170, ["upperArm"] = 29, ["thigh"] = 58, ["shoulder"] = 13.2, ["armLength"] = 58.5, ["wrist"] = 16.3, ["inseam"] = 77, ["rise"] = 26.4, ["backLength"] = 41.3, ["head"] = 55.3, ["backWidth"] = 36 },
            // children, by height
            ["104"] = new() { ["height"] = 104, ["chest"] = 56, ["waist"] = 53, ["hip"] = 59, ["neck"] = 26, ["shoulder"] = 8, ["backWidth"] = 23, ["backLength"] = 25, ["armLength"] = 35, ["upperArm"] = 17.5, ["wrist"] = 12.3, ["inseam"] = 43, ["thigh"] = 34, ["rise"] = 17, ["head"] = 50.5 },
            ["116"] = new() { ["height"] = 116, ["chest"] = 60, ["waist"] = 55.5, ["hip"] = 63, ["neck"] = 27.5, ["shoulder"] = 8.7, ["backWidth"] = 25, ["backLength"] = 27.5, ["armLength"] = 39, ["upperArm"] = 18.7, ["wrist"] = 12.9, ["inseam"] = 50, ["thigh"] = 37, ["rise"] = 18.5, ["head"] = 51.3 },
            ["128"] = new() { ["height"] = 128, ["chest"] = 64, ["waist"] = 58, ["hip"] = 68, ["neck"] = 29, ["shoulder"] = 9.5, ["backWidth"] = 27, ["backLength"] = 30, ["armLength"] = 43, ["upperArm"] = 20, ["wrist"] = 13.5, ["inseam"] = 56, ["thigh"] = 40, ["rise"] = 20, ["head"] = 52 },
            ["140"] = new() { ["height"] = 140, ["chest"] = 70, ["waist"] = 61.5, ["hip"] = 74, ["neck"] = 30.5, ["shoulder"] = 10.3, ["backWidth"] = 29.5, ["backLength"] = 33, ["armLength"] = 47, ["upperArm"] = 21.5, ["wrist"] = 14.2, ["inseam"] = 62.5, ["thigh"] = 43.5, ["rise"] = 21.5, ["head"] = 53 },
        };
        foreach (var s in sizes) ProjectEditor.SetProfile(p, s, table[s]);
    }

    public static Seam Sew(Project p, PieceBuilder a, string fromA, PieceBuilder b, string fromB, string name,
        int topstitch = 0, string? thread = null) =>
        ProjectEditor.AddSeam(p, a.Id, a.EdgeFrom(fromA), b.Id, b.EdgeFrom(fromB), thread, topstitch, name);

    /// <summary>Seam of several edges per side; <paramref name="ease"/> is the intended length difference (A − B).</summary>
    public static Seam SewMany(Project p, string name, (PieceBuilder Piece, string From)[] a, (PieceBuilder Piece, string From)[] b,
        string? ease = null, int topstitch = 0, string? thread = null)
    {
        var seam = Sew(p, a[0].Piece, a[0].From, b[0].Piece, b[0].From, name, topstitch, thread);
        foreach (var (piece, from) in a.Skip(1)) ProjectEditor.AddSeamEdge(p, seam.Id, true, piece.Id, piece.EdgeFrom(from));
        foreach (var (piece, from) in b.Skip(1)) ProjectEditor.AddSeamEdge(p, seam.Id, false, piece.Id, piece.EdgeFrom(from));
        ProjectEditor.SetSeamEase(p, seam.Id, ease);
        return seam;
    }

    /// <summary>Half of the neckline, armhole… as a formula: the sum of the lengths of the given edges.</summary>
    public static string Len(params (string Piece, string From)[] edges) =>
        "(" + string.Join(" + ", edges.Select(e => $"{e.Piece}.{e.From}.len")) + ")";

    public static InstructionStep Step(Project p, string title, string body, PieceBuilder[] pieces, Seam[]? seams = null)
    {
        var s = ProjectEditor.AddInstruction(p, title, body, pieces.Select(x => x.Id), seams?.Select(x => x.Id));
        return s;
    }

    // ---------------------------------------------------------------- illustrations

    public static InstructionStep Fig(this InstructionStep step, StepFigure figure, string caption = "")
    {
        if (caption.Length > 0) figure.Caption = caption;
        step.Figures.Add(figure);
        return step;
    }

    /// <summary>Drawing of a seam: pieces right sides together with stitching line and pins (or side by side for curved edges).</summary>
    public static InstructionStep Seam(this InstructionStep step, Project p, Seam seam, string caption) =>
        step.Fig(FigureFactory.ForSeam(p, seam), caption);

    /// <summary>Drawing of seams of the same two pieces in one figure.</summary>
    public static InstructionStep Seams(this InstructionStep step, Project p, string caption, params Seam[] seams) =>
        step.Fig(FigureFactory.ForSeams(p, SewingCAD.Core.Evaluation.ProjectEvaluator.Evaluate(p), seams), caption);

    /// <summary>Pieces laid flat; each given with the side facing up ("right"/"wrong").</summary>
    public static InstructionStep Flat(this InstructionStep step, string caption, params (PieceBuilder Piece, string Side)[] pieces)
    {
        var fig = new StepFigure { Kind = FigureKinds.Diagram, Caption = caption };
        foreach (var (piece, side) in pieces) fig.Pieces.Add(new FigurePiece { PieceId = piece.Id, Side = side });
        step.Figures.Add(fig);
        return step;
    }

    /// <summary>One piece with stitching lines on the given edges (named by their start point).</summary>
    public static InstructionStep Stitched(this InstructionStep step, string caption, PieceBuilder piece, string side, string style,
        params string[] edgesFrom)
    {
        var fig = new StepFigure { Kind = FigureKinds.Diagram, Caption = caption };
        fig.Pieces.Add(new FigurePiece { PieceId = piece.Id, Side = side });
        foreach (var e in edgesFrom) fig.Stitches.Add(new FigureStitch { PieceId = piece.Id, Edge = piece.EdgeFrom(e), Style = style });
        step.Figures.Add(fig);
        return step;
    }

    public static InstructionStep Section(this InstructionStep step, string type, string caption) =>
        step.Fig(FigureFactory.Section(type), caption);

    public static InstructionStep Machine(this InstructionStep step, string stitch, double length, double width = 0, string needle = "",
        string foot = "", string notes = "") =>
        step.Fig(FigureFactory.Machine(stitch, length, width, needle, foot, notes: notes));

    public static InstructionStep Cutting(this InstructionStep step, string? materialId, string caption) =>
        step.Fig(FigureFactory.Cutting(materialId), caption);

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

    /// <summary>
    /// Adds the fabric to buy for every size to the description. Calculated from the cutting layout, so that it always agrees with the pattern.
    /// </summary>
    public static void FabricTable(Project p)
    {
        var sizes = p.Profiles.Count > 0 ? p.Profiles.Cast<MeasurementProfile?>().ToList() : [null];
        var layouts = sizes.Select(s => SewingCAD.Core.Export.CuttingLayout.Compute(SewingCAD.Core.Evaluation.PatternCheck.EvaluateSize(p, s))).ToList();
        var pl = System.Globalization.CultureInfo.GetCultureInfo("pl-PL");
        var sb = new System.Text.StringBuilder("\n\n## Ile materiału kupić\n");
        sb.Append("| Materiał (szerokość) |" + string.Concat(sizes.Select(s => $" {s?.Name ?? "Długość"} |")) + "\n");
        sb.Append("|---|" + string.Concat(sizes.Select(_ => "---|")) + "\n");
        foreach (var m in layouts[0])
            sb.Append($"| {m.Material.Name} ({m.FabricWidth:0} cm) |"
                + string.Concat(layouts.Select(l => string.Create(pl, $" {l.First(x => x.Material == m.Material).BuyLength / 100:0.0} m |"))) + "\n");
        sb.Append("\nDługości wynikają z planów krojenia (tkanina złożona lub rozłożona, tak jak w instrukcji). Dolicz 5–10% na zbieganie w praniu, a przy kratce i pasach także na dopasowanie wzoru.");
        p.Description = p.Description.TrimEnd() + sb;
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
