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

/// <summary>One printed sheet: its place in the grid and the part of the drawing it shows.</summary>
public sealed record TileInfo(int Row, int Column, Rect Area)
{
    /// <summary>"A1", "B3": row letter and column number.</summary>
    public string Id => Letters(Row) + (Column + 1);

    private static string Letters(int row) => (row >= 26 ? Letters(row / 26 - 1) : "") + (char)('A' + row % 26);
}

/// <summary>The arranged drawing and the grid of sheets over it. Sheets without any ink are not in <see cref="Tiles"/>.</summary>
public sealed record PrintLayout(Drawing Drawing, IReadOnlyList<TileInfo> Tiles, int Rows, int Columns, double SheetWidth, double SheetHeight);

/// <summary>Produces a tiled, 1:1 printable PDF of pattern pieces.</summary>
public static class PrintExporter
{
    public const double PtPerCm = 72 / 2.54;
    /// <summary>Space kept between pieces on the sheets, cm.</summary>
    private const double PieceGap = 1;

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

    /// <summary>Arranges the pieces (and the 5 cm test square) on sheets; pieces are never scaled.</summary>
    public static PrintLayout Layout(EvaluatedProject project, PrintOptions? options = null)
    {
        options ??= new PrintOptions();
        var (pw, ph) = PaperCm(options.Paper, options.Landscape);
        var (w, h) = (pw - 2 * options.Margin, ph - 2 * options.Margin);
        var render = Localized(options);
        var parts = new List<Drawing>();
        Drawing drawing;
        if (render.UseLayoutPositions)
        {
            drawing = options.NestedSizes is { Count: > 0 } nested ? Core.Export.NestedSizes.Render(nested, render) : PatternRenderer.Render(project, render);
            var shift = new Vec2(-drawing.Bounds.X, -drawing.Bounds.Y);
            var moved = new Drawing();
            moved.Items.AddRange(drawing.Items.Select(i => PageGrid.Move(i, shift)));
            moved.Items.AddRange(TestSquare(options).Items.Select(i => PageGrid.Move(i, new Vec2(0, drawing.Bounds.Height + PieceGap))));
            drawing = moved;
            drawing.Bounds = drawing.ComputeBounds();
        }
        else
        {
            if (options.NestedSizes is { Count: > 0 } sizes)
            {
                var (legend, pieces) = Core.Export.NestedSizes.Parts(sizes, render);
                parts.AddRange(pieces.Select(p => p.Drawing));
                parts.Add(legend);
            }
            else
                foreach (var piece in project.Pieces.Where(p => p.SeamLine.Count >= 3 && (render.PieceIds == null || render.PieceIds.Contains(p.Source.Id))))
                {
                    var part = new Drawing();
                    PatternRenderer.DrawPiece(part, project.Source, piece, new Vec2(0, 0), render);
                    parts.Add(part);
                }
            parts.Add(TestSquare(options));
            drawing = PageGrid.Arrange(parts, w, h, PieceGap);
        }

        var rows = (int)(drawing.Bounds.Bottom / h) + 1;
        var columns = (int)(drawing.Bounds.Right / w) + 1;
        var tiles = new List<TileInfo>();
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
        {
            var area = new Rect(c * w, r * h, w, h);
            if (PageGrid.HasInk(drawing, area)) tiles.Add(new TileInfo(r, c, area));
        }
        return new PrintLayout(drawing, tiles, tiles.Max(t => t.Row) + 1, tiles.Max(t => t.Column) + 1, w, h);
    }

    /// <summary>
    /// The number of sheets with the paper upright and on its side; which one needs fewer depends on the pieces. The plotter
    /// prints one page, so there both are 1.
    /// </summary>
    public static (int Portrait, int Landscape) SheetCounts(EvaluatedProject project, PrintOptions options)
    {
        if (options.Paper == PaperSize.Plotter) return (1, 1);
        int Count(bool landscape) => Layout(project, new PrintOptions
        {
            Paper = options.Paper, Landscape = landscape, Margin = options.Margin, Render = options.Render, Language = options.Language, NestedSizes = options.NestedSizes,
        }).Tiles.Count;
        return (Count(false), Count(true));
    }

