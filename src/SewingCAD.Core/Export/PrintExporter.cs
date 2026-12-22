using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

public enum PaperSize { A4, A3, Letter, Plotter }

public sealed class PrintOptions
{
    public PaperSize Paper { get; set; } = PaperSize.A4;
    public bool Landscape { get; set; }
    /// <summary>Printer margin in cm (area not used on each sheet).</summary>
    public double Margin { get; set; } = 1.0;
    public bool IncludeCoverPage { get; set; } = true;
    public RenderOptions Render { get; set; } = new();
    /// <summary>Profile / person name printed on the cover page.</summary>
    public string? ProfileName { get; set; }
    /// <summary>Language for labels on the printout: "pl" or "en".</summary>
    public string Language { get; set; } = "en";
    /// <summary>When set, all these sizes are printed nested on one pattern instead of the evaluated project alone.</summary>
    public IReadOnlyList<SizeVariant>? NestedSizes { get; set; }
}

public sealed record TileInfo(int Row, int Column, Rect Area);

/// <summary>Produces a tiled, 1:1 printable PDF of pattern pieces.</summary>
public static class PrintExporter
{
    public const double PtPerCm = 72 / 2.54;

    public static (double W, double H) PaperCm(PaperSize size, bool landscape)
    {
        var (w, h) = size switch
        {
            PaperSize.A3 => (29.7, 42.0),
            PaperSize.Letter => (21.59, 27.94),
            _ => (21.0, 29.7),
        };
        return landscape ? (h, w) : (w, h);
    }

