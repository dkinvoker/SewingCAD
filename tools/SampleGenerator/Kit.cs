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
        string pattern = "none", string? patternColor = null, double width = 150, string notes = "", bool folded = false, bool foldedToMiddle = false)
    {
        var m = ProjectEditor.AddMaterial(p, name, fabric, color, gsm, id);
        m.Pattern = pattern;
        m.PatternColor = patternColor;
        m.Width = width;
        m.Notes = notes;
        m.CutFolded = folded || foldedToMiddle;
        // one way in every size, because the text of the cutting step describes it
        if (m.CutFolded) m.FoldLayout = foldedToMiddle ? FoldLayouts.Middle : FoldLayouts.Half;
        return m;
    }

    public static void Vars(Project p, params (string Name, string Formula, string Description)[] vars)
    {
        foreach (var (n, f, d) in vars) ProjectEditor.SetVariable(p, n, f, d);
    }

    /// <summary>Elastic that runs from (x, y) to (x2, y2) on a piece; that distance is the length to cut, unless CutLength says otherwise.</summary>
    public static Accessory Elastic(Project p, PieceBuilder on, string name, double width, string x, string y, string x2, string y2) =>
        ProjectEditor.AddAccessory(p, AccessoryTypes.Elastic, on.Id, x, y, x2, y2, size: width, color: "#F4F4F4", finish: "fabric", name: name);

    private static void FuseMaterial(Project p)
    {
        if (p.FindMaterial("fuse") == null) Mat(p, "fuse", "Flizelina", FabricTypes.Interfacing, "#FFFFFF", 40, width: 150, notes: "Klejowa");
    }

    /// <summary>A rectangle of interfacing, without allowances.</summary>
    public static PieceBuilder FuseStrip(Project p, string id, string name, string w, string h, int cut = 1)
    {
        FuseMaterial(p);
        return Blocks.Rect(p, id, name, "fuse", w, h).Cut(cut).Allowance("0");
    }

    /// <summary>Interfacing of the shape of a whole piece: a copy of it without allowances, lines and notions.</summary>
    public static PieceBuilder FuseCopy(Project p, string id, PieceBuilder of, string name)
    {
        FuseMaterial(p);
        var copy = ProjectEditor.DuplicatePiece(p, of.Id, name);
        p.Accessories.RemoveAll(a => a.PieceId == copy.Id);
        p.Embroideries.RemoveAll(e => e.PieceId == copy.Id);
        copy.Id = id;
        copy.MaterialId = "fuse";
        copy.Notes = "";
        copy.SeamAllowance = "0";
        foreach (var edge in copy.Outline) edge.SeamAllowance = null;
        copy.InternalLines.Clear();
        copy.Notches.Clear();
        copy.Placement.Region = "flat";
        copy.Placement.Folded = false;
        return new PieceBuilder(p, copy);
    }

    /// <summary>Puts the interfacing pieces into the cutting step, with their cutting plan.</summary>
    public static void Interfacing(Project p, params PieceBuilder[] pieces)
    {
        var step = p.Instructions.First(s => s.Title.Contains("kroj", StringComparison.OrdinalIgnoreCase));
        step.Pieces.AddRange(pieces.Select(x => x.Id));
        step.Cutting("fuse", "Flizelina – bez naddatków");
    }

    /// <summary>Adds sizes from the standard tables of the program (women, men or children, by the audience of the project).</summary>
    public static void Sizes(Project p, params string[] sizes) => SizeTables.Add(p, SizeTables.For(p), sizes);

    /// <summary>
    /// Notches of a band that is sewn on by a horizontal edge: the places (cm from its left end) where the centres, shoulders or
    /// quarters meet it. Folded bands get the same notches on their other long edge, since both are caught in the seam.
    /// </summary>
    public static PieceBuilder BandNotches(PieceBuilder band, string edge, string? other, params string[] at)
    {
        var i = 0;
        foreach (var from in other == null ? new[] { edge } : [edge, other])
            foreach (var x in at)
            {
                var name = $"M{++i}";
                band.Pt(name, x.Replace(band.Id + ".", ""), $"{from}.y", true).Notch(name);
            }
        return band;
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
    public static void FabricTable(Project p, string language = "pl")
    {
        var sizes = p.Profiles.Count > 0 ? p.Profiles.Cast<MeasurementProfile?>().ToList() : [null];
        var layouts = sizes.Select(s => SewingCAD.Core.Export.CuttingLayout.Compute(SewingCAD.Core.Evaluation.PatternCheck.EvaluateSize(p, s))).ToList();
        var pl = language == "pl";
        var culture = System.Globalization.CultureInfo.GetCultureInfo(pl ? "pl-PL" : "en-GB");
        var sb = new System.Text.StringBuilder(pl ? "\n\n## Ile materiału kupić\n" : "\n\n## How much fabric to buy\n");
        string Length(IReadOnlyList<SewingCAD.Core.Export.MaterialLayout> layout, SewingCAD.Core.Export.MaterialLayout m) =>
            string.Create(culture, $" {layout.First(x => x.Material == m.Material).BuyLength / 100:0.0} m |");
        void Row(string first, IEnumerable<string> cells) => sb.Append($"| {first} |" + string.Concat(cells) + "\n");
        if (sizes.Count <= 6)
        {
            Row(pl ? "Materiał (szerokość)" : "Fabric (width)", sizes.Select(s => $" {s?.Name ?? (pl ? "Długość" : "Length")} |"));
            sb.Append("|---|" + string.Concat(sizes.Select(_ => "---|")) + "\n");
            foreach (var m in layouts[0]) Row($"{m.Material.Name} ({m.FabricWidth:0} cm)", layouts.Select(l => Length(l, m)));
        }
        else
        {
            // many sizes would not fit across a page
            Row(pl ? "Rozmiar" : "Size", layouts[0].Select(m => $" {m.Material.Name} ({m.FabricWidth:0} cm) |"));
            sb.Append("|---|" + string.Concat(layouts[0].Select(_ => "---|")) + "\n");
            for (var i = 0; i < sizes.Count; i++) Row(sizes[i]!.Name, layouts[0].Select(m => Length(layouts[i], m)));
        }
        sb.Append(pl
            ? "\nDługości wynikają z planów krojenia (tkanina złożona lub rozłożona, tak jak w instrukcji). Dolicz 5–10% na zbieganie w praniu, a przy kratce i pasach także na dopasowanie wzoru."
            : "\nThe lengths come from the cutting plans (fabric folded or opened out, as in the instructions). Add 5–10% for shrinkage in the wash, and more to match checks or stripes.");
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