    private static RenderOptions Localized(PrintOptions options)
    {
        var r = options.Render;
        return new RenderOptions
        {
            ShowSeamLine = r.ShowSeamLine, ShowCutLine = r.ShowCutLine, ShowPointNames = r.ShowPointNames,
            ShowConstruction = r.ShowConstruction, ShowLabels = r.ShowLabels, UseLayoutPositions = r.UseLayoutPositions,
            PackWidth = r.PackWidth, Gap = r.Gap, PieceIds = r.PieceIds, ExpandCutCount = r.ExpandCutCount,
            Title = r.Title, Subtitle = r.Subtitle, Language = options.Language,
        };
    }

    public static PdfDocument Export(EvaluatedProject project, PrintOptions? options = null)
    {
        options ??= new PrintOptions();
        var doc = new PdfDocument { Title = project.Source.Name };
        var pl = options.Language == "pl";

        if (options.Paper == PaperSize.Plotter)
        {
            ExportPlotter(doc, project, options);
            return doc;
        }

        var layout = Layout(project, options);
        var (pwCm, phCm) = PaperCm(options.Paper, options.Landscape);

        if (options.IncludeCoverPage) DrawCover(doc, project, layout, options, pl);

        var printed = layout.Tiles.Select(t => (t.Row, t.Column)).ToHashSet();
        for (var i = 0; i < layout.Tiles.Count; i++)
        {
            var tile = layout.Tiles[i];
            var page = doc.AddPage(pwCm * PtPerCm, phCm * PtPerCm);
            var pageArea = new Rect(tile.Area.X - options.Margin, tile.Area.Y - options.Margin, pwCm, phCm);
            page.Save();
            // clip to the usable area
            var (cx, cy) = ToPt(pageArea, new Vec2(tile.Area.X, tile.Area.Bottom));
            page.Rect(cx, cy, tile.Area.Width * PtPerCm, tile.Area.Height * PtPerCm).Clip();
            DrawDrawing(page, layout.Drawing, pageArea);
            page.Restore();

            // tile frame
            page.StrokeColor("#9AA3AE").LineWidth(0.5).Dash([2, 2]);
            page.Rect(cx, cy, tile.Area.Width * PtPerCm, tile.Area.Height * PtPerCm).Stroke();
            page.Dash(null);
            DrawDiamonds(page, pageArea, tile, printed, options);
            var room = tile.Area.Width * 0.55 * PtPerCm;
            var (lx, ly) = ToPt(pageArea, new Vec2(tile.Area.X + 0.2, tile.Area.Y - 0.3));
            var count = $" — {tile.Id}  ({i + 1}/{layout.Tiles.Count})";
            page.Text(lx, ly, 9, Truncate(project.Source.Name, 9, room - PdfText.MeasureWidth(count, 9)) + count, "#5A6270");
            var (bx, by) = ToPt(pageArea, new Vec2(tile.Area.X + 0.2, tile.Area.Bottom + 0.6));
            page.Text(bx, by, 7, Truncate(pl ? "Sklej arkusze tak, by ramki i romby się pokryły" : "Join the sheets so that frames and diamonds meet", 7, room), "#7C8591");
        }
        return doc;
    }