    public static List<TileInfo> ComputeTiles(Rect content, PrintOptions options)
    {
        var (pw, ph) = PaperCm(options.Paper, options.Landscape);
        var uw = pw - 2 * options.Margin;
        var uh = ph - 2 * options.Margin;
        var cols = Math.Max(1, (int)Math.Ceiling(content.Width / uw));
        var rows = Math.Max(1, (int)Math.Ceiling(content.Height / uh));
        var tiles = new List<TileInfo>();
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < cols; c++)
            tiles.Add(new TileInfo(r, c, new Rect(content.X + c * uw, content.Y + r * uh, uw, uh)));
        return tiles;
    }

    public static PdfDocument Export(EvaluatedProject project, PrintOptions? options = null)
    {
        options ??= new PrintOptions();
        var drawing = options.NestedSizes is { Count: > 0 } sizes
            ? SewingCAD.Core.Export.NestedSizes.Render(sizes, options.Render)
            : PatternRenderer.Render(project, options.Render);
        var content = drawing.Bounds.Inflate(1);
        var doc = new PdfDocument { Title = project.Source.Name };
        var pl = options.Language == "pl";

        if (options.Paper == PaperSize.Plotter)
        {
            var page = doc.AddPage((content.Width + 2) * PtPerCm, (content.Height + 2) * PtPerCm);
            var area = content.Inflate(1);
            DrawDrawing(page, drawing, area);
            DrawTestSquare(page, area, new Vec2(area.X + 1, area.Bottom - 6), pl);
            return doc;
        }

        var tiles = ComputeTiles(content, options);
        var (pwCm, phCm) = PaperCm(options.Paper, options.Landscape);
        var rows = tiles.Max(t => t.Row) + 1;
        var cols = tiles.Max(t => t.Column) + 1;

        if (options.IncludeCoverPage)
            DrawCover(doc.AddPage(pwCm * PtPerCm, phCm * PtPerCm), project, drawing, content, tiles, options, pl);

        foreach (var tile in tiles)
        {
            var page = doc.AddPage(pwCm * PtPerCm, phCm * PtPerCm);
            var pageArea = new Rect(tile.Area.X - options.Margin, tile.Area.Y - options.Margin, pwCm, phCm);
            page.Save();
            // clip to the usable area
            var (cx, cy) = ToPt(pageArea, new Vec2(tile.Area.X, tile.Area.Bottom));
            page.Rect(cx, cy, tile.Area.Width * PtPerCm, tile.Area.Height * PtPerCm).Clip();
            DrawDrawing(page, drawing, pageArea);
            page.Restore();

            // tile frame & alignment marks
            page.StrokeColor("#9AA3AE").LineWidth(0.5).Dash([2, 2]);
            page.Rect(cx, cy, tile.Area.Width * PtPerCm, tile.Area.Height * PtPerCm).Stroke();
            page.Dash(null);
            var label = $"{(char)('A' + tile.Row % 26)}{tile.Column + 1}";
            var (lx, ly) = ToPt(pageArea, new Vec2(tile.Area.X + 0.2, tile.Area.Y - 0.3));
            page.Text(lx, ly, 9, $"{project.Source.Name} — {label} ({tile.Row * cols + tile.Column + 1}/{rows * cols})", "#5A6270");
            // neighbour hints
            var (rx, ry) = ToPt(pageArea, new Vec2(tile.Area.Right - 0.2, tile.Area.Bottom + 0.6));
            page.Text(rx, ry, 7, pl ? "Sklej krawędzie wzdłuż przerywanej ramki" : "Butt edges along the dashed frame", "#9AA3AE", TextAnchor.End);
            if (tile.Row == 0 && tile.Column == 0)
                DrawTestSquare(page, pageArea, new Vec2(tile.Area.X + 0.5, tile.Area.Bottom - 5.5), pl);
        }
        return doc;
    }

    private static (double X, double Y) ToPt(Rect pageArea, Vec2 cm) =>
        ((cm.X - pageArea.X) * PtPerCm, (pageArea.Bottom - cm.Y) * PtPerCm);

    internal static void DrawDrawing(PdfPage page, Drawing drawing, Rect pageArea, double scale = 1)
    {
        (double, double) P(Vec2 v) => ToPt(pageArea, new Vec2(pageArea.X + (v.X - pageArea.X) * scale, pageArea.Y + (v.Y - pageArea.Y) * scale));
        foreach (var item in drawing.Items)
        {
            switch (item)
            {
                case PolylinePrimitive pl when pl.Points.Count > 1:
                {
                    page.StrokeColor(pl.Color).LineWidth(Math.Max(0.2, pl.WidthMm / 10 * PtPerCm * Math.Max(scale, 0.5)))
                        .Dash(pl.DashMm?.Select(d => d / 10 * PtPerCm * Math.Max(scale, 0.3)).ToArray());
                    var (x0, y0) = P(pl.Points[0]);
                    page.MoveTo(x0, y0);
                    for (var i = 1; i < pl.Points.Count; i++)
                    {
                        var (x, y) = P(pl.Points[i]);
                        page.LineTo(x, y);
                    }
                    if (pl.Closed) page.ClosePath();
                    if (pl.Fill != null) page.FillColor(pl.Fill).FillStroke();
                    else page.Stroke();
                    break;
                }
                case CirclePrimitive c:
                {
                    var (x, y) = P(c.Center);
                    page.StrokeColor(c.Color).LineWidth(c.WidthMm / 10 * PtPerCm).Dash(null).Circle(x, y, c.Radius * PtPerCm * scale);
                    if (c.Fill != null) page.FillColor(c.Fill).FillStroke();
                    else page.Stroke();
                    break;
                }
                case TextPrimitive t:
                {
                    var (x, y) = P(t.At);
                    page.Text(x, y, Math.Max(3, t.Size * PtPerCm * scale), t.Text, t.Color, t.Anchor, -t.Rotation);
                    break;
                }
            }
        }
        page.Dash(null);
    }

    private static void DrawTestSquare(PdfPage page, Rect pageArea, Vec2 topLeft, bool pl)
    {
        var (x, y) = ToPt(pageArea, new Vec2(topLeft.X, topLeft.Y + 5));
        page.StrokeColor("#000000").LineWidth(0.8).Dash(null).Rect(x, y, 5 * PtPerCm, 5 * PtPerCm).Stroke();
        page.Text(x + 2.5 * PtPerCm, y + 2.6 * PtPerCm, 9, "5 cm × 5 cm", "#000000", TextAnchor.Middle);
        page.Text(x + 2.5 * PtPerCm, y + 2.0 * PtPerCm, 6, pl ? "Sprawdź skalę 100%" : "Check 100% scale", "#5A6270", TextAnchor.Middle);
    }

    private static void DrawCover(PdfPage page, EvaluatedProject project, Drawing drawing, Rect content,
        List<TileInfo> tiles, PrintOptions options, bool pl)
    {
        var (pwCm, phCm) = PaperCm(options.Paper, options.Landscape);
        var h = phCm * PtPerCm;
        var m = options.Margin * PtPerCm;
        double y = h - m - 20;
        page.Text(m, y, 20, project.Source.Name, "#1F2937");
        y -= 18;
        if (!string.IsNullOrWhiteSpace(project.Source.Summary))
        {
            page.Text(m, y, 10, Truncate(project.Source.Summary, 110), "#4B5563");
            y -= 14;
        }
        if (!string.IsNullOrEmpty(options.ProfileName))
        {
            page.Text(m, y, 10, (pl ? "Wymiary: " : "Measurements: ") + options.ProfileName, "#4B5563");
            y -= 14;
        }
        y -= 6;
        page.Text(m, y, 11, pl ? "Wymiary użyte do wydruku" : "Measurements used", "#111827");
        y -= 14;
        foreach (var meas in project.Source.Measurements)
        {
            var v = project.Values.GetValueOrDefault(meas.Name, meas.Value);
            page.Text(m + 8, y, 9, $"{meas.Name}: {v:0.#} cm", "#374151");
            y -= 11;
            if (y < h / 2) break;
        }
        y -= 6;
        page.Text(m, y, 11, pl ? "Elementy" : "Pieces", "#111827");
        y -= 14;
        foreach (var p in project.Pieces)
        {
            var mat = project.Source.FindMaterial(p.Source.MaterialId)?.Name ?? "-";
            page.Text(m + 8, y, 9, $"{p.Source.Name} — {p.Source.CutCount}× — {mat}", "#374151");
            y -= 11;
            if (y < h / 2 - 40) break;
        }

        // assembly map
        var rows = tiles.Max(t => t.Row) + 1;
        var cols = tiles.Max(t => t.Column) + 1;
        var mapW = pwCm * PtPerCm - 2 * m;
        var mapH = h / 2 - 2 * m - 30;
        var tileW = tiles[0].Area.Width;
        var tileH = tiles[0].Area.Height;
        var scale = Math.Min(mapW / (cols * tileW * PtPerCm), mapH / (rows * tileH * PtPerCm));
        page.Text(m, m + mapH + 14, 11, (pl ? "Mapa sklejania arkuszy" : "Sheet assembly map") + $" ({rows}×{cols})", "#111827");
        var mapArea = new Rect(content.X, content.Y, cols * tileW, rows * tileH);
        foreach (var t in tiles)
        {
            var x = m + (t.Area.X - mapArea.X) * PtPerCm * scale;
            var yy = m + mapH - (t.Area.Bottom - mapArea.Y) * PtPerCm * scale;
            page.StrokeColor("#9AA3AE").LineWidth(0.5).Rect(x, yy, tileW * PtPerCm * scale, tileH * PtPerCm * scale).Stroke();
            page.Text(x + 3, yy + tileH * PtPerCm * scale - 10, 8, $"{(char)('A' + t.Row % 26)}{t.Column + 1}", "#9AA3AE");
        }
        foreach (var item in drawing.Items.OfType<PolylinePrimitive>().Where(i => i.Closed && (i.Color == PatternRenderer.CutColor || SewingCAD.Core.Export.NestedSizes.IsSizeColor(i.Color))))
        {
            page.StrokeColor("#1F2937").LineWidth(0.6);
            for (var i = 0; i < item.Points.Count; i++)
            {
                var p = item.Points[i];
                var x = m + (p.X - mapArea.X) * PtPerCm * scale;
                var yy = m + mapH - (p.Y - mapArea.Y) * PtPerCm * scale;
                if (i == 0) page.MoveTo(x, yy);
                else page.LineTo(x, yy);
            }
            page.ClosePath().Stroke();
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    public static void Save(EvaluatedProject project, string path, PrintOptions? options = null) =>
        Export(project, options).Save(path);
}
