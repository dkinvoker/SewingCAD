using System.Text;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class EditorAndIoTests
{
    /// <summary>Every property and list item of a full project replaced by null, one at a time.</summary>
    [Fact]
    public void NullsInAFileDoNotBreakTheProject()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, "front", "5", "5", "5", "50", count: 6, color: "#ffffff");
        ProjectEditor.AddEmbroideryStroke(p, "front", [1, 1, 2, 2, 3, 1], "#ff0000");
        ProjectEditor.SetProfile(p, "S", new Dictionary<string, double> { [p.Measurements[0].Name] = p.Measurements[0].Value });
        if (p.Seams.Count == 0) ProjectEditor.AddSeam(p, "front", 0, "front", 1);
        var step = ProjectEditor.AddInstruction(p, "Cut", "**Cut** the pieces", ["front"], [p.Seams[0].Id]);
        step.Poses["front"] = new PieceTransform();
        step.Figures.Add(FigureFactory.ForSeam(p, p.Seams[0]));
        step.Figures.Add(FigureFactory.Machine("straight", 2.5));
        p.Images.Add(new ProjectImage { Id = "i" });
        var json = ProjectSerializer.Serialize(p);
        var paths = new List<string>();
        void Collect(System.Text.Json.Nodes.JsonNode? node)
        {
            if (node is System.Text.Json.Nodes.JsonObject o)
                foreach (var (_, child) in o.ToList())
                {
                    if (child != null) paths.Add(child.GetPath());
                    Collect(child);
                }
            if (node is System.Text.Json.Nodes.JsonArray { Count: > 0 } a)
            {
                paths.Add(a[0]!.GetPath());
                Collect(a[0]);
            }
        }
        Collect(System.Text.Json.Nodes.JsonNode.Parse(json));
        Assert.True(paths.Count > 80);
        var opened = 0;
        foreach (var path in paths)
        {
            var root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
            var node = root;
            var steps = path.TrimStart('$', '.').Split('.', '[').Select(s => s.TrimEnd(']')).ToList();
            foreach (var s in steps[..^1]) node = int.TryParse(s, out var i) ? node![i] : node![s];
            if (int.TryParse(steps[^1], out var last)) node![last] = null;
            else node![steps[^1]] = null;
            Project back;
            try
            {
                back = ProjectSerializer.Deserialize(root.ToJsonString());
            }
            catch (System.Text.Json.JsonException)
            {
                continue; // a number that is null: the file is refused with a message
            }
            opened++;
            try
            {
                Evaluation.ProjectEvaluator.Evaluate(back);
                Evaluation.PatternCheck.Run(back);
                foreach (var a in back.Accessories) _ = ProjectSerializer.Clone(back).FindPiece(a.PieceId)?.Name.Length;
            }
            catch (Exception ex)
            {
                Assert.Fail($"{path} = null: {ex}");
            }
        }
        Assert.True(opened > 60, opened.ToString());
        Assert.Empty(ProjectSerializer.Deserialize("""{"pieces":null,"seams":[null]}""").Pieces);
    }

    [Fact]
    public void DuplicateIdsAreRefusedWhereTheyAreReferences()
    {
        const string two = """[{"id":"a","name":"A"},{"id":"a","name":"B"}]""";
        foreach (var list in new[] { "pieces", "materials", "seams", "images" })
            Assert.Contains("'a'", Assert.Throws<InvalidDataException>(() => ProjectSerializer.Deserialize($"{{\"{list}\":{two}}}")).Message);
        var p = ProjectSerializer.Deserialize($"{{\"accessories\":{two}}}");
        Assert.NotEqual(p.Accessories[0].Id, p.Accessories[1].Id);
        Assert.Equal("a", p.Accessories[0].Id);
    }

    [Fact]
    public void RoundTripsThroughJson()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, "front", "5", "5", "5", "50", count: 6, color: "#ffffff");
        ProjectEditor.AddEmbroideryStroke(p, "front", [1, 1, 2, 2, 3, 1], "#ff0000");
        ProjectEditor.AddInstruction(p, "Cut", "**Cut** the pieces", ["front"]);
        var json = ProjectSerializer.Serialize(p);
        var back = ProjectSerializer.Deserialize(json);
        Assert.Equal(json, ProjectSerializer.Serialize(back));
        Assert.Contains("\"kind\": \"Line\"", json);
        Assert.Equal(6, back.Accessories[0].Count);
    }

    [Fact]
    public void RejectsNewerFormat()
    {
        var json = ProjectSerializer.Serialize(new Project()).Replace("\"formatVersion\": 1", "\"formatVersion\": 99");
        Assert.Throws<InvalidDataException>(() => ProjectSerializer.Deserialize(json));
    }

    [Fact]
    public void SaveAndLoadFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + Project.FileExtension);
        try
        {
            ProjectSerializer.Save(TestProjects.Skirt(), path);
            Assert.Equal("Test skirt", ProjectSerializer.Load(path).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("1abc")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData("a.b")]
    public void RejectsInvalidNames(string name) =>
        Assert.Throws<EditException>(() => ProjectEditor.SetMeasurement(new Project(), name, 1));

    [Fact]
    public void RejectsInvalidFormula() =>
        Assert.Throws<EditException>(() => ProjectEditor.SetPoint(TestProjects.Skirt(), "front", "X", "1 +", "0"));

    [Fact]
    public void RenamePointUpdatesReferences()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddPiece(p, "Back", id: "back");
        ProjectEditor.SetPoint(p, "back", "Q", "front.B.x", "0");
        ProjectEditor.RenamePoint(p, "front", "B", "Waist");
        var front = p.FindPiece("front")!;
        Assert.Equal("Waist.x", front.FindPoint("C")!.X);
        Assert.Equal("front.Waist.x", p.FindPiece("back")!.FindPoint("Q")!.X);
        Assert.Contains(front.Outline, s => s.From == "Waist");
        Assert.Empty(ProjectEvaluator.Evaluate(p).Pieces[0].Errors);
    }

    [Fact]
    public void RemovePointRemovesSegments()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.RemovePoint(p, "front", "A");
        var piece = p.FindPiece("front")!;
        Assert.Equal(2, piece.Outline.Count);
        Assert.Empty(piece.Grainline);
    }

    [Fact]
    public void RemovePieceCleansDependents()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, "front", "0", "0", "0", "20");
        ProjectEditor.RemovePiece(p, "Front");
        Assert.Empty(p.Pieces);
        Assert.Empty(p.Accessories);
    }

    [Fact]
    public void SettingsRecentList()
    {
        var s = new AppSettings();
        for (var i = 0; i < 20; i++) s.AddRecent($"/tmp/p{i}.swcad", $"P{i}");
        s.AddRecent("/tmp/p3.swcad", "P3");
        Assert.Equal(15, s.RecentProjects.Count);
        Assert.Equal("P3", s.RecentProjects[0].Name);
        Assert.Single(s.RecentProjects, r => r.Name == "P3");
    }

    [Fact]
    public void ExportsSvg()
    {
        var ev = ProjectEvaluator.Evaluate(TestProjects.Skirt());
        var svg = SvgExporter.ToSvg(PatternRenderer.Render(ev, new RenderOptions { Title = "Skirt" }));
        Assert.StartsWith("<svg", svg);
        Assert.Contains("polygon", svg);
        Assert.Contains("Front", svg);
    }

    [Fact]
    public void ExportsTiledPdf()
    {
        var p = TestProjects.Skirt();
        p.Pieces[0].Notches.Add("B");
        var ev = ProjectEvaluator.Evaluate(p);
        var doc = PrintExporter.Export(ev, new PrintOptions { Language = "pl", ProfileName = "Łukasz" });
        // 24 x 62 cm cut piece on A4 (19 x 27.7 usable): turned a quarter it needs 4 x 1 sheets instead of 2 x 3, + cover
        Assert.Equal(1 + 4, doc.Pages.Count);
        var bytes = doc.ToBytes();
        var text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("%%EOF", text);
        Assert.Contains("/aogonek", text);
    }

    [Fact]
    public void PlotterExportIsSinglePage()
    {
        var ev = ProjectEvaluator.Evaluate(TestProjects.Skirt());
        var doc = PrintExporter.Export(ev, new PrintOptions { Paper = PaperSize.Plotter });
        Assert.Single(doc.Pages);
        Assert.True(doc.Pages[0].Width > 24 * PrintExporter.PtPerCm);
    }

    [Fact]
    public void SampleLibraryHasValidProjectsMostlyMenswear()
    {
        var samples = SampleLibrary.List();
        Assert.Equal(29, samples.Count);
        Assert.True(samples.Count(s => s.Audience == "men") >= 16);
        foreach (var info in samples)
        {
            var project = SampleLibrary.Load(info.Id);
            var ev = ProjectEvaluator.Evaluate(project);
            Assert.Empty(ev.AllErrors);
            Assert.NotEmpty(project.Instructions);
            Assert.All(ev.Pieces, p => Assert.True(p.IsValid, info.Id + ": " + p.Source.Name));
        }
    }

    [Fact]
    public void SampleInstructionsUseEveryPieceAndSeam()
    {
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            foreach (var piece in p.Pieces)
                Assert.True(p.Instructions.Any(s => s.Pieces.Contains(piece.Id)), $"{info.Id}: no step uses {piece.Name}");
            foreach (var seam in p.Seams)
                Assert.True(p.Instructions.Any(s => s.Seams.Contains(seam.Id)), $"{info.Id}: no step sews {seam.Name}");
        }
    }

    [Fact]
    public void SamplesRenderIn3D()
    {
        foreach (var id in new[] { "mens-shirt", "mens-jeans", "kids-rocket-tee" })
        {
            var png = Rendering.GarmentRenderer.RenderPng(SampleLibrary.Load(id), 120, 150, 30);
            Assert.True(png.Length > 1000);
        }
    }

    [Fact]
    public void CuttingLayoutPlacesEveryCopyWithinTheFabricWidth()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-shirt"));
        var layouts = CuttingLayout.Compute(ev, allowFold: false);
        Assert.Equal(2, layouts.Count); // oxford and interfacing
        var oxford = layouts.Single(l => l.Material.Id == "oxford");
        var expected = ev.Pieces.Where(p => p.Source.MaterialId == "oxford").Sum(p => p.Source.CutCount);
        Assert.Equal(expected, oxford.Pieces.Count);
        Assert.All(oxford.Pieces, p => Assert.True(p.Box.Right <= oxford.FabricWidth + 0.01));
        Assert.InRange(oxford.BuyLength, 100, 300);
        Assert.All(oxford.Pieces, p => Assert.True(p.Box.X >= CuttingLayout.Selvedge - 0.01));
        // pieces are nested by their outlines: no outline reaches into another one
        var outlines = oxford.Pieces.Select(p => p.Outlines()).ToList();
        for (var i = 0; i < outlines.Count; i++)
            for (var j = i + 1; j < outlines.Count; j++)
                foreach (var a in outlines[i])
                    foreach (var b in outlines[j])
                    {
                        Assert.DoesNotContain(a, pt => SewingCAD.Core.Geometry.Polygon.Contains(b, pt));
                        Assert.DoesNotContain(b, pt => SewingCAD.Core.Geometry.Polygon.Contains(a, pt));
                    }
    }

    [Fact]
    public void NestedLayoutNeedsLessFabricThanBoundingBoxes()
    {
        // trouser legs interlock: four legs of the jeans fit side by side instead of in two rows
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-jeans"));
        var denim = CuttingLayout.Compute(ev, allowFold: false)[0];
        var boxArea = denim.Pieces.Sum(p => p.Box.Width * p.Box.Height);
        Assert.True(denim.BuyLength <= 170, $"jeans need {denim.BuyLength} cm");
        Assert.True(denim.Efficiency > 0.55, $"efficiency {denim.Efficiency:P0}");
        Assert.True(boxArea > denim.Efficiency * denim.FabricWidth * denim.Length);
    }

    [Fact]
    public void NestedSizesDrawEverySizeAndGrowOutwards()
    {
        var project = SampleLibrary.Load("mens-shirt");
        var sizes = NestedSizes.Evaluate(project);
        Assert.Equal(project.Profiles.Count, sizes.Count);
        var drawing = NestedSizes.Render(sizes);
        // one closed cut line per size and piece
        var pieces = sizes[0].Project.Pieces.Count(p => p.CutLine.Count >= 3);
        for (var i = 0; i < sizes.Count; i++)
        {
            var color = NestedSizes.StyleOf(i).Color;
            Assert.Equal(pieces, drawing.Items.OfType<PolylinePrimitive>().Count(x => x.Closed && x.Color == color));
        }
        // bigger sizes have bigger pieces
        var front = sizes.Select(s => s.Project.Pieces[0].Area).ToList();
        Assert.Equal(front.OrderBy(a => a), front);
        var pdf = PrintExporter.Export(sizes[0].Project, new PrintOptions { NestedSizes = sizes });
        Assert.True(pdf.Pages.Count > 2);
    }

    [Fact]
    public void NappedFabricIsNotTurned()
    {
        var project = SampleLibrary.Load("mens-chinos");
        project.Materials[0].Fabric = FabricTypes.Corduroy;
        var layout = CuttingLayout.Compute(ProjectEvaluator.Evaluate(project))[0];
        Assert.DoesNotContain(layout.Pieces, p => p.Rotated);
    }

    [Fact]
    public void BookletContainsCoverPlanAndSteps()
    {
        var project = SampleLibrary.Load("mens-tshirt");
        var ev = ProjectEvaluator.Evaluate(project);
        var doc = BookletExporter.Export(ev, new BookletOptions { Language = "pl", Illustrations = false });
        Assert.True(doc.Pages.Count >= 3);
        var bytes = doc.ToBytes();
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        var bom = BillOfMaterials.Compute(ev);
        Assert.Equal(3, bom.Fabrics.Count); // jersey, rib and the interfacing tape of the shoulders
        Assert.Contains(bom.Notions, n => n.Type == "label");
    }

    [Fact]
    public void PdfEmbedsImages()
    {
        var doc = new PdfDocument();
        var img = new Rendering.RasterImage(4, 3);
        doc.AddPage(100, 100).Image(PdfImage.FromRaster(img), 10, 10, 40, 30);
        var text = Encoding.Latin1.GetString(doc.ToBytes());
        Assert.Contains("/Subtype /Image", text);
        Assert.Contains("/Im0 Do", text);
    }
}