    /// <summary>
    /// Half a diamond on each of the two sheets that share an edge (two per edge), with the id of the neighbour next to
    /// it: when the halves make a whole diamond the sheets are in place.
    /// </summary>
    private static void DrawDiamonds(PdfPage page, Rect pageArea, TileInfo tile, HashSet<(int, int)> printed, PrintOptions options)
    {
        var half = Math.Clamp(options.Margin * 0.9, 0.25, 0.45);
        var a = tile.Area;
        void Edge(int dr, int dc)
        {
            if (!printed.Contains((tile.Row + dr, tile.Column + dc))) return;
            var id = new TileInfo(tile.Row + dr, tile.Column + dc, default).Id;
            // the same places on both sheets; on top and bottom they keep clear of the texts in the margin
            foreach (var f in dr == 0 ? new[] { 0.25, 0.75 } : [0.65, 0.85])
            {
                var at = dr == 0 ? new Vec2(dc < 0 ? a.X : a.Right, a.Y + a.Height * f) : new Vec2(a.X + a.Width * f, dr < 0 ? a.Y : a.Bottom);
                var points = new[] { at + new Vec2(-half, 0), at + new Vec2(0, -half), at + new Vec2(half, 0), at + new Vec2(0, half) };
                page.StrokeColor("#4B5563").LineWidth(0.6);
                for (var k = 0; k < 4; k++)
                {
                    var (x, y) = ToPt(pageArea, points[k]);
                    if (k == 0) page.MoveTo(x, y);
                    else page.LineTo(x, y);
                }
                page.ClosePath().Stroke();
                var (text, anchor) = (dr, dc) switch
                {
                    (0, -1) => (at + new Vec2(half + 0.15, 0.12), TextAnchor.Start),
                    (0, 1) => (at + new Vec2(-half - 0.15, 0.12), TextAnchor.End),
                    (-1, _) => (at + new Vec2(0, half + 0.35), TextAnchor.Middle),
                    _ => (at + new Vec2(0, -half - 0.15), TextAnchor.Middle),
                };
                var (tx, ty) = ToPt(pageArea, text);
                page.Text(tx, ty, 8, id, "#4B5563", anchor);
            }
        }
        Edge(0, -1);
        Edge(0, 1);
        Edge(-1, 0);
        Edge(1, 0);
    }

    /// <summary>One continuous page as wide as needed; very long patterns are made wider, then split (PDF page limit).</summary>
    private static void ExportPlotter(PdfDocument doc, EvaluatedProject project, PrintOptions options)
    {
        const double maxCm = ProjectorExporter.MaxPageCm;
        var render = Localized(options);
        Drawing drawing;
        while (true)
        {
            drawing = options.NestedSizes is { Count: > 0 } sizes
                ? Core.Export.NestedSizes.Render(sizes, render)
                : PatternRenderer.Render(project, render);
            if (drawing.Bounds.Height <= maxCm - 12 || render.PackWidth >= maxCm - 4 || render.UseLayoutPositions) break;
            render.PackWidth = Math.Min(maxCm - 4, render.PackWidth * 1.4);
        }
        var content = drawing.Bounds;
        // the test square has its own place under the pattern
        drawing.Items.AddRange(TestSquare(options).Items.Select(i => PageGrid.Move(i, new Vec2(content.X, content.Bottom + PieceGap))));
        var all = drawing.ComputeBounds().Inflate(2);
        for (var x = all.X; x < all.Right - 0.01; x += maxCm)
        for (var y = all.Y; y < all.Bottom - 0.01; y += maxCm)
        {
            var area = new Rect(x, y, Math.Min(maxCm, all.Right - x), Math.Min(maxCm, all.Bottom - y));
            DrawDrawing(doc.AddPage(area.Width * PtPerCm, area.Height * PtPerCm), drawing, area);
        }
    }

    /// <summary>A 5 × 5 cm square to check with a ruler that the printer did not scale the pages.</summary>
    private static Drawing TestSquare(PrintOptions options)
    {
        var d = new Drawing();
        d.Line([new(0, 0), new(5, 0), new(5, 5), new(0, 5)], true, "#000000", 0.3);
        d.Text(new Vec2(2.5, 2.4), "5 cm × 5 cm", 0.35, "#000000", TextAnchor.Middle);
        d.Text(new Vec2(2.5, 3.1), options.Language == "pl" ? "Sprawdź skalę 100%" : "Check 100% scale", 0.3, "#5A6270", TextAnchor.Middle);
        return d;
    }

