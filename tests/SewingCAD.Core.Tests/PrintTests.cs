using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Tiled 1:1 printing and the cutting line.</summary>
public class PrintTests
{
    public static TheoryData<string> Samples => new(SampleLibrary.List().Select(s => s.Id));

    private static List<PolylinePrimitive> CutLines(Drawing d) =>
        d.Items.OfType<PolylinePrimitive>().Where(p => p.Closed && p.Color == PatternRenderer.CutColor && p.WidthMm == 0.5).ToList();

    [Theory, MemberData(nameof(Samples))]
    public void PrintedSheetsHoldEveryLineAtFullSizeAndNoneIsBlank(string id)
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load(id));
        var layout = PrintExporter.Layout(ev, new PrintOptions { Language = "pl" });

        // every bit of every line and every text lies on a printed sheet
        bool OnSheet(Vec2 p) => layout.Tiles.Any(t => p.X >= t.Area.X - 1e-6 && p.X <= t.Area.Right + 1e-6 && p.Y >= t.Area.Y - 1e-6 && p.Y <= t.Area.Bottom + 1e-6);
        foreach (var line in layout.Drawing.Items.OfType<PolylinePrimitive>())
        {
            var n = line.Points.Count;
            for (var i = 0; i < (line.Closed ? n : n - 1); i++)
                for (var k = 0; k <= 50; k++)
                    Assert.True(OnSheet(Vec2.Lerp(line.Points[i], line.Points[(i + 1) % n], k / 50.0)), $"{id}: line point not printed");
        }
        foreach (var text in layout.Drawing.Items.OfType<TextPrimitive>())
        {
            Assert.All(PageGrid.TextBox(text), p => Assert.True(OnSheet(p), $"{id}: '{text.Text}' cut off"));
            Assert.InRange(text.Rotation, -100, 100);
        }
        Assert.All(layout.Tiles, t => Assert.True(PageGrid.HasInk(layout.Drawing, t.Area), $"{id}: {t.Id} is blank"));

        // 1:1: each cutting line has exactly the side lengths of its piece (it is only moved and maybe turned)
        static List<double> Sides(IReadOnlyList<Vec2> p) => Enumerable.Range(0, p.Count).Select(i => Vec2.Distance(p[i], p[(i + 1) % p.Count])).ToList();
        var printed = CutLines(layout.Drawing).Where(l => l.Points.Count != 4 || Math.Abs(Polygon.Area(l.Points) - 25) > 1e-6).ToList();
        var pieces = ev.Pieces.Where(p => p.CutLine.Count >= 3).ToList();
        Assert.Equal(pieces.Count, printed.Count);
        for (var i = 0; i < pieces.Count; i++)
        {
            var (expected, actual) = (Sides(pieces[i].CutLine), Sides(printed[i].Points));
            Assert.Equal(expected.Count, actual.Count);
            Assert.All(expected.Zip(actual), x => Assert.Equal(x.First, x.Second, 1e-6));
        }

        // pieces do not lie on each other
        var boxes = printed.Select(l => Rect.FromPoints(l.Points)).ToList();
        for (var i = 0; i < boxes.Count; i++)
            for (var j = i + 1; j < boxes.Count; j++)
                Assert.All(printed[i].Points, p => Assert.False(Polygon.Contains(printed[j].Points, p), $"{id}: pieces {i} and {j} overlap"));
    }

    /// <summary>The name of a piece can be read before the sheets are joined, unless the piece leaves no room for that.</summary>
    [Fact]
    public void LabelsLieOnOneSheet()
    {
        int whole = 0, all = 0;
        foreach (var id in SampleLibrary.List().Select(s => s.Id))
        {
            var layout = PrintExporter.Layout(ProjectEvaluator.Evaluate(SampleLibrary.Load(id)), new PrintOptions { Language = "pl" });
            foreach (var t in layout.Drawing.Items.OfType<TextPrimitive>().Where(t => t.IsLabel))
            {
                var box = Rect.FromPoints(PageGrid.TextBox(t));
                all++;
                if (layout.Tiles.Any(s => box.X >= s.Area.X && box.Right <= s.Area.Right && box.Y >= s.Area.Y && box.Bottom <= s.Area.Bottom)) whole++;
            }
        }
        Assert.True(whole > all * 0.95, $"{whole} of {all}");
    }

    [Fact]
    public void BothPaperDirectionsAreCounted()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "a", "A", "m", "24.5", "35");
        p.Pieces[0].SeamAllowance = "1";
        var ev = ProjectEvaluator.Evaluate(p);
        var options = new PrintOptions();
        var (portrait, landscape) = PrintExporter.SheetCounts(ev, options);
        Assert.Equal(PrintExporter.Layout(ev, options).Tiles.Count, portrait);
        Assert.Equal(PrintExporter.Layout(ev, new PrintOptions { Landscape = true }).Tiles.Count, landscape);
        Assert.False(options.Landscape);
    }

    [Theory]
    [InlineData("button", "Guziki listwy", "pearl", 1.1, 7, true, "guziki listwy (7 szt.), masa perłowa, 1,1 cm")]
    [InlineData("button", "Guzik mankietu", "pearl", 1.1, 4, true, "4 × guzik mankietu, masa perłowa, 1,1 cm")]
    [InlineData("button", "Guziki drewniane", "wood", 1.2, 5, true, "guziki drewniane (5 szt.), 1,2 cm")]
    [InlineData("zipper", "Kieszonka na rękawie", "metal", 0.6, 1, true, "1 × kieszonka na rękawie, zamek błyskawiczny, metal, 0,6 cm")]
    [InlineData("drawstring", "Sznurek", "fabric", 0.8, 1, true, "1 × sznurek, 0,8 cm")]
    [InlineData("button", "Cuff button", "pearl", 1.1, 4, false, "4 × cuff button, pearl, 1.1 cm")]
    [InlineData("button", "", "horn", 2, 1, true, "1 × guzik, róg, 2 cm")]
    public void NotionsReadLikeAShoppingList(string type, string name, string finish, double size, int count, bool pl, string expected) =>
        Assert.Equal(expected, BookletExporter.NotionText(type, name, finish, size, count, pl));

    [Fact]
    public void MachineSettingsHaveACaptionAndDefaultMeasurementsReadNaturally()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-polo"));
        static string Text(PdfDocument doc) => Encoding.Latin1.GetString(doc.ToBytes());
        var booklet = Text(BookletExporter.Export(ev, new BookletOptions { Language = "pl", Illustrations = false }));
        Assert.Matches(@"\(Rys\. \d+\.\d+ Ustawienia maszyny: rygiel\) Tj", booklet);
        Assert.DoesNotMatch(@"\(Rys\. \d+\.\d+\) Tj", booklet);
        foreach (var name in new[] { null, "Domyślne" })
        {
            var cover = Text(PrintExporter.Export(ev, new PrintOptions { Language = "pl", ProfileName = name }));
            Assert.Contains("(Wymiary: domy", cover);
            Assert.DoesNotContain("Rozmiar / osoba", cover);
        }
        Assert.Contains("(Rozmiar / osoba: XL)", Text(PrintExporter.Export(ev, new PrintOptions { Language = "pl", ProfileName = "XL" })));
    }

    [Fact]
    public void PdfPageHasTheRealSize()
    {
        var p = new Project { Name = "Kwadrat" };
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "a", "A", "m", "30", "12");
        p.FindPiece("a")!.SeamAllowance = "0";
        var doc = PrintExporter.Export(ProjectEvaluator.Evaluate(p), new PrintOptions { IncludeCoverPage = false });
        var pdf = Encoding.Latin1.GetString(doc.ToBytes());
        Assert.Contains("/MediaBox [0 0 595.276 841.89]", pdf);
        // the cutting line: a 30 × 12 cm rectangle in points, on every sheet it crosses
        var path = Regex.Match(pdf, @"(?m)^0 0 0 RG\n1\.417 w\n\[\] 0 d\n([\d.\-]+) ([\d.\-]+) m\n((?:[\d.\-]+ [\d.\-]+ l\n){3})h");
        Assert.True(path.Success);
        var numbers = Regex.Matches(path.Groups[1].Value + " " + path.Groups[2].Value + " " + path.Groups[3].Value, @"-?\d+(\.\d+)?")
            .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        var xs = numbers.Where((_, i) => i % 2 == 0).ToList();
        var ys = numbers.Where((_, i) => i % 2 == 1).ToList();
        var sides = new[] { (xs.Max() - xs.Min()) / PrintExporter.PtPerCm, (ys.Max() - ys.Min()) / PrintExporter.PtPerCm };
        Assert.Equal(12, sides.Min(), 0.001);
        Assert.Equal(30, sides.Max(), 0.001);
    }

    [Fact]
    public void SheetsAreJoinedByDiamondsAndTheCoverSaysHowToCut()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-shirt"));
        var pdf = Encoding.Latin1.GetString(PrintExporter.Export(ev, new PrintOptions { Language = "pl" }).ToBytes());
        Assert.Contains("(Wytnij 2 szt. \\(lustrzane\\)", pdf);
        Assert.DoesNotContain("\\(fold\\)", pdf);
        Assert.DoesNotContain("\\(pair\\)", pdf);
        Assert.DoesNotContain("FOLD", pdf);
        // measurements by their descriptions, not by their names
        Assert.Contains("(Wzrost: 178 cm)", pdf);
        Assert.DoesNotContain("(wzrost:", pdf);
        Assert.Contains("(A2) Tj", pdf);
    }

    [Fact]
    public void LongPlotterPagesStayWithinThePdfLimit()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        for (var i = 0; i < 8; i++) Blocks.Rect(p, "p" + i, "P" + i, "m", "80", "150");
        var doc = PrintExporter.Export(ProjectEvaluator.Evaluate(p), new PrintOptions { Paper = PaperSize.Plotter });
        Assert.All(doc.Pages, page => Assert.True(page.Width <= 14400 && page.Height <= 14400));
    }

    [Fact]
    public void PieceWiderThanTheFabricAcrossItsGrainIsReported()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m", Width = 150 });
        Blocks.Rect(p, "a", "A", "m", "160", "100");
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.FabricWidth);
    }

    /// <summary>Loops of the offset at inner curves must be cut off, in every size of every sample.</summary>
    [Theory, MemberData(nameof(Samples))]
    public void CuttingLineNeverCrossesItself(string id)
    {
        var project = SampleLibrary.Load(id);
        foreach (var profile in new MeasurementProfile?[] { null }.Concat(project.Profiles))
            foreach (var piece in PatternCheck.EvaluateSize(project, profile).Pieces.Where(x => x.CutLine.Count >= 3))
            {
                var where = $"{id} {piece.Source.Id} {profile?.Name}";
                Assert.False(Crosses(piece.CutLine), where);
                // and the whole stitching line stays inside it
                Assert.All(piece.SeamLine, q => Assert.True(
                    Polygon.Contains(piece.CutLine, q) || Vec2.Distance(PatternRenderer.ClosestOnPolygon(piece.CutLine, q).Point, q) < 0.05, where + " " + q));
            }
    }

    [Fact]
    public void AllowanceWiderThanAnInnerCurveMakesNoLoop()
    {
        // a U-shaped notch of 2 cm with an allowance of 3 cm
        Vec2[] seam = [new(0, 0), new(9, 0), new(9, 6), new(11, 6), new(11, 0), new(20, 0), new(20, 20), new(0, 20)];
        var cut = Polygon.OffsetOutward(seam, Enumerable.Repeat(3.0, seam.Length).ToList());
        Assert.False(Crosses(cut));
        Assert.Equal(26, Rect.FromPoints(cut).Width, 1e-6);
        Assert.Equal(26 * 26, Polygon.Area(cut), 1.0);
    }

    private static bool Crosses(IReadOnlyList<Vec2> p)
    {
        var n = p.Count;
        for (var i = 0; i < n; i++)
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                Vec2 a = p[i], b = p[(i + 1) % n], c = p[j], d = p[(j + 1) % n];
                if (Vec2.Cross(b - a, c - a) * Vec2.Cross(b - a, d - a) < -1e-9 && Vec2.Cross(d - c, a - c) * Vec2.Cross(d - c, b - c) < -1e-9)
                    return true;
            }
        return false;
    }
}
