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
    public CancellationToken Cancel { get; set; }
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
        w.Page.Text(M, H - M - 20, 24, Times(project.Name), "#1F2430");
        var sub = string.Join(" · ", new[] { project.Category, Difficulty(project.Difficulty, pl), options.ProfileName }
            .Where(s => !string.IsNullOrEmpty(s)));
        w.Page.Text(M, H - M - 40, 11, sub, "#6B7280");
        w.Y = H - M - 60;
        if (!string.IsNullOrEmpty(project.Summary)) w.Paragraph(Times(project.Summary), 11, "#374151");
        var bom = BillOfMaterials.Compute(ev);
        // only the measurements the pattern is made from
        var used = PatternCheck.UsedMeasurements(project).ToHashSet();
        var measurements = project.Measurements.Where(m => used.Count == 0 || used.Contains(m.Name)).Select(m =>
            $"{(string.IsNullOrEmpty(m.Description) ? m.Name : m.Description)}: {Number(ev.Values.GetValueOrDefault(m.Name, m.Value), pl)} cm").ToList();
        var fit = FitReport.Measure(ev, options.ProfileName ?? "", options.Language);
        if (options.Illustrations)
        {
            // the pictures give way, within reason, to what has to be read with them
            var lists = 34 + 16 * (bom.Fabrics.Count + bom.Notions.Count + bom.Stabilisers.Count + 1) + 34 + 13 * ((measurements.Count + 1) / 2) + (fit.Rows.Count > 0 ? 62 + 14 * fit.Rows.Count : 0);
            const double ratio = 1.25;
            var full = (W - 2 * M - 12) / 2;
            var imgW = Math.Clamp((w.Y - 26 - M - lists) / ratio, full * 0.62, full);
            var imgH = imgW * ratio;
            var top = w.Y - 8;
            var front = GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 520, Height = 650, Angle = 20, Cancel = options.Cancel });
            var back = GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 520, Height = 650, Angle = 200, Cancel = options.Cancel });
            var x = (W - 2 * imgW - 12) / 2;
            w.Page.Image(PdfImage.FromRaster(front), x, top - imgH, imgW, imgH);
            w.Page.Image(PdfImage.FromRaster(back), x + imgW + 12, top - imgH, imgW, imgH);
            w.Y = top - imgH - 18;
        }

        // shopping list
        w.Heading(T("What you need", "Potrzebne materiały"), 14);
        foreach (var (m, area, length) in bom.Fabrics)
        {
            var shrink = m.Shrinkage > 0 ? T($", incl. {Number(m.Shrinkage, pl, "0.#")}% for shrinkage", $", w tym {Number(m.Shrinkage, pl, "0.#")}% na skurcz") : "";
            w.Swatch(m.Color, $"{FabricText(m, pl)} — {Number(length / 100, pl, "0.0#")} m × {m.Width:0} cm  ({Number(area, pl, "0.00")} m²{shrink})");
        }
        foreach (var n in bom.Notions)
            w.Swatch(n.Color, NotionText(n.Type, n.Name, n.Finish, n.Size, n.Quantity, pl, (n.Width, n.Length)));
        foreach (var (kind, width, height, quantity) in bom.Stabilisers)
            w.Swatch("#FFFFFF", $"{quantity} × {(kind == BillOfMaterials.TearAway ? T("tear-away embroidery stabiliser", "flizelina do haftu, zrywalna") : T("water-soluble embroidery stabiliser or film", "flizelina lub folia do haftu, rozpuszczalna"))}, {width:0} × {height:0} cm");
        if (bom.ThreadColors.Count > 0)
            w.Swatches(bom.ThreadColors, T("Threads", "Nici"));

        // measurements
        w.Heading(T("Measurements", "Wymiary"), 14);
        w.Columns(measurements, 2);
        if (fit.Rows.Count > 0)
        {
            w.Ensure(60 + 13 * fit.Rows.Count);
            w.Heading(T("Fit", "Dopasowanie"), 14);
            w.Fit(fit.Rows, pl);
        }

        // ---------------------------------------------------------------- before you start
        w.Section(0.5);
        w.BeforeYouStart(ev, pl);
        var terms = HelpSheets.Glossary(project, options.Language);
        if (terms.Count > 0) w.Glossary(terms, pl);

        // ---------------------------------------------------------------- cutting plan
        var layouts = CuttingLayout.Compute(ev);
        var planPage = 0;
        if (layouts.Count > 0)
        {
            w.Section(0.5);
            w.Heading(T("Cutting plan", "Plan krojenia"), 16);
            planPage = doc.Pages.Count;
            w.Paragraph(T("Suggested placement of all pieces on the fabric, grain parallel to the selvedge. Where the fabric is drawn in one layer (right side up), pieces cut on the fold are shown opened up.",
                "Proponowane ułożenie wszystkich elementów na tkaninie, nitka prosta równolegle do brzegu. Przy pojedynczej warstwie (prawą stroną do góry) elementy krojone na złożeniu pokazano rozłożone."), Body, "#4B5563");
            foreach (var layout in layouts) w.Layout(layout, pl);
        }

        // ---------------------------------------------------------------- description
        if (!string.IsNullOrWhiteSpace(project.Description))
        {
            w.Section(0.3);
            w.DrawLines(FabricTable.ForProfile(MarkdownLines(ForPaper(project)), project, layouts, options.ProfileName, pl), M, W - 2 * M);
        }

        // ---------------------------------------------------------------- steps
        if (project.Instructions.Count > 0)
        {
            // the space left on the page when a step is started: the part's heading goes with the first step
            const double heading = 50;
            for (var i = 0; i < project.Instructions.Count; i++)
            {
                var step = project.Instructions[i];
                var lines = MarkdownLines(step.Body);
                // the cutting plan has its own page: the step names the page instead of drawing the plan again
                var shown = step.Figures.Where(f => f.Kind != FigureKinds.Cutting || layouts.Count == 0).ToList();
                if (shown.Count < step.Figures.Count)
                    lines.Add(new Line(T($"Layout of the pieces on the fabric: cutting plan, page {planPage}.", $"Układ elementów na tkaninie: plan krojenia, strona {planPage}."), Body, "#4B5563", 10, 6, "|"));
                if (step.Figures.Count == 0 && PartsOf(project, step) is { } parts) shown.Add(parts);
                List<FigBlock> Figures(double height) => shown.Select((f, k) => FigureBlock(ev, f, $"{T("Fig.", "Rys.")} {i + 1}.{k + 1}", options.Language, height, step.Figures.Count == 0)).OfType<FigBlock>().ToList();
                var figures = Figures(8.5);
                var textX = M;
                PdfImage? view = null;
                double imgW = 170, imgH = 170 * 1.25;
                if (step.Figures.Count == 0 && figures.Count == 0 && options.Illustrations)
                {
                    // no drawings: fall back to the 3D view of the step next to the text
                    textX = M + imgW + 16;
                    view = PdfImage.FromRaster(GarmentRenderer.Render(project, new GarmentRenderOptions { Width = 340, Height = 425, Angle = 20, Step = i, Cancel = options.Cancel }));
                }
                var textHeight = Math.Max(Writer.MeasureLines(lines, W - M - textX), view == null ? 0 : imgH) + 36;
                var rows = Writer.Rows(figures);
                var left = w.Y - M - (i == 0 ? heading : 0);
                var here = Writer.StartsHere(left, textHeight, rows);
                // smaller drawings, with texts of the usual size, rather than an empty half of the page
                if (!here && left > 200 && new[] { 7.0, 6, 5 }.Select(h => Writer.Rows(Figures(h))).FirstOrDefault(r => r.Count > 0 && Writer.FitsWhole(left, textHeight, r)) is { } compact)
                {
                    rows = compact;
                    here = true;
                }
                if (!here) w.NewPage();
                else if (i == 0) w.Y -= 18;
                if (i == 0) w.Heading(T("Sewing instructions", "Instrukcja szycia"), 18);
                w.StepTitle(i + 1, step.Title, w.Y);
                w.Y -= 30;
                var top = w.Y;
                if (view != null)
                {
                    w.Page.Image(view, M, top - imgH, imgW, imgH);
                    w.Page.StrokeColor("#E5E7EB").LineWidth(0.6).Rect(M, top - imgH, imgW, imgH).Stroke();
                }
                w.DrawLines(lines, textX, W - M - textX);
                if (view != null) w.Y = Math.Min(w.Y, top - imgH);
                w.Y -= 6;
                w.Figures(rows);
                w.Y -= 14;
            }
        }
        w.Footers(project.Name);
        return doc;
    }

    /// <summary>A figure ready to be placed on a page (sizes in points).</summary>
    private sealed record FigBlock(Drawing? Drawing, PdfImage? Image, double Width, double Height, string Label, string Caption);

    private const double PtPerCm = 72 / 2.54;

    /// <summary>
    /// The picture of a step without figures that sews no seam but works on some of the pieces (sewing on notions, a loose
    /// patch): these pieces laid flat. On the mannequin they would be a garment with holes, or no garment at all.
    /// </summary>
    private static StepFigure? PartsOf(Project project, InstructionStep step)
    {
        var pieces = step.Pieces.Where(id => project.FindPiece(id) != null).Distinct().ToList();
        if (pieces.Count == 0 || step.Seams.Count > 0 || step.Poses.Count > 0 || pieces.Count == project.Pieces.Count) return null;
        return new StepFigure { Kind = FigureKinds.Diagram, Caption = string.Join(", ", pieces.Select(id => project.FindPiece(id)!.Name)), Pieces = [.. pieces.Select(id => new FigurePiece { PieceId = id })] };
    }

    private static FigBlock? FigureBlock(EvaluatedProject ev, StepFigure f, string label, string language, double heightCm, bool notions = false)
    {
        var maxW = W - 2 * M;
        const double maxH = 250;
        if (f.Kind == FigureKinds.Image)
        {
            var img = ev.Source.FindImage(f.ImageId);
            var pdf = img == null ? null : PdfImage.FromProjectImage(img);
            if (pdf == null) return null;
            var iw = Math.Min(maxW, pdf.Width * 0.6);
            var ih = iw * pdf.Height / pdf.Width;
            if (ih > maxH)
            {
                ih = maxH;
                iw = ih * pdf.Width / pdf.Height;
            }
            return new FigBlock(null, pdf, iw, ih, label, Times(f.Caption));
        }
        var style = new FigureStyle { Language = language, PaperWidthCm = f.Kind == FigureKinds.Section ? 8 : Math.Min(14, heightCm * 1.7), MaxPaperHeightCm = heightCm, Notions = notions };
        var d = FigureRenderer.Render(ev, f, style);
        if (d.Bounds.Width <= 0 || d.Bounds.Height <= 0) return null;
        var w = d.Bounds.Width * d.PaperScale * PtPerCm;
        var h = d.Bounds.Height * d.PaperScale * PtPerCm;
        var k = Math.Min(1, Math.Min(maxW / w, maxH / h));
        return new FigBlock(d, null, w * k, h * k, label, string.IsNullOrWhiteSpace(f.Caption) ? FigureRenderer.DefaultCaption(ev, f, style) : Times(f.Caption));
    }

    /// <summary>Draws a vector figure into the box (x, top-down y in PDF points).</summary>
    private static void DrawFigure(PdfPage page, Drawing d, double x, double top, double w, double h)
    {
        var s = Math.Min(w / d.Bounds.Width, h / d.Bounds.Height); // pt per drawing cm
        var ox = x + (w - d.Bounds.Width * s) / 2;
        var k = s / (d.PaperScale * PtPerCm); // printed size relative to design size
        (double, double) P(Vec2 v) => (ox + (v.X - d.Bounds.X) * s, top - (v.Y - d.Bounds.Y) * s);
        foreach (var item in d.Items)
        {
            switch (item)
            {
                case PolylinePrimitive pl when pl.Points.Count > 1:
                {
                    page.StrokeColor(pl.Color).LineWidth(Math.Max(0.15, pl.WidthMm / 10 * PtPerCm * k))
                        .Dash(pl.DashMm?.Select(v => v / 10 * PtPerCm * k).ToArray());
                    var (x0, y0) = P(pl.Points[0]);
                    page.MoveTo(x0, y0);
                    for (var i = 1; i < pl.Points.Count; i++)
                    {
                        var (px, py) = P(pl.Points[i]);
                        page.LineTo(px, py);
                    }
                    if (pl.Closed) page.ClosePath();
                    if (pl.Fill != null) page.FillColor(pl.Fill).FillStroke();
                    else page.Stroke();
                    break;
                }
                case CirclePrimitive c:
                {
                    var (cx, cy) = P(c.Center);
                    page.StrokeColor(c.Color).LineWidth(Math.Max(0.15, c.WidthMm / 10 * PtPerCm * k)).Dash(null).Circle(cx, cy, c.Radius * s);
                    if (c.Fill != null) page.FillColor(c.Fill).FillStroke();
                    else page.Stroke();
                    break;
                }
                case TextPrimitive t:
                {
                    var (tx, ty) = P(t.At);
                    page.Text(tx, ty, Math.Max(4, t.Size * s), t.Text, t.Color, t.Anchor, -t.Rotation);
                    break;
                }
            }
        }
        page.Dash(null);
    }

    public static void Save(EvaluatedProject project, string path, BookletOptions? options = null) =>
        Export(project, options).Save(path);

    private static string Difficulty(int d, bool pl) =>
        pl ? $"trudność {Math.Clamp(d, 0, 5)} z 5" : $"difficulty {Math.Clamp(d, 0, 5)} of 5";

    internal static string Number(double value, bool pl, string format = "0.#")
    {
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        if (text.StartsWith('-') && text.All(c => c is '-' or '0' or '.')) text = text[1..];
        return pl ? text.Replace('.', ',') : text;
    }

    /// <summary>
    /// "7 × guzik kieszeni, masa perłowa, 1,1 cm": how many, what, made of what and how big. The type is added only when the name
    /// does not say it, the material not when it goes without saying.
    /// </summary>
    internal static string NotionText(string type, string name, string finish, double size, int quantity, bool pl, (double Width, double? Length)? cut = null)
    {
        bool Says(params string[] stems) => stems.Any(s => name.Split(' ').Any(w => w.StartsWith(s, StringComparison.OrdinalIgnoreCase)));
        name = Times(name.Trim());
        var word = Word(type, pl);
        var parts = new List<string>();
        // names are written like a list entry, "Guziki listwy"; abbreviations ("YKK") stay as they are
        if (name.Length > 1 && !char.IsUpper(name[1])) name = char.ToLowerInvariant(name[0]) + name[1..];
        // one added in the editor is called by its type, in English
        if (name.Length == 0 || name == type) name = word;
        else if (!Says(type, word[..Math.Min(4, word.Length)]) && !(NameStems.TryGetValue(type, out var stems) && Says(stems))) parts.Add(word);
        var textile = type is AccessoryTypes.Ribbon or AccessoryTypes.Fringe or AccessoryTypes.Lace or AccessoryTypes.Drawstring or AccessoryTypes.Label or AccessoryTypes.Elastic;
        if (!(textile && finish == "fabric") && !Says(finish) && !(NameStems.TryGetValue(finish, out var made) && Says(made))) parts.Add(Word(finish, pl));
        parts.Add(cut is var (width, length) ? BillOfMaterials.SizeText(type, name, size, quantity, width, length, pl)
            : BillOfMaterials.SizeText(type == AccessoryTypes.Zipper ? type : "", name, size, quantity, size, null, pl));
        // a plural does not go with "7 ×" in Polish
        var plural = pl && quantity > 1 && PolishPlurals.Contains(name.Split(' ')[0]);
        return (plural ? $"{name} ({quantity} szt.), " : $"{quantity} × {name}, ") + string.Join(", ", parts);
    }

    /// <summary>
    /// "Oxford błękitny (130 g/m²)", "Podszewka (bawełna, 120 g/m²)": the type of a fabric is added only when its name does not
    /// say it. Interfacing says what it is, whatever fabric it is stored as.
    /// </summary>
    internal static string FabricText(Material m, bool pl)
    {
        var name = m.Name.ToLowerInvariant();
        var type = Word(m.Fabric, pl);
        bool Says(string stem) => WordStarts().Matches(name).Any(w => w.Value.StartsWith(stem, StringComparison.Ordinal));
        var said = Says(m.Fabric) || Says(type[..Math.Min(4, type.Length)]) || FabricStems.TryGetValue(m.Fabric, out var stems) && stems.Any(Says)
            || Says("flizelin") || Says("fizelin") || Says("interfac");
        var notes = new List<string>();
        if (!said) notes.Add(type);
        if (m.Gsm is { } gsm) notes.Add($"{gsm:0} g/m²");
        return m.Name + (notes.Count > 0 ? $" ({string.Join(", ", notes)})" : "");
    }

    [GeneratedRegex(@"[\p{L}]+")]
    private static partial Regex WordStarts();

    /// <summary>Other beginnings of words that name a fabric type, in either language.</summary>
    private static readonly Dictionary<string, string[]> FabricStems = new(StringComparer.Ordinal)
    {
        ["cotton"] = ["bawełn", "popelin", "batyst", "poplin"], ["linen"] = ["len", "lnian", "lnu"], ["wool"] = ["wełn", "woollen"], ["silk"] = ["jedwab"],
        ["jersey"] = ["dżers", "jersey"], ["fleece"] = ["polar", "dres", "sweatshirt"], ["leather"] = ["skór"], ["corduroy"] = ["sztruks"],
        ["canvas"] = ["płótn"], ["flannel"] = ["flanel"], ["satin"] = ["satyn", "atłas"], ["knit"] = ["dzianin", "ściągacz", "rib"], ["denim"] = ["dżins", "jeans"],
        ["interfacing"] = ["wkład"],
    };

    /// <summary>Beginnings of Polish words that name a type or a finish.</summary>
    private static readonly Dictionary<string, string[]> NameStems = new(StringComparer.Ordinal)
    {
        ["zipper"] = ["zam"], ["elastic"] = ["gum", "elastic"], ["ribbon"] = ["taśm", "wstążk", "paska", "pasek", "kokard", "gum", "elastic"], ["snap"] = ["nap", "zatrzask"], ["clip"] = ["zapin", "zapięc"],
        ["rivet"] = ["nit", "przelot", "oczk"], ["buckle"] = ["klamr", "sprzącz"], ["patch"] = ["naszyw", "łat"], ["label"] = ["metk", "wszyw"],
        ["metal"] = ["metal"], ["wood"] = ["drew"], ["horn"] = ["róg", "rog"], ["pearl"] = ["perł"], ["leather"] = ["skór"], ["plastic"] = ["plast"],
        ["fabric"] = ["materiał", "tkanin"],
    };

    private static readonly HashSet<string> PolishPlurals = ["guziki", "nity", "napy", "zatrzaski", "przelotki", "oczka", "klamry", "sprzączki", "zamki", "taśmy", "metki", "naszywki", "sznurki"];

    /// <summary>Polish names of fabric types, notion types and finishes (stored in English in the project).</summary>
    private static string Word(string english, bool pl) => pl && PolishWords.TryGetValue(english, out var word) ? word : english;

    private static readonly Dictionary<string, string> PolishWords = new(StringComparer.Ordinal)
    {
        ["cotton"] = "bawełna", ["linen"] = "len", ["wool"] = "wełna", ["silk"] = "jedwab", ["jersey"] = "dżersej",
        ["fleece"] = "polar", ["leather"] = "skóra", ["corduroy"] = "sztruks", ["canvas"] = "płótno żaglowe",
        ["flannel"] = "flanela", ["satin"] = "satyna", ["knit"] = "dzianina", ["interfacing"] = "flizelina", ["elastic"] = "guma",
        ["button"] = "guzik", ["zipper"] = "zamek błyskawiczny", ["ribbon"] = "taśma", ["patch"] = "naszywka",
        ["snap"] = "napa", ["clip"] = "zapięcie", ["fringe"] = "frędzle", ["rivet"] = "nit", ["buckle"] = "sprzączka",
        ["drawstring"] = "sznurek", ["lace"] = "koronka", ["label"] = "metka",
        ["plastic"] = "plastik", ["wood"] = "drewno", ["horn"] = "róg", ["pearl"] = "masa perłowa", ["fabric"] = "tkanina",
    };

    /// <summary>
    /// The description as it is printed: without the notes about formula names ("`ease` – …"), which only mean something
    /// in the app and would leak identifiers like "wydłużenieTyłu" into the booklet.
    /// </summary>
    internal static string ForPaper(Project project)
    {
        var names = project.Variables.Select(v => v.Name).Concat(project.Measurements.Select(m => m.Name)).ToHashSet(StringComparer.Ordinal);
        var lines = (project.Description ?? "").Replace("\r", "").Split('\n').ToList();
        // paragraphs and list items (with their continuation lines); a heading is a block of its own
        var blocks = new List<List<string>>();
        foreach (var line in lines)
        {
            var starts = blocks.Count == 0 || line.Trim().Length == 0 || blocks[^1][0].Trim().Length == 0 || line.StartsWith('#')
                || blocks[^1][0].StartsWith('#') || ItemStart().IsMatch(line);
            if (starts) blocks.Add([]);
            blocks[^1].Add(CodeInBrackets().Replace(line, ""));
        }
        // what still names a formula identifier cannot be read on paper
        bool Names(string text) => CodeSpan().Matches(text).Any(m => Identifier().Matches(m.Groups[1].Value).Any(i => names.Contains(i.Value)));
        var kept = blocks.Where(b => !Names(string.Join(' ', b))).SelectMany(b => b).ToList();
        // a heading left with nothing under it
        for (var i = kept.Count - 1; i >= 0; i--)
        {
            if (!kept[i].StartsWith('#')) continue;
            var next = kept.Skip(i + 1).FirstOrDefault(l => l.Trim().Length > 0);
            if (next == null || next.StartsWith('#')) kept.RemoveAt(i);
        }
        return string.Join('\n', kept);
    }

    [GeneratedRegex(@"^\s*(?:[-*+]|\d+\.|>)\s")]
    private static partial Regex ItemStart();

    [GeneratedRegex(@"`([^`]*)`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{Nd}_]*")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\s*\(`[^`]*`\)")]
    private static partial Regex CodeInBrackets();

    // ------------------------------------------------------------------ markdown → styled lines

    internal sealed record Line(string Text, double Size, string Color, double Indent, double SpaceBefore, string? Bullet = null)
    {
        /// <summary>Cells of a table row and the start of each column (points from the indent); null for normal text.</summary>
        public string[]? Cells { get; init; }
        public double[]? Columns { get; init; }
        /// <summary>Column of a table row that is marked (the size of this booklet); <see cref="FabricTable.WholeRow"/> marks the row.</summary>
        public int? Marked { get; init; }
    }

    /// <summary>The rows of a table; the first one is its heading.</summary>
    internal static List<Line> TableLines(IReadOnlyList<string[]> rows)
    {
        var columns = new double[rows.Max(r => r.Length) + 1]; // the last one is the end of the table
        for (var c = 1; c < columns.Length; c++)
            columns[c] = columns[c - 1] + 18 + rows.Max(r => c <= r.Length ? PdfText.MeasureWidth(r[c - 1], Body) : 0);
        return rows.Select((r, i) => new Line("", Body, i == 0 ? "#6B7280" : "#1F2937", 6, i == 0 ? 4 : 2) { Cells = r, Columns = columns }).ToList();
    }

    [GeneratedRegex(@"\*\*|__|`|(?<!\w)_(?!\w)|(?<!\*)\*(?!\*)")]
    private static partial Regex InlineMarks();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Links();

    [GeneratedRegex(@"^(\d+)\.\s+(.*)$")]
    private static partial Regex Numbered();

    private static string Inline(string s) => Times(InlineMarks().Replace(Links().Replace(s, "$1"), ""));

    [GeneratedRegex(@"(?<=\d) ?x ?(?=\d)")]
    private static partial Regex TypedTimes();

    /// <summary>"2 x 6 mm" as it is printed: "2 × 6 mm".</summary>
    private static string Times(string s) => TypedTimes().Replace(s, " × ");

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
        var rows = new List<string[]>();
        void FlushTable()
        {
            if (rows.Count == 0) return;
            result.AddRange(TableLines(rows));
            rows.Clear();
        }
        // the last line was a list item or a quote: an indented line continues it
        var open = false;
        foreach (var raw in (markdown ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith('|')) FlushTable();
            if (line.Length == 0) { Flush(); open = false; continue; }
            var item = line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("+ ") || line.StartsWith('>') || Numbered().IsMatch(line);
            if (open && (!item && char.IsWhiteSpace(raw[0]) && line[0] is not ('#' or '|') || line.StartsWith('>') && result[^1].Bullet == "|"))
            {
                result[^1] = result[^1] with { Text = result[^1].Text + " " + Inline(line.TrimStart('>').Trim()) };
                continue;
            }
            open = item;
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
                rows.Add(line.Trim('|').Split('|').Select(c => Inline(c.Trim())).ToArray());
            }
            else paragraph.Add(line);
        }
        Flush();
        FlushTable();
        return result;
    }

    internal static List<string> Wrap(string text, double size, double width)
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

        public void Ensure(double height)
        {
            if (Y - height < M) NewPage();
        }

        /// <summary>A new part of the booklet: on the same page when enough of it is left, else on a new one.</summary>
        public void Section(double needed)
        {
            if (Y - M < (H - 2 * M) * needed) NewPage();
            else Y -= 18;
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

        /// <summary>Body and garment side by side: place, body, garment, ease, verdict.</summary>
        public void Fit(IReadOnlyList<FitRow> rows, bool pl)
        {
            double[] right = [M + 165, M + 225, M + 268];
            void Line(string place, string[] numbers, string verdict, string color)
            {
                // a long note goes on under the verdict instead of being cut off
                var notes = Wrap(verdict, 9, W - 2 * M - 284).ToList();
                Ensure(14 + 11 * Math.Max(0, notes.Count - 1));
                Y -= 13;
                Page.Text(M, Y, 9, place, color);
                for (var i = 0; i < right.Length; i++) Page.Text(right[i] - PdfText.MeasureWidth(numbers[i], 9), Y, 9, numbers[i], color);
                for (var i = 0; i < notes.Count; i++)
                {
                    if (i > 0) Y -= 11;
                    Page.Text(M + 284, Y, 9, notes[i], color);
                }
            }
            Line("", pl ? ["ciało (cm)", "ubranie (cm)", "luz (cm)"] : ["body (cm)", "garment (cm)", "ease (cm)"], "", "#6B7280");
            string N(double? v) => v is { } x ? Number(Math.Round(x), pl) : "–";
            foreach (var r in rows)
            {
                // an opening is told by its stretched or unzipped girth
                var garment = r.IsOpening ? r.Opened : r.Garment;
                Line(r.Place, [N(r.Body), N(garment), r.IsOpening ? "" : N(r.Ease)], r.Label + (r.Note.Length > 0 ? $" ({r.Note})" : ""), r.IsProblem ? "#B91C1C" : "#374151");
            }
        }

        public void BeforeYouStart(EvaluatedProject ev, bool pl)
        {
            Heading(pl ? "Zanim zaczniesz" : "Before you start", 18);
            var n = 1;
            foreach (var step in HelpSheets.PrintSteps(pl)) Paragraph($"{n++}. {step}", Body, "#1F2937");
            // the test square at its true size
            const double side = 5 * PrintExporter.PtPerCm;
            Ensure(side + 12);
            Page.StrokeColor("#000000").LineWidth(0.8).Dash(null).Rect(M, Y - side, side, side).Stroke();
            Page.Text(M + side / 2, Y - side / 2, 10, "5 cm × 5 cm", "#000000", TextAnchor.Middle);
            Page.Text(M + side + 14, Y - side / 2, 9, pl ? "Po wydruku tej strony w skali 100% kwadrat ma dokładnie 5 cm." : "Printed at 100%, this square measures exactly 5 cm.", "#4B5563");
            Y -= side + 6;
            Heading(pl ? "Linie na wykroju" : "Lines on the pattern", 13);
            Ensure(150);
            Y -= HelpSheets.Legend(Page, M, Y, W - 2 * M, pl, 9.5, HelpSheets.Allowances(ev));
        }

        public void Glossary(IReadOnlyList<GlossaryTerm> terms, bool pl)
        {
            Ensure(90);
            Heading(pl ? "Słowniczek" : "Glossary", 13);
            const double pw = 3.1 * 22, ph = 1.6 * 22;
            foreach (var t in terms)
            {
                var lines = Wrap(t.Meaning, 9, W - 2 * M - pw - 12);
                var height = Math.Max(ph, 13 + lines.Count * 12) + 7;
                Ensure(height);
                DrawFigure(Page, HelpSheets.Picture(t.Key), M, Y - 2, pw, ph);
                Page.Text(M + pw + 12, Y - 10, 10, t.Term, "#1F2430");
                for (var i = 0; i < lines.Count; i++) Page.Text(M + pw + 12, Y - 22 - i * 12, 9, lines[i], "#374151");
                Y -= height;
            }
        }

        public void Layout(MaterialLayout layout, bool pl)
        {
            var maxW = W - 2 * M;
            var scale = Math.Min(maxW / layout.FabricWidth, 2.2); // pt per cm
            var folded = layout.Folded && layout.FoldedLength > 0;
            // shrink a little rather than leave a page half empty
            var room = Y - M - 60;
            if (layout.Length * scale > room)
            {
                if (room >= layout.Length * scale * 0.65) scale = room / layout.Length;
                else
                {
                    NewPage();
                    var whole = (Y - M - 60) / layout.Length;
                    if (whole >= scale * 0.65) scale = Math.Min(scale, whole);
                }
            }
            Y -= 22;
            Page.Text(M, Y, 11.5, $"{layout.Material.Name} — {Number(layout.BuyLength / 100, pl, "0.0#")} m × {layout.FabricWidth:0} cm", "#1F2430");
            Y -= 8;
            if (folded)
                Paragraph(layout.SelvedgesMeetAt != null
                    ? pl ? "Oba brzegi tkaniny złożone do środka: złożenia są po lewej i po prawej (linie kreska–kropka), brzegi spotykają się na linii kropkowanej. ×2 to dwie sztuki wycięte naraz. Elementy poniżej części złożonej wytnij z rozłożonej, pojedynczej warstwy."
                        : "Both selvedges folded to the middle: the folds are on the left and on the right (dash-dot lines), the selvedges meet at the dotted line. ×2 means two pieces cut at once. Cut the pieces below the folded part from the opened, single layer."
                    : pl ? "Tkanina złożona wzdłuż: po lewej złożenie (linia kreska–kropka), ×2 to dwie sztuki wycięte naraz. Elementy poniżej części złożonej wytnij z rozłożonej, pojedynczej warstwy."
                    : "Fabric folded lengthwise: the fold is on the left (dash-dot line), ×2 means two pieces cut at once. Cut the pieces below the folded part from the opened, single layer.", 8.5, "#4B5563");
            if (layout.FlatBuyLength is { } flat)
                Paragraph(pl ? $"Z rozłożonej, pojedynczej warstwy wystarczy {Number(flat / 100, pl, "0.0#")} m – każdą część trzeba wtedy odrysować osobno: drugą z pary w lustrzanym odbiciu, a elementy na złożeniu w całości."
                    : $"Opened flat, {Number(flat / 100, pl, "0.0#")} m is enough, but every piece is traced one by one: the second of a pair mirrored, pieces on the fold opened up.", 8.5, "#4B5563");
            var (labels, legend) = PlanLabels.Place(layout.Pieces.Select(p =>
                (MaterialLayout.Name(p, pl), p.LabelPoint, p.Box)).ToList(), 7 / scale);
            // split very long layouts over pages
            var startCm = 0.0;
            while (startCm < layout.Length - 0.01)
            {
                var availPt = Y - M;
                if (availPt < 80) { NewPage(); availPt = Y - M; }
                var spanCm = Math.Min(layout.Length - startCm, availPt / scale);
                var top = Y;
                // the folded part is half as wide as the single layer that may follow it
                var cut = layout.Folded ? Math.Clamp(layout.FoldedLength - startCm, 0, spanCm) : 0;
                var zones = new List<(double From, double Height, double Width)>();
                if (cut > 0) zones.Add((0, cut, layout.FabricWidth / 2));
                if (spanCm - cut > 0.01) zones.Add((cut, spanCm - cut, layout.FabricWidth));
                Page.Save();
                Page.Rect(M, top - spanCm * scale, layout.FabricWidth * scale, spanCm * scale).Clip();
                foreach (var z in zones)
                    Page.FillColor(ColorUtil.Mix(ColorOr(layout.Material.Color), "#FFFFFF", 0.75)).Rect(M, top - (z.From + z.Height) * scale, z.Width * scale, z.Height * scale).Fill();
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
                }
                foreach (var l in labels)
                    Page.Text(M + l.At.X * scale, top - (l.At.Y - startCm) * scale, l.Size * scale, l.Text, "#111827", TextAnchor.Middle, -l.Rotation);
                Page.Restore();
                foreach (var z in zones)
                    Page.StrokeColor("#6B7280").LineWidth(0.8).Dash(null).Rect(M, top - (z.From + z.Height) * scale, z.Width * scale, z.Height * scale).Stroke();
                if (cut > 0)
                {
                    Page.StrokeColor("#111827").LineWidth(1.4).Dash([8, 2, 1, 2]).MoveTo(M, top).LineTo(M, top - cut * scale).Stroke();
                    if (layout.SelvedgesMeetAt is { } meet)
                    {
                        var right = M + layout.FabricWidth / 2 * scale;
                        Page.MoveTo(right, top).LineTo(right, top - cut * scale).Stroke();
                        Page.StrokeColor("#6B7280").LineWidth(0.8).Dash([1.5, 1.5]).MoveTo(M + meet * scale, top).LineTo(M + meet * scale, top - cut * scale).Stroke();
                    }
                    Page.Dash(null);
                    if (cut < spanCm - 0.01)
                        Page.Text(M + layout.FabricWidth * scale, top - cut * scale + 4, 8, pl ? "rozłóż tkaninę: jedna warstwa" : "open the fabric: one layer", "#111827", TextAnchor.End);
                }
                Y = top - spanCm * scale - 6;
                startCm += spanCm;
                if (startCm < layout.Length - 0.01) NewPage();
            }
            if (legend.Count > 0) Paragraph(string.Join(";  ", legend), 8, "#374151");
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
                    if (l is { Marked: { } mark, Cells: { } row })
                    {
                        var (from, to) = mark < 0 ? (0, row.Length - 1) : (mark, mark);
                        var left = x + l.Indent + l.Columns![from] - 5;
                        // as wide as the column, so that the marks of all rows make one stripe
                        var right = x + l.Indent + l.Columns[to + 1] - 11;
                        Page.FillColor("#E0E7FF").Rect(left, Y - 4, right - left, l.Size * 1.4 + l.SpaceBefore).Fill();
                    }
                    for (var c = 0; l.Cells != null && c < l.Cells.Length; c++)
                        Page.Text(x + l.Indent + l.Columns![c], Y, l.Size, l.Cells[c], l.Color);
                    if (first && l.Bullet != null) Page.Text(x + l.Indent - 11, Y, l.Size, l.Bullet, "#4F46E5");
                    Page.Text(x + l.Indent, Y, l.Size, text, l.Color);
                    first = false;
                }
            }
        }

        public void StepTitle(int number, string title, double top)
        {
            // numbered badge like in sewing books
            Page.FillColor("#4F46E5").Circle(M + 10, top - 12, 10).Fill();
            Page.Text(M + 10, top - 16, 11, number.ToString(CultureInfo.InvariantCulture), "#FFFFFF", TextAnchor.Middle);
            Page.Text(M + 28, top - 16.5, 14, title, "#1F2430");
        }

        /// <summary>Figures side by side, with captions under each; <paramref name="Fit"/> is the scale at which they fit the width.</summary>
        public sealed record FigRow(List<FigBlock> Figures, double Fit)
        {
            /// <summary>Drawn smaller than this a figure cannot be read.</summary>
            public const double Smallest = 0.7;

            /// <summary>Room across for a figure and its caption.</summary>
            public static double Cell(FigBlock f, double scale) => Math.Max(f.Width * scale, 135);

            public double Drawing(double scale) => Figures.Max(f => f.Height) * Fit * scale;
            public List<string> Caption(FigBlock f, double scale) =>
                Wrap(f.Label + (string.IsNullOrWhiteSpace(f.Caption) ? "" : "  " + f.Caption), 8.5, Cell(f, Fit * scale));
            public double Height(double scale) => Drawing(scale) + Figures.Max(f => Caption(f, scale).Count) * 11 + 14;
        }

        /// <summary>As many figures in a row as fit when they are drawn a little smaller.</summary>
        public static List<FigRow> Rows(IReadOnlyList<FigBlock> figures)
        {
            const double maxW = W - 2 * M;
            var rows = new List<FigRow>();
            for (var i = 0; i < figures.Count;)
            {
                static double FitOf(IReadOnlyCollection<FigBlock> r)
                {
                    for (var k = 1.0; k > 0.79; k -= 0.01)
                        if (r.Sum(f => FigRow.Cell(f, k)) + 16 * (r.Count - 1) <= maxW) return k;
                    return r.Count == 1 ? 1 : 0;
                }
                var row = new List<FigBlock> { figures[i] };
                while (i + row.Count < figures.Count && FitOf([.. row, figures[i + row.Count]]) >= 0.8) row.Add(figures[i + row.Count]);
                rows.Add(new FigRow(row, FitOf(row)));
                i += row.Count;
            }
            return rows;
        }

        /// <summary>The largest scale at which the rows fit in the height, null when even the smallest is too large.</summary>
        private static double? ScaleFor(IReadOnlyList<FigRow> rows, double height)
        {
            for (var s = 1.0; s * rows.Min(r => r.Fit) > FigRow.Smallest; s -= 0.02)
                if (rows.Sum(r => r.Height(s)) <= height) return s;
            return null;
        }

        /// <summary>
        /// Whether a step begins on what is left of the page: its text and first row of figures must fit, and a step that a new
        /// page would hold in one piece is only split when a large part of this page would stay empty.
        /// </summary>
        public static bool StartsHere(double left, double text, IReadOnlyList<FigRow> rows)
        {
            const double page = H - 2 * M;
            if (rows.Count == 0) return left >= Math.Min(text, page * 0.35);
            if (ScaleFor(rows, left - text) != null) return true;
            if (ScaleFor([rows[0]], left - text) == null) return left >= page - 1;
            return left > page * 0.45 || ScaleFor(rows, page - text) == null;
        }

        public static bool FitsWhole(double left, double text, IReadOnlyList<FigRow> rows) => ScaleFor(rows, left - text) >= 0.8;

        /// <summary>Places the rows; drawn smaller when they then fit on the page.</summary>
        public void Figures(IReadOnlyList<FigRow> rows)
        {
            var maxW = W - 2 * M;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                // all that are left, or as many as possible of them
                var scale = Enumerable.Range(1, rows.Count - i).Reverse().Select(n => ScaleFor([.. rows.Skip(i).Take(n)], Y - M)).FirstOrDefault(s => s != null) ?? 0;
                if (scale == 0)
                {
                    if (Y < H - M - 1) NewPage();
                    scale = Enumerable.Range(1, rows.Count - i).Reverse().Select(n => ScaleFor([.. rows.Skip(i).Take(n)], Y - M)).FirstOrDefault(s => s != null) ?? 1;
                }
                var k = row.Fit * scale;
                var height = row.Drawing(scale);
                var x = M + (maxW - row.Figures.Sum(f => FigRow.Cell(f, k)) - 16 * (row.Figures.Count - 1)) / 2;
                var top = Y - 4;
                foreach (var f in row.Figures)
                {
                    var (fw, fh) = (f.Width * k, f.Height * k);
                    var cell = FigRow.Cell(f, k);
                    var fx = x + (cell - fw) / 2;
                    var ftop = top - (height - fh) / 2;
                    if (f.Drawing != null) DrawFigure(Page, f.Drawing, fx, ftop, fw, fh);
                    else if (f.Image != null)
                    {
                        Page.Image(f.Image, fx, ftop - fh, fw, fh);
                        Page.StrokeColor("#E5E7EB").LineWidth(0.5).Rect(fx, ftop - fh, fw, fh).Stroke();
                    }
                    var cy = top - height - 12;
                    foreach (var line in row.Caption(f, scale))
                    {
                        Page.Text(x + cell / 2, cy, 8.5, line, "#4B5563", TextAnchor.Middle);
                        cy -= 11;
                    }
                    x += cell + 16;
                }
                Y -= row.Height(scale);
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
    }
}