    private static (double X, double Y) ToPt(Rect pageArea, Vec2 cm) =>
        ((cm.X - pageArea.X) * PtPerCm, (pageArea.Bottom - cm.Y) * PtPerCm);

    private static void DrawCover(PdfDocument doc, EvaluatedProject project, PrintLayout layout, PrintOptions options, bool pl)
    {
        var (pwCm, phCm) = PaperCm(options.Paper, options.Landscape);
        var (w, h) = (pwCm * PtPerCm, phCm * PtPerCm);
        var m = Math.Max(1.2, options.Margin) * PtPerCm;
        var page = doc.AddPage(w, h);
        var y = h - m - 16;

        void NextPage()
        {
            page = doc.AddPage(w, h);
            y = h - m - 10;
        }

        void Line(string text, double size, string color, double x = 0, double width = 0)
        {
            var lines = BookletExporter.Wrap(text, size, width > 0 ? width : w - 2 * m - x);
            foreach (var l in lines)
            {
                if (y < m) NextPage();
                page.Text(m + x, y, size, l, color);
                y -= size * 1.35;
            }
        }

        void Heading(string text)
        {
            y -= 8;
            if (y < m + 40) NextPage();
            page.Text(m, y, 12, text, "#111827");
            y -= 16;
        }

        Line(project.Source.Name, 20, "#1F2937");
        y -= 2;
        if (!string.IsNullOrWhiteSpace(project.Source.Summary)) Line(project.Source.Summary, 10, "#4B5563");
        var count = layout.Tiles.Count;
        Line((pl ? $"Arkusze do wydruku: {count}. " : $"Sheets to print: {count}. ")
             + (pl ? "Drukuj w skali 100% (bez dopasowywania do strony) i zmierz kwadrat 5 × 5 cm."
                   : "Print at 100% (no fit to page) and measure the 5 × 5 cm square."), 10, "#111827");
        var own = options.ProfileName is null or "" or "Default" or "Domyślne";
        if (!own || options.NestedSizes == null)
            Line(own ? (pl ? "Wymiary: domyślne" : "Measurements: default") : (pl ? "Rozmiar / osoba: " : "Size / person: ") + options.ProfileName, 10, "#4B5563");

        var used = PatternCheck.UsedMeasurements(project.Source).ToHashSet();
        var measurements = project.Source.Measurements.Where(x => used.Count == 0 || used.Contains(x.Name)).Select(x =>
            $"{(string.IsNullOrWhiteSpace(x.Description) ? x.Name : x.Description)}: {BookletExporter.Number(project.Values.GetValueOrDefault(x.Name, x.Value), pl)} cm").ToList();
        if (measurements.Count > 0 && options.NestedSizes == null)
        {
            Heading(pl ? "Wymiary użyte do wydruku" : "Measurements used");
            var half = (w - 2 * m) / 2;
            for (var i = 0; i < measurements.Count; i += 2)
            {
                if (y < m) NextPage();
                for (var c = 0; c < 2 && i + c < measurements.Count; c++)
                    page.Text(m + c * half, y, 9, Truncate(measurements[i + c], 9, half - 8), "#374151");
                y -= 12;
            }
        }

        var pieces = project.Pieces.Where(p => p.SeamLine.Count >= 3 && (options.Render.PieceIds == null || options.Render.PieceIds.Contains(p.Source.Id))).ToList();
        Heading(pl ? "Elementy i jak je wyciąć" : "Pieces and how to cut them");
        foreach (var p in pieces)
        {
            var material = project.Source.FindMaterial(p.Source.MaterialId)?.Name;
            if (y < m) NextPage();
            var name = Truncate(p.Source.Name, 9, 150);
            page.Text(m, y, 9, name, "#111827");
            Line(PatternRenderer.CutText(p.Source, pl) + (string.IsNullOrEmpty(material) ? "" : " — " + material), 9, "#374151", 158);
        }
        if (pieces.Any(p => p.Source.CutOnFold))
            Line(pl ? "Na złożeniu: krawędź z napisem NA ZŁOŻENIU połóż na zagięciu tkaniny i jej nie odcinaj."
                    : "On the fold: lay the edge marked PLACE ON FOLD on the fold of the fabric and do not cut along it.", 8, "#4B5563");

        // how to read the sheets
        if (y < m + 190) NextPage();
        Heading(pl ? "Zanim zaczniesz" : "Before you start");
        var step = 1;
        foreach (var text in HelpSheets.PrintSteps(pl)) Line($"{step++}. {text}", 9, "#111827");
        y -= 4;
        if (y < m + 150) NextPage();
        y -= HelpSheets.Legend(page, m, y, w - 2 * m, pl, 8.5, HelpSheets.Allowances(project, options.Render.PieceIds)) + 8;

        DrawMap();

        void DrawMap()
        {
            var (sw, sh) = (layout.SheetWidth, layout.SheetHeight);
            double Fit(double height) => Math.Min((w - 2 * m) / (layout.Columns * sw), height / (layout.Rows * sh));
            // the map goes under the lists when its sheets stay large enough to read, else on a page of its own
            if (Fit(y - m - 40) * sw < 34) NextPage();
            Heading((pl ? "Mapa sklejania arkuszy" : "Sheet assembly map") + $" ({layout.Rows}×{layout.Columns})");
            if (layout.Tiles.Count < layout.Rows * layout.Columns)
                Line(pl ? "Szare pola są puste i nie są drukowane – zostaw w ich miejscu przerwę."
                        : "Grey fields are empty and not printed – leave a gap in their place.", 8, "#4B5563");
            var scale = Math.Min(Fit(y - m), 3.2); // pt per cm
            var top = y + 4;
            var left = m + (w - 2 * m - layout.Columns * sw * scale) / 2;
            (double, double) P(Vec2 v) => (left + v.X * scale, top - v.Y * scale);
            var printed = layout.Tiles.ToDictionary(t => (t.Row, t.Column));
            for (var r = 0; r < layout.Rows; r++)
            for (var c = 0; c < layout.Columns; c++)
            {
                var (x, yy) = P(new Vec2(c * sw, (r + 1) * sh));
                if (!printed.ContainsKey((r, c))) page.FillColor("#E5E7EB").Rect(x, yy, sw * scale, sh * scale).Fill();
                page.StrokeColor("#9AA3AE").LineWidth(0.5).Rect(x, yy, sw * scale, sh * scale).Stroke();
            }
            foreach (var item in layout.Drawing.Items.OfType<PolylinePrimitive>().Where(i => i.Closed))
            {
                page.StrokeColor("#1F2937").LineWidth(0.6);
                for (var i = 0; i < item.Points.Count; i++)
                {
                    var (x, yy) = P(item.Points[i]);
                    if (i == 0) page.MoveTo(x, yy);
                    else page.LineTo(x, yy);
                }
                page.ClosePath().Stroke();
            }
            // piece names, at their places on the map
            var names = pieces.Select(p => p.Source.Name).ToHashSet();
            foreach (var t in layout.Drawing.Items.OfType<TextPrimitive>().Where(t => names.Contains(t.Text) || names.Any(n => t.Text.StartsWith(n + " · "))))
            {
                var (x, yy) = P(t.At);
                page.Text(x, yy, 6, t.Text.Split(" · ")[0], "#1F2937", TextAnchor.Middle, -t.Rotation);
            }
            foreach (var t in layout.Tiles)
            {
                var (x, yy) = P(new Vec2(t.Area.X, t.Area.Y));
                page.Text(x + 2, yy - 9, 8, t.Id, "#4F46E5");
            }
        }
    }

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

    private static string Truncate(string s, double size, double width)
    {
        if (PdfText.MeasureWidth(s, size) <= width) return s;
        while (s.Length > 1 && PdfText.MeasureWidth(s + "…", size) > width) s = s[..^1];
        return s + "…";
    }

    public static void Save(EvaluatedProject project, string path, PrintOptions? options = null) =>
        Export(project, options).Save(path);
}
