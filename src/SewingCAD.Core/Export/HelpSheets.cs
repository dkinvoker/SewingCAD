using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>A sewing word explained in the booklet, with a small picture.</summary>
public sealed record GlossaryTerm(string Key, string Term, string Meaning);

/// <summary>Help for the person at the machine: the legend of the pattern lines, a glossary and a practice sheet.</summary>
public static class HelpSheets
{
    private const string Ink = "#111827";
    private const string Muted = "#4B5563";
    private const string Red = "#B4232A";
    private const double Cm = PrintExporter.PtPerCm;

    // ------------------------------------------------------------------ legend of pattern lines

    /// <summary>The order of work with printed sheets.</summary>
    public static IReadOnlyList<string> PrintSteps(bool pl) => pl
        ? [
            "Wydrukuj w skali 100% (bez dopasowywania do strony) i zmierz kwadrat 5 × 5 cm.",
            "Sklej arkusze taśmą tak, by ramki i romby się pokryły.",
            "Wytnij papier po linii ciągłej, przypnij do tkaniny i tnij wzdłuż papieru.",
        ]
        : [
            "Print at 100% (no fit to page) and measure the 5 × 5 cm square.",
            "Tape the sheets together so that frames and diamonds meet.",
            "Cut the paper along the solid line, pin it to the fabric and cut around it.",
        ];

    /// <summary>Allowance widths of all sewn or hemmed edges, narrowest first.</summary>
    public static IReadOnlyList<double> Allowances(EvaluatedProject ev, ICollection<string>? pieceIds = null) => ev.Pieces.Where(p => pieceIds == null || pieceIds.Contains(p.Source.Id))
        .SelectMany(p => p.Edges.Where(e => !e.Source.IsFold)).Select(e => Math.Round(e.SeamAllowance, 2))
        .Where(a => a > 0).Distinct().Order().ToList();

    private static readonly (string Kind, string En, string Pl)[] Lines =
    [
        ("cut", "solid line: cut here", "linia ciągła: tu tniesz"),
        ("seam", "dashed line: sew here; the space between is the seam allowance", "linia przerywana: tu szyjesz; pas między liniami to naddatek"),
        ("grain", "arrow: grainline, lay it parallel to the selvedge", "strzałka: nitka prosta, ułóż ją równolegle do brzegu tkaniny"),
        ("notch", "notch: a short snip; match the notches of pieces sewn together", "nacięcie: krótkie cięcie; spasuj nacięcia zszywanych elementów"),
        ("fold", "dash-dot line: place on the fold, do not cut", "linia kreska–kropka: połóż na złożeniu tkaniny i nie tnij"),
        ("inner", "blue line: darts, pockets and placement, mark it on the fabric", "niebieska linia: zaszewki, kieszenie i położenie, przenieś na tkaninę"),
    ];

    /// <summary>Draws the legend with its top at <paramref name="top"/> (PDF points) and returns the height used.</summary>
    internal static double Legend(PdfPage page, double x, double top, double width, bool pl, double size, IReadOnlyList<double>? allowances = null)
    {
        var y = top;
        foreach (var (kind, en, plText) in Lines)
        {
            var lines = BookletExporter.Wrap(pl ? plText : en, size, width - 56);
            var row = Math.Max(16, lines.Count * size * 1.35 + 4);
            var mid = y - row / 2;
            var (a, b) = (x + 2, x + 44);
            switch (kind)
            {
                case "cut": Stroke(page, PatternRenderer.CutColor, 1.4, null, (a, mid), (b, mid)); break;
                case "seam": Stroke(page, PatternRenderer.SeamColor, 0.8, [6, 3], (a, mid), (b, mid)); break;
                case "fold": Stroke(page, PatternRenderer.CutColor, 1.6, [10, 3, 1.5, 3], (a, mid), (b, mid)); break;
                case "inner": Stroke(page, PatternRenderer.InternalColor, 1, null, (a, mid), (b, mid)); break;
                case "grain":
                    Stroke(page, PatternRenderer.CutColor, 1, null, (a, mid), (b, mid));
                    Stroke(page, PatternRenderer.CutColor, 1, null, (a + 6, mid + 3), (a, mid), (a + 6, mid - 3));
                    Stroke(page, PatternRenderer.CutColor, 1, null, (b - 6, mid + 3), (b, mid), (b - 6, mid - 3));
                    break;
                default:
                    Stroke(page, PatternRenderer.CutColor, 1.4, null, (a, mid + 3), (b, mid + 3));
                    Stroke(page, PatternRenderer.CutColor, 1.4, null, (x + 23, mid + 3), (x + 23, mid - 5));
                    break;
            }
            for (var i = 0; i < lines.Count; i++) page.Text(x + 56, mid + (lines.Count - 1) * size * 0.67 - i * size * 1.35 - size * 0.35, size, lines[i], Ink);
            y -= row;
        }
        if (allowances is { Count: > 0 })
        {
            var text = (pl ? "Naddatki są już w wykroju: " : "Seam allowances are already in the pattern: ")
                + string.Join(", ", allowances.Select(v => BookletExporter.Number(v, pl, "0.##") + " cm"))
                + (pl ? ". Szerszy zwykle jest na podwinięciu lub listwie." : ". Wider ones are usually hems or plackets.");
            foreach (var line in BookletExporter.Wrap(text, size, width))
            {
                y -= size * 1.4;
                page.Text(x, y, size, line, Ink);
            }
        }
        return top - y;
    }

