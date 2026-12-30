using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class LocalizationAndFigureTests
{
    [Fact]
    public void RenameRewritesFormulasAndInstructionCode()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddInstruction(p, "Cut", "Width is `waist/4`, waistline stays", ["front"]);
        Renaming.RenameName(p, "waist", "talia");
        Assert.Contains(p.Measurements, m => m.Name == "talia");
        Assert.Contains(p.Variables, v => v.Formula == "talia/4 + ease");
        Assert.Contains("`talia/4`", p.Instructions[0].Body);
        Assert.Contains("waistline", p.Instructions[0].Body);
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
    }

    [Fact]
    public void LocalizerTranslatesBothWays()
    {
        var p = TestProjects.Skirt();
        Assert.True(NameLocalizer.Localize(p, "pl") > 0);
        Assert.Contains(p.Measurements, m => m.Name == "talia");
        Assert.Contains(p.Variables, v => v.Name == "luz");
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        NameLocalizer.Localize(p, "en");
        Assert.Contains(p.Measurements, m => m.Name == "waist");
    }

    [Fact]
    public void PolishIdentifiersEvaluate()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.SetVariable(p, "szerokośćDołu", "waist/2 + 3");
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
    }

    [Fact]
    public void CoreMessagesFollowLanguage()
    {
        using var language = CoreText.Use("pl");
        var ex = Assert.ThrowsAny<Exception>(() => ProjectEditor.SetVariable(TestProjects.Skirt(), "1bad", "2"));
        Assert.Contains("Nieprawidłowa", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheLanguageOfOneOperationDoesNotLeakIntoAnother()
    {
        using var english = CoreText.Use("en");
        var inside = new TaskCompletionSource();
        var checkedOutside = new TaskCompletionSource();
        var polish = Task.Run(async () =>
        {
            using var _ = CoreText.Use("pl");
            inside.SetResult();
            await checkedOutside.Task;
            return CoreText.Language;
        }, TestContext.Current.CancellationToken);
        await inside.Task;
        Assert.Equal("en", CoreText.Language);
        checkedOutside.SetResult();
        Assert.Equal("pl", await polish);
        Assert.Equal("en", CoreText.Language);
    }

    [Fact]
    public void FiguresRenderAndRoundTrip()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddInstruction(p, "Hem", "Fold twice", ["front"]);
        var ev = ProjectEvaluator.Evaluate(p);
        ProjectEditor.AddFigure(p, 0, FigureFactory.ForPieces(p, ["front"]));
        ProjectEditor.AddFigure(p, 0, FigureFactory.Section(SectionTypes.DoubleFoldHem));
        ProjectEditor.AddFigure(p, 0, FigureFactory.Machine("zigzag", 2, 4, "80/12"));
        ProjectEditor.AddFigure(p, 0, FigureFactory.Cutting());
        foreach (var f in p.Instructions[0].Figures)
            Assert.NotEmpty(FigureRenderer.Render(ev, f).Items);
        var back = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        Assert.Equal(4, back.Instructions[0].Figures.Count);
        Assert.Equal(SectionTypes.DoubleFoldHem, back.Instructions[0].Figures[1].Section);
        Assert.NotEmpty(BookletExporter.Export(ProjectEvaluator.Evaluate(back)).Pages);
    }

    [Fact]
    public void BookletKeepsWrappedListItemsTogetherAndAlignsTables()
    {
        var lines = BookletExporter.MarkdownLines("1. Sew the side\n   and press.\n2. Turn.\n\n> Tip one\n> goes on.\n\n| a | b |\n|---|---|\n| long cell | 2 |\nAfter");
        Assert.Equal(["Sew the side and press.", "Turn.", "Tip one goes on.", "", "", "After"], lines.Select(l => l.Text));
        Assert.Equal(["long cell", "2"], lines[4].Cells!);
        Assert.Equal(lines[3].Columns, lines[4].Columns);
        Assert.True(lines[4].Columns![1] > PdfText.MeasureWidth("long cell", lines[4].Size));
    }

    [Fact]
    public void DiagramsShowDartsAndEmbroidery()
    {
        var p = SampleLibrary.Load("womens-shift-dress");
        var front = p.Pieces.First(x => x.InternalLines.Count > 0);
        int Items() => FigureRenderer.Render(ProjectEvaluator.Evaluate(p), FigureFactory.ForPieces(p, [front.Id])).Items.Count;
        p.Embroideries.Clear();
        var before = Items();
        front.InternalLines.RemoveAt(0);
        Assert.Equal(before - 1, Items());
        p.Embroideries.Add(new Embroidery { PieceId = front.Id, Strokes = [new EmbroideryStroke { Points = [5, 40, 8, 44], Color = "#FF0000" }] });
        Assert.Equal(before, Items());
    }

    [Fact]
    public void RejectsNonImageData()
    {
        var p = TestProjects.Skirt();
        Assert.ThrowsAny<Exception>(() => ProjectEditor.AddImage(p, [1, 2, 3, 4], "x"));
    }
}
