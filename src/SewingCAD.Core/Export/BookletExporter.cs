using System.Globalization;
using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Export;

public sealed class BookletOptions
{
    public string Language { get; set; } = "en";
    public string? ProfileName { get; set; }
    /// <summary>Render 3D illustrations (slow-ish; off in quick tests).</summary>
    public bool Illustrations { get; set; } = true;
}

/// <summary>
/// Sewing booklet (A4 PDF): cover with 3D renders, shopping list, cutting plan, description and every instruction step
/// illustrated with its 3D step view.
/// </summary>
public static partial class BookletExporter
{
    private const double W = 595.28, H = 841.89, M = 48; // A4 in points, margin
    private const double Body = 10.5;

    public static PdfDocument Export(EvaluatedProject ev, BookletOptions? options = null)
    {
        options ??= new BookletOptions();
        var pl = options.Language == "pl";
        string T(string en, string plText) => pl ? plText : en;
        var project = ev.Source;
        var doc = new PdfDocument { Title = project.Name };
        var w = new Writer(doc);

        // ---------------------------------------------------------------- cover
        w.NewPage();
        w.Page.Text(M, H - M - 20, 24, project.Name, "#1F2430");
        var sub = string.Join(" · ", new[] { project.Category, Difficulty(project.Difficulty, pl), options.ProfileName }
            .Where(s => !string.IsNullOrEmpty(s)));
        w.Page.Text(M, H - M - 40, 11, sub, "#6B7280");
        w.Y = H - M - 60;
        if (!string.IsNullOrEmpty(project.Summary)) w.Paragraph(project.Summary, 11, "#374151");
        if (options.Illustrations)
        {
            var imgW = (W - 2 * M - 12) / 2;
            var imgH = imgW * 1.25;
            var top = w.Y - 8;
            var front = GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 520, Height = 650, Angle = 20 });
            var back = GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 520, Height = 650, Angle = 200 });
            w.Page.Image(PdfImage.FromRaster(front), M, top - imgH, imgW, imgH);
            w.Page.Image(PdfImage.FromRaster(back), M + imgW + 12, top - imgH, imgW, imgH);
            w.Y = top - imgH - 18;
        }

        // shopping list
        var bom = BillOfMaterials.Compute(ev);
        w.Heading(T("What you need", "Potrzebne materiały"), 14);
        foreach (var (m, area, length) in bom.Fabrics)
        {
            var gsm = m.Gsm is { } g ? $", {g:0} g/m²" : "";
            w.Swatch(m.Color, $"{m.Name} ({m.Fabric}{gsm}) — {length / 100:0.0#} m × {m.Width:0} cm  ({area:0.00} m²)");
        }
        foreach (var n in bom.Notions)
            w.Swatch(n.Color, $"{n.Quantity} × {n.Name} ({n.Type}, {n.Finish}, {n.Size:0.#} cm)");
        if (bom.ThreadColors.Count > 0)
            w.Swatches(bom.ThreadColors, T("Threads", "Nici"));

        // measurements
        w.Heading(T("Measurements", "Wymiary"), 14);
        var measurements = project.Measurements.Select(m =>
            $"{(string.IsNullOrEmpty(m.Description) ? m.Name : m.Description)}: {ev.Values.GetValueOrDefault(m.Name, m.Value):0.#} cm").ToList();
        w.Columns(measurements, 2);

        // ---------------------------------------------------------------- cutting plan
        var layouts = CuttingLayout.Compute(ev);
        if (layouts.Count > 0)
        {
            w.NewPage();
            w.Heading(T("Cutting plan", "Plan krojenia"), 16);
            w.Paragraph(T("Suggested placement of all pieces on the fabric (right side up, grain parallel to the selvedge). Pieces cut on the fold are shown opened up.",
                "Proponowane ułożenie wszystkich elementów na tkaninie (prawą stroną do góry, nitka prosta równolegle do brzegu). Elementy krojone na złożeniu pokazano rozłożone."), Body, "#4B5563");
            foreach (var layout in layouts) w.Layout(layout, pl);
        }

        // ---------------------------------------------------------------- description
        if (!string.IsNullOrWhiteSpace(project.Description))
        {
            w.NewPage();
            w.Markdown(project.Description);
        }

        // ---------------------------------------------------------------- steps
        if (project.Instructions.Count > 0)
        {
            w.NewPage();
            w.Heading(T("Sewing instructions", "Instrukcja szycia"), 18);
            for (var i = 0; i < project.Instructions.Count; i++)
            {
                var step = project.Instructions[i];
                var imgW = 170.0;
                var imgH = imgW * 1.25;
                var textX = options.Illustrations ? M + imgW + 16 : M;
                var lines = MarkdownLines(step.Body);
                var textH = Writer.MeasureLines(lines, W - M - textX) + 26;
                var blockH = Math.Max(options.Illustrations ? imgH : 0, textH) + 18;
                if (w.Y - blockH < M && w.Y < H - M - 60) w.NewPage();
                var top = w.Y;
                w.Page.Text(M, top - 14, 13, $"{i + 1}. {step.Title}", "#1F2430");
                top -= 24;
                if (options.Illustrations)
                {
                    var img = GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 340, Height = 425, Angle = 20, Step = i });
                    w.Page.Image(PdfImage.FromRaster(img), M, top - imgH, imgW, imgH);
                    w.Page.StrokeColor("#E5E7EB").LineWidth(0.6).Rect(M, top - imgH, imgW, imgH).Stroke();
                }
                w.Y = top;
                w.DrawLines(lines, textX, W - M - textX);
                w.Y = Math.Min(w.Y, top - (options.Illustrations ? imgH : 0)) - 18;
            }
        }
        w.Footers(project.Name);
        return doc;
    }

    public static void Save(EvaluatedProject project, string path, BookletOptions? options = null) =>
        Export(project, options).Save(path);

    private static string Difficulty(int d, bool pl) =>
        (pl ? "trudność " : "difficulty ") + new string('●', Math.Clamp(d, 0, 5)).Replace('●', '*') + $" ({d}/5)";

    // ------------------------------------------------------------------ markdown → styled lines

    internal sealed record Line(string Text, double Size, string Color, double Indent, double SpaceBefore, string? Bullet = null);

    [GeneratedRegex(@"\*\*|__|`|(?<!\w)_(?!\w)|(?<!\*)\*(?!\*)")]
    private static partial Regex InlineMarks();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Links();

    [GeneratedRegex(@"^(\d+)\.\s+(.*)$")]
    private static partial Regex Numbered();

    private static string Inline(string s) => InlineMarks().Replace(Links().Replace(s, "$1"), "");

    internal static List<Line> MarkdownLines(string markdown)
    {
        var result = new List<Line>();
        var paragraph = new List<string>();
        void Flush()
        {
            if (paragraph.Count == 0) return;
            result.Add(new Line(Inline(string.Join(' ', paragraph)), Body, "#1F2937", 0, 4));
            paragraph.Clear();
        }
        foreach (var raw in (markdown ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { Flush(); continue; }
            if (line.StartsWith('#'))
            {
                Flush();
                var level = line.TakeWhile(c => c == '#').Count();
                result.Add(new Line(Inline(line[level..].Trim()), level <= 1 ? 16 : level == 2 ? 13 : 11.5, "#111827", 0, level <= 2 ? 10 : 6));
            }
            else if (line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("+ "))
            {
                Flush();
                result.Add(new Line(Inline(line[2..]), Body, "#1F2937", 14, 2, "•"));
            }
            else if (Numbered().Match(line) is { Success: true } m)
            {
                Flush();
                result.Add(new Line(Inline(m.Groups[2].Value), Body, "#1F2937", 14, 2, m.Groups[1].Value + "."));
            }
            else if (line.StartsWith('>'))
            {
                Flush();
                result.Add(new Line(Inline(line.TrimStart('>').Trim()), Body, "#4B5563", 10, 4, "|"));
            }
            else if (line.StartsWith('|'))
            {
                Flush();
                if (line.Replace("|", "").Replace("-", "").Replace(":", "").Trim().Length == 0) continue;
                var cells = line.Trim('|').Split('|').Select(c => Inline(c.Trim()));
                result.Add(new Line(string.Join("   ·   ", cells), Body, "#1F2937", 6, 2));
            }
            else paragraph.Add(line);
        }
        Flush();
        return result;
    }

    // ------------------------------------------------------------------ page writer

    private sealed class Writer(PdfDocument doc)
    {
        public PdfPage Page { get; private set; } = null!;
        public double Y { get; set; }

        public void NewPage()
        {
            Page = doc.AddPage(W, H);
            Y = H - M;
        }

        private void Ensure(double height)
        {
            if (Y - height < M) NewPage();
        }

        public void Heading(string text, double size)
        {
            Ensure(size + 30);
            Y -= size + 8;
            Page.Text(M, Y, size, text, "#1F2430");
            Y -= 8;
        }

        public void Paragraph(string text, double size, string color)
        {
            foreach (var l in Wrap(text, size, W - 2 * M))
            {
                Ensure(size * 1.4);
                Y -= size * 1.4;
                Page.Text(M, Y, size, l, color);
            }
            Y -= 4;
        }

        public void Swatch(string color, string text)
        {
            foreach (var (l, i) in Wrap(text, Body, W - 2 * M - 22).Select((l, i) => (l, i)))
            {
                Ensure(16);
                Y -= 15;
                if (i == 0)
                    Page.FillColor(ColorOr(color)).StrokeColor("#9CA3AF").LineWidth(0.5).Rect(M, Y - 2, 12, 10).FillStroke();
                Page.Text(M + 20, Y, Body, l, "#1F2937");
            }
        }

        public void Swatches(IReadOnlyList<string> colors, string label)
        {
            Ensure(18);
            Y -= 15;
            Page.Text(M + 20, Y, Body, label + ":", "#1F2937");
            var x = M + 20 + PdfText.MeasureWidth(label + ":", Body) + 8;
            foreach (var c in colors)
            {
                Page.FillColor(ColorOr(c)).StrokeColor("#9CA3AF").LineWidth(0.5).Circle(x + 5, Y + 3, 5).FillStroke();
                x += 14;
            }
        }

        public void Columns(IReadOnlyList<string> items, int columns)
        {
            var colW = (W - 2 * M) / columns;
            for (var i = 0; i < items.Count; i += columns)
            {
                Ensure(14);
                Y -= 13;
                for (var c = 0; c < columns && i + c < items.Count; c++)
                    Page.Text(M + c * colW, Y, 9, Truncate(items[i + c], 9, colW - 8), "#374151");
            }
        }

        public void Layout(MaterialLayout layout, bool pl)
        {
            var maxW = W - 2 * M;
            var scale = Math.Min(maxW / layout.FabricWidth, 2.2); // pt per cm
            var h = layout.Length * scale;
            Ensure(Math.Min(h, H - 2 * M - 60) + 40);
            Y -= 22;
            Page.Text(M, Y, 11.5, $"{layout.Material.Name} — {layout.BuyLength / 100:0.0#} m × {layout.FabricWidth:0} cm", "#1F2430");
            Y -= 8;
            // split very long layouts over pages
            var startCm = 0.0;
            while (startCm < layout.Length - 0.01)
            {
                var availPt = Y - M;
                if (availPt < 80) { NewPage(); availPt = Y - M; }
                var spanCm = Math.Min(layout.Length - startCm, availPt / scale);
                var top = Y;
                Page.Save();
                Page.Rect(M, top - spanCm * scale, layout.FabricWidth * scale, spanCm * scale).Clip();
                Page.FillColor(ColorUtil.Mix(ColorOr(layout.Material.Color), "#FFFFFF", 0.75)).Rect(M, top - spanCm * scale, layout.FabricWidth * scale, spanCm * scale).Fill();
                foreach (var piece in layout.Pieces)
                {
                    foreach (var outline in piece.Outlines())
                    {
                        for (var k = 0; k < outline.Count; k++)
                        {
                            var p = outline[k];
                            var x = M + p.X * scale;
                            var y = top - (p.Y - startCm) * scale;
                            if (k == 0) Page.MoveTo(x, y); else Page.LineTo(x, y);
                        }
                        Page.ClosePath();
                        Page.FillColor("#FFFFFF").StrokeColor("#374151").LineWidth(0.6).FillStroke();
                    }
                    var c = piece.Box;
                    var label = piece.Piece.Source.Name + (piece.Mirrored ? (pl ? " (lustro)" : " (mirror)") : "");
                    Page.Text(M + (c.X + c.Width / 2) * scale, top - (c.Y + c.Height / 2 - startCm) * scale, 7, label, "#111827", TextAnchor.Middle);
                }
                Page.Restore();
                Page.StrokeColor("#6B7280").LineWidth(0.8).Rect(M, top - spanCm * scale, layout.FabricWidth * scale, spanCm * scale).Stroke();
                Y = top - spanCm * scale - 6;
                startCm += spanCm;
                if (startCm < layout.Length - 0.01) NewPage();
            }
        }

        public void Markdown(string markdown)
        {
            DrawLines(MarkdownLines(markdown), M, W - 2 * M);
        }

        public static double MeasureLines(List<Line> lines, double width) =>
            lines.Sum(l => l.SpaceBefore + Wrap(l.Text, l.Size, width - l.Indent).Count * l.Size * 1.4);

        public void DrawLines(List<Line> lines, double x, double width)
        {
            foreach (var l in lines)
            {
                Y -= l.SpaceBefore;
                var first = true;
                foreach (var text in Wrap(l.Text, l.Size, width - l.Indent))
                {
                    if (Y - l.Size * 1.4 < M) NewPage();
                    Y -= l.Size * 1.4;
                    if (first && l.Bullet != null) Page.Text(x + l.Indent - 11, Y, l.Size, l.Bullet, "#4F46E5");
                    Page.Text(x + l.Indent, Y, l.Size, text, l.Color);
                    first = false;
                }
            }
        }

        public void Footers(string title)
        {
            for (var i = 0; i < doc.Pages.Count; i++)
            {
                var p = doc.Pages[i];
                p.Text(M, 24, 8, title + " — SewingCAD", "#9CA3AF");
                p.Text(W - M, 24, 8, $"{i + 1} / {doc.Pages.Count}", "#9CA3AF", TextAnchor.End);
            }
        }

        private static string ColorOr(string? c) => ColorUtil.IsValid(c) ? ColorUtil.Normalize(c!) : "#CCCCCC";

        private static string Truncate(string s, double size, double width)
        {
            if (PdfText.MeasureWidth(s, size) <= width) return s;
            while (s.Length > 1 && PdfText.MeasureWidth(s + "…", size) > width) s = s[..^1];
            return s + "…";
        }

        public static List<string> Wrap(string text, double size, double width)
        {
            var lines = new List<string>();
            var current = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (PdfText.MeasureWidth(candidate, size) <= width || current.Length == 0) current = candidate;
                else
                {
                    lines.Add(current);
                    current = word;
                }
            }
            if (current.Length > 0 || lines.Count == 0) lines.Add(current);
            return lines;
        }
    }
}