    private static void Stroke(PdfPage page, string color, double width, double[]? dash, params (double X, double Y)[] points)
    {
        page.StrokeColor(color).LineWidth(width).Dash(dash).MoveTo(points[0].X, points[0].Y);
        foreach (var (x, y) in points.Skip(1)) page.LineTo(x, y);
        page.Stroke().Dash(null);
    }

    // ------------------------------------------------------------------ glossary

    private static readonly (string Key, string PlStem, string EnStem, string PlTerm, string PlMeaning, string EnTerm, string EnMeaning)[] Words =
    [
        ("facing", @"obłoż|odszy", @"facing", "obłożenie (odszycie)", "Pasek tej samej tkaniny przyszyty do brzegu i wywinięty do środka; wykańcza go bez podwijania.",
            "facing", "A strip of fabric sewn to an edge and turned inside; it finishes the edge without a hem."),
        ("bartack", @"\brygl|rygiel", @"bar ?tack", "rygiel", "Gęsty, krótki zygzak wzmacniający miejsce, które się naciąga: róg kieszeni, koniec rozporka.",
            "bar tack", "A short dense zigzag that strengthens a place under strain: a pocket corner, the end of a slit."),
        ("baste", @"fastryg", @"\bbast(e|ing)", "fastrygować", "Zszyć tymczasowo długim, luźnym ściegiem, który potem wypruwasz.",
            "to baste", "To sew temporarily with long loose stitches that are pulled out later."),
        ("ditch", @"„w szew|w szew”", @"in the ditch", "szyć „w szew”", "Szyć od prawej strony dokładnie w rowku istniejącego szwu, tak że ściegu prawie nie widać.",
            "stitch in the ditch", "To stitch from the right side exactly in the groove of a seam, so the stitches barely show."),
        ("shrink", @"dekatyz", @"pre-?shrink|decat", "zdekatyzować", "Wyprać lub przeparować tkaninę przed krojeniem, żeby skurczyła się teraz, a nie w gotowej rzeczy.",
            "to pre-shrink", "To wash or steam the fabric before cutting, so that it shrinks now and not in the finished garment."),
        ("grain", @"nitk\w+ prost|nitk\w+ wzdłuż", @"grain", "nitka prosta", "Kierunek nitek równoległych do brzegu fabrycznego; tkanina prawie się w nim nie rozciąga.",
            "grain", "The direction of the threads parallel to the selvedge; the fabric hardly stretches that way."),
        ("topstitch", @"st[eę]b", @"topstitch", "stębnować (przestebnować)", "Przeszyć po prawej stronie, równo przy brzegu lub szwie; trzyma warstwy i zdobi.",
            "to topstitch", "To stitch on the right side, evenly along an edge or a seam; it holds the layers and decorates."),
        ("allowance", @"naddat", @"allowance", "naddatek", "Pas tkaniny między linią szycia a brzegiem cięcia.",
            "seam allowance", "The strip of fabric between the stitching line and the cut edge."),
    ];

