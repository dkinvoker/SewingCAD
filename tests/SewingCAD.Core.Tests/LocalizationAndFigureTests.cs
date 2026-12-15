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
        var old = CoreText.Language;
        try
        {
            CoreText.Language = "pl";
            var ex = Assert.ThrowsAny<Exception>(() => ProjectEditor.SetVariable(TestProjects.Skirt(), "1bad", "2"));
            Assert.Contains("Nieprawidłowa", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally { CoreText.Language = old; }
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
    public void RejectsNonImageData()
    {
        var p = TestProjects.Skirt();
        Assert.ThrowsAny<Exception>(() => ProjectEditor.AddImage(p, [1, 2, 3, 4], "x"));
    }
}
