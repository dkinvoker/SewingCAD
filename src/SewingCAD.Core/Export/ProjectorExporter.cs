using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

public sealed class ProjectorOptions
{
    /// <summary>Light lines on black instead of black lines on white (easier to see on dark fabric).</summary>
    public bool Dark { get; set; }
    /// <summary>Width of the cutting line; a projected line has to be much bolder than a printed one.</summary>
    public double LineMm { get; set; } = 1.5;
    public bool ShowSeamLine { get; set; } = true;
    /// <summary>Profile / person name shown next to the pattern.</summary>
    public string? ProfileName { get; set; }
    /// <summary>"pl" or "en".</summary>
    public string Language { get; set; } = "en";
}

/// <summary>
/// PDF for cutting with a projector: a calibration grid, then one 1:1 page per fabric with the cutting layout of every
/// piece copy on the open fabric (pieces cut on the fold are shown whole), drawn with bold lines and without tiling.
/// </summary>
public static class ProjectorExporter
{
    /// <summary>Acrobat shows at most 14400 pt (508 cm) per side; longer layouts continue on the next page.</summary>
    public const double MaxPageCm = 500;
    private const double Border = 3;

    public static PdfDocument Export(EvaluatedProject project, ProjectorOptions? options = null)
    {
        options ??= new ProjectorOptions();
        var doc = new PdfDocument { Title = project.Source.Name };
        AddPage(doc, Grid(options), options);
        foreach (var layout in CuttingLayout.Compute(project, allowFold: false))
        {
            var drawing = Render(project, layout, options);
            var all = drawing.Bounds;
            for (var y = all.Y; y < all.Bottom - 0.01; y += MaxPageCm)
            {
                drawing.Bounds = new Rect(all.X, y, all.Width, Math.Min(MaxPageCm, all.Bottom - y));
                AddPage(doc, drawing, options);
            }
        }
        return doc;
    }

    public static void Save(EvaluatedProject project, string path, ProjectorOptions? options = null) => Export(project, options).Save(path);

    private static void AddPage(PdfDocument doc, Drawing drawing, ProjectorOptions options)
    {
        var b = drawing.Bounds;
        var (w, h) = (b.Width * PrintExporter.PtPerCm, b.Height * PrintExporter.PtPerCm);
        var page = doc.AddPage(w, h);
        if (options.Dark) page.FillColor("#000000").Rect(0, 0, w, h).Fill();
        PrintExporter.DrawDrawing(page, drawing, b);
    }

    /// <summary>10 cm squares with numbered lines and diagonals: when they measure true on the table, so does the pattern.</summary>
    private static Drawing Grid(ProjectorOptions options)
    {
        const double w = 100;
        const double h = 60;
        var ink = Ink(options);
        var soft = Soft(options);
        var pl = options.Language == "pl";
        var d = new Drawing();
        for (var x = 0; x <= w; x += 10)
        {
            d.Line([new(x, 0), new(x, h)], false, ink, x % 50 == 0 ? 1.5 : 0.8);
            d.Text(new Vec2(x, -0.8), $"{x}", 1.4, ink, TextAnchor.Middle);
        }
        for (var y = 0; y <= h; y += 10)
        {
            d.Line([new(0, y), new(w, y)], false, ink, y % 50 == 0 ? 1.5 : 0.8);
            d.Text(new Vec2(-0.6, y + 0.5), $"{y}", 1.4, ink, TextAnchor.End);
        }
        d.Line([new(0, 0), new(h, h)], false, soft, 0.8);
        d.Line([new(0, h), new(h, 0)], false, soft, 0.8);
        d.Text(new Vec2(0, h + 2.6), pl ? "Kalibracja: każda kratka na stole musi mieć 10 × 10 cm, a obie przekątne tę samą długość."
            : "Calibration: every square on the table must measure 10 × 10 cm and both diagonals must be equally long.", 1.6, ink);
        d.Text(new Vec2(0, h + 5), pl ? "Ustaw rzutnik prosto nad stołem i zmieniaj powiększenie, aż się zgodzi. Nie zmieniaj go na następnych stronach."
            : "Point the projector straight down and change the zoom until it fits. Keep that zoom on the next pages.", 1.6, ink);
        d.Bounds = new Rect(-5, -5, w + 10, h + 12);
        return d;
    }

    /// <summary>The cutting layout of one fabric at 1:1 (origin at the top-left corner of the fabric).</summary>
    public static Drawing Render(EvaluatedProject project, MaterialLayout layout, ProjectorOptions? options = null)
    {
        options ??= new ProjectorOptions();
        var ink = Ink(options);
        var soft = Soft(options);
        var pl = options.Language == "pl";
        var d = new Drawing();
        var width = layout.FabricWidth;
        d.Line([new(0, 0), new(width, 0), new(width, layout.Length), new(0, layout.Length)], true, soft, options.LineMm * 0.6, [12, 8]);
        var title = string.Join(" · ", new[] { project.Source.Name, options.ProfileName, layout.Material.Name,
            (pl ? "tkanina rozłożona pojedynczo, " : "fabric opened flat, ") + $"{width:0} × {layout.BuyLength:0} cm" }.Where(s => !string.IsNullOrEmpty(s)));
        d.Text(new Vec2(0, -1), title, 1.4, ink);

        foreach (var placed in layout.Pieces)
        {
            var whole = placed.Whole;
            List<Vec2> Tr(IEnumerable<Vec2> pts) => pts.Select(placed.Place).ToList();
            foreach (var o in whole.Cut) d.Line(Tr(o), true, ink, options.LineMm);
            if (options.ShowSeamLine)
                foreach (var o in whole.Seam) d.Line(Tr(o), true, soft, options.LineMm * 0.5, [6, 4]);
            foreach (var l in whole.InternalLines) d.Line(Tr(l), false, soft, options.LineMm * 0.6);
            foreach (var (a, b) in whole.Notches) d.Line([placed.Place(a), placed.Place(b)], false, ink, options.LineMm);
            if (whole.Grainline is { } g)
            {
                var (from, to) = (placed.Place(g.From), placed.Place(g.To));
                d.Line([from, to], false, ink, options.LineMm * 0.6);
                foreach (var (tail, tip) in new[] { (from, to), (to, from) })
                {
                    var dir = (tip - tail).Normalized;
                    d.Line([tip - dir * 1.2 + dir.Perp * 0.6, tip, tip - dir * 1.2 - dir.Perp * 0.6], false, ink, options.LineMm * 0.6);
                }
            }
            var name = placed.Piece.Source.Name;
            if (placed.Mirrored) name += pl ? " (lustro)" : " (mirror)";
            var size = Math.Clamp(Math.Min(placed.Box.Width * 1.5 / Math.Max(4, name.Length), placed.Box.Height / 3), 0.6, 2.2);
            var at = placed.LabelPoint;
            if (whole.Grainline is { } grain)
            {
                // beside the grain line when it would run through the name
                var x = (placed.Place(grain.From).X + placed.Place(grain.To).X) / 2;
                var half = name.Length * size * 0.28 + 0.8;
                if (Math.Abs(x - at.X) < half && x + 2 * half < placed.Box.Right) at = new Vec2(x + half, at.Y);
            }
            d.Text(at, name, size, ink, TextAnchor.Middle);
        }
        d.Bounds = new Rect(-Border, -Border, width + 2 * Border, layout.Length + 2 * Border);
        return d;
    }

    private static string Ink(ProjectorOptions o) => o.Dark ? "#FFFFFF" : "#000000";
    private static string Soft(ProjectorOptions o) => o.Dark ? "#7FD4FF" : "#1E5AA8";
}