    /// <summary>The words the project's description and instructions use, in the order of the list.</summary>
    public static IReadOnlyList<GlossaryTerm> Glossary(Project project, string language)
    {
        var pl = language == "pl";
        var text = string.Join("\n", project.Instructions.SelectMany(s => new[] { s.Title, s.Body }.Concat(s.Figures.Select(f => f.Caption))).Append(project.Description));
        const System.Text.RegularExpressions.RegexOptions Ignore = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
        // the instructions may be written in either language, whatever the booklet's
        return Words.Where(w => System.Text.RegularExpressions.Regex.IsMatch(text, w.PlStem, Ignore) || System.Text.RegularExpressions.Regex.IsMatch(text, w.EnStem, Ignore))
            .Select(w => new GlossaryTerm(w.Key, pl ? w.PlTerm : w.EnTerm, pl ? w.PlMeaning : w.EnMeaning)).ToList();
    }

    /// <summary>A picture of a glossary word, 3 × 1.5 cm.</summary>
    internal static Drawing Picture(string key)
    {
        var d = new Drawing { PaperScale = 1 };
        const string cloth = "#C9D7E8";
        void Fabric(double x, double y, double w, double h, string fill = cloth) =>
            d.Line([new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)], true, Muted, 0.2, null, fill);
        void Seam(double x0, double y0, double x1, double y1, double[]? dash = null, double width = 0.4) =>
            d.Line([new(x0, y0), new(x1, y1)], false, Red, width, dash ?? [1.4, 0.8]);
        switch (key)
        {
            case "facing":
                Fabric(0, 0.2, 3, 1.1);
                Fabric(0, 0.2, 3, 0.45, "#8FA8C8");
                Seam(0.1, 0.32, 2.9, 0.32);
                break;
            case "bartack":
                Fabric(0, 0, 3, 1.5);
                d.Line(Enumerable.Range(0, 25).Select(i => new Vec2(0.9 + i * 0.05, i % 2 == 0 ? 0.55 : 0.95)).ToList(), false, Red, 0.35);
                break;
            case "baste":
                Fabric(0, 0, 3, 1.5);
                Seam(0.15, 0.75, 2.85, 0.75, [5, 2]);
                break;
            case "ditch":
                Fabric(0, 0, 1.45, 1.5);
                Fabric(1.55, 0, 1.45, 1.5);
                Seam(1.5, 0.1, 1.5, 1.4);
                break;
            case "shrink":
                Fabric(0, 0.9, 3, 0.5);
                foreach (var x in new[] { 0.6, 1.5, 2.4 })
                    d.Line([new(x, 0), new(x - 0.12, 0.25), new(x + 0.12, 0.45), new(x, 0.7)], false, "#2563EB", 0.35);
                break;
            case "grain":
                Fabric(0, 0, 3, 1.5);
                d.Line([new(0, 0.12), new(3, 0.12)], false, Muted, 0.2, [1, 1]);
                d.Line([new(0.3, 0.8), new(2.7, 0.8)], false, Ink, 0.4);
                d.Line([new(0.55, 0.65), new(0.3, 0.8), new(0.55, 0.95)], false, Ink, 0.4);
                d.Line([new(2.45, 0.65), new(2.7, 0.8), new(2.45, 0.95)], false, Ink, 0.4);
                break;
            case "topstitch":
                Fabric(0, 0, 3, 1.5);
                d.Line([new(0, 0.7), new(3, 0.7)], false, Ink, 0.3);
                Seam(0.1, 0.95, 2.9, 0.95);
                break;
            default:
                Fabric(0, 0, 3, 1.5);
                d.Line([new(0, 0), new(3, 0)], false, Ink, 0.6);
                Seam(0, 0.6, 3, 0.6);
                d.Line([new(1.5, 0.02), new(1.5, 0.58)], false, Ink, 0.25);
                d.Text(new Vec2(1.65, 0.42), "1 cm", 0.28, Ink);
                break;
        }
        d.Bounds = new Rect(-0.05, -0.05, 3.1, 1.6);
        return d;
    }

    // ------------------------------------------------------------------ practice sheet

    /// <summary>A4 sheet to try the machine on: straight lines, curves and corners, each with a 1 cm seam allowance.</summary>
    public static Drawing PracticeDrawing(string language)
    {
        var pl = language == "pl";
        var d = new Drawing { PaperScale = 1 };
        void Cut(List<Vec2> p, bool closed = false) => d.Line(p, closed, PatternRenderer.CutColor, 0.5);
        void Sew(List<Vec2> p, bool closed = false) => d.Line(p, closed, PatternRenderer.SeamColor, 0.3, [3, 1.5]);
        void Title(double y, string text) => d.Text(new Vec2(1.5, y), text, 0.45, Ink);
        d.Text(new Vec2(1.5, 1.9), pl ? "Kartka do ćwiczeń" : "Practice sheet", 0.8, Ink);
        d.Text(new Vec2(1.5, 2.7), pl ? "Drukuj w skali 100%. Przypnij kartkę do dwóch warstw skrawka, tnij po linii ciągłej," : "Print at 100%. Pin the sheet to two layers of scrap, cut along the solid line", 0.36, Muted);
        d.Text(new Vec2(1.5, 3.2), pl ? "szyj po przerywanej: 1 cm od brzegu. Możesz też zacząć od samego papieru, bez nici." : "and sew the dashed one, 1 cm from the edge. You may start on the bare paper, without thread.", 0.36, Muted);

        Title(4.4, pl ? "1. Proste" : "1. Straight lines");
        for (var i = 0; i < 4; i++)
        {
            var y = 5.0 + i * 2;
            Cut([new(1.5, y), new(19.5, y)]);
            Sew([new(1.5, y + 1), new(19.5, y + 1)]);
        }

        Title(13.3, pl ? "2. Łuki – prowadź tkaninę obiema rękami, nie ciągnij" : "2. Curves – guide with both hands, do not pull");
        List<Vec2> Wave(double y) => Enumerable.Range(0, 91).Select(i => new Vec2(1.5 + i * 0.2, y + 1.2 * Math.Sin(i * Math.PI / 30))).ToList();
        Cut(Wave(15.2));
        Sew(Wave(16.2));
        List<Vec2> Ring(double r) => Enumerable.Range(0, 73).Select(i => new Vec2(5 + r * Math.Cos(i * Math.PI / 36), 20.3 + r * Math.Sin(i * Math.PI / 36))).ToList();
        Cut(Ring(2.4), true);
        Sew(Ring(1.4), true);
        List<Vec2> Arc(double r) => Enumerable.Range(0, 37).Select(i => new Vec2(13.5 + r * Math.Cos(Math.PI + i * Math.PI / 36), 22.4 + r * Math.Sin(Math.PI + i * Math.PI / 36))).ToList();
        Cut(Arc(4.5));
        Sew(Arc(3.5));

        Title(23.6, pl ? "3. Narożniki – igła w tkaninie, podnieś stopkę, obróć" : "3. Corners – needle down, lift the foot, turn");
        Cut([new(1.5, 24.2), new(8.5, 24.2), new(8.5, 28.5), new(1.5, 28.5)], true);
        Sew([new(2.5, 25.2), new(7.5, 25.2), new(7.5, 27.5), new(2.5, 27.5)], true);
        Cut([new(10, 28.5), new(10, 24.2), new(19.5, 24.2), new(19.5, 28.5), new(10, 28.5)]);
        Sew([new(11, 27.5), new(11, 25.2), new(13, 27.5), new(14.75, 25.2), new(16.5, 27.5), new(18.5, 25.2), new(18.5, 27.5)]);
        d.Bounds = new Rect(0, 0, 21, 29.7);
        return d;
    }

    public static PdfDocument PracticeSheet(string language)
    {
        var doc = new PdfDocument { Title = language == "pl" ? "Kartka do ćwiczeń" : "Practice sheet" };
        var page = doc.AddPage(21 * Cm, 29.7 * Cm);
        var drawing = PracticeDrawing(language);
        PrintExporter.DrawDrawing(page, drawing, drawing.Bounds);
        return doc;
    }
}
