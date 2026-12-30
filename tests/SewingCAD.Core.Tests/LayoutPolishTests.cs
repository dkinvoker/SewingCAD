using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class LayoutPolishTests
{
    [Fact]
    public void NotchStaysOnItsOwnEdgeBesideAWideCasing()
    {
        // a 4 cm casing on top, 1 cm at the sides; the notch is on the right side, 1.5 cm below the casing
        var piece = new EvaluatedPiece
        {
            Source = new Piece(),
            SeamLine = [new(0, 0), new(20, 0), new(20, 30), new(0, 30)],
            CutLine = [new(-1, -4), new(21, -4), new(21, 31), new(-1, 31)],
        };
        piece.Points["n"] = new(20, 1.5);
        var (from, to) = PatternRenderer.NotchLine(piece, "n")!.Value;
        Assert.Equal(21, from.X, 6);
        Assert.Equal(1.5, from.Y, 6);
        Assert.Equal(20.4, to.X, 6);
    }

    [Fact]
    public void BookletDescriptionLeavesOutFormulaNames()
    {
        var project = SampleLibrary.Load("mens-shirt");
        var name = project.Variables[0].Name;
        project.Description = $"# Koszula\n\nSzerokość z obwodu (`q = klatka/4`).\n\n## Parametry\n- `{name}` – luz,\n  dalszy ciąg,\n\n## Materiały\n- oxford";
        var text = BookletExporter.ForPaper(project);
        Assert.DoesNotContain("`", text);
        Assert.DoesNotContain("Parametry", text);
        Assert.DoesNotContain("dalszy", text);
        Assert.Contains("Szerokość z obwodu.", text);
        Assert.Contains("- oxford", text);
    }

    [Fact]
    public void CuttingPlanHasNoTallEmptyColumnBehindTheFold()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-shirt"));
        var layout = CuttingLayout.Compute(ev)[0];
        var figure = new StepFigure { Kind = FigureKinds.Cutting, MaterialId = layout.Material.Id };
        var drawing = FigureRenderer.Render(ev, figure, new FigureStyle { Language = "pl" });
        // only a pocket is cut from the single layer: the figure is not much taller than the folded half
        Assert.True(drawing.Bounds.Height < layout.FabricWidth * 0.9, $"{drawing.Bounds.Height} cm for a {layout.FabricWidth} cm fabric");
    }
}
