using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>The panel of the piece, the style block and the "Add…" menu.</summary>
public class PiecePanelTests
{
    private static (Window Window, EditorViewModel Editor) OpenPiece(string sample, string piece)
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample(sample);
        var ed = vm.Editor!;
        ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == piece);
        Dispatcher.UIThread.RunJobs();
        return (window, ed);
    }

    private static void Close(Window window, EditorViewModel ed)
    {
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void ThePanelKeepsItsControls()
    {
        var (window, ed) = OpenPiece("mens-shirt", "front");
        var edges = Find<ItemsControl>(window, "EdgesList");
        var points = Find<ItemsControl>(window, "PointsList");
        // closed cards have no boxes yet
        Assert.Empty(edges.GetVisualDescendants().OfType<ComboBox>());
        ed.SelectedEdgeIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(edges.GetVisualDescendants().OfType<ComboBox>());

        var before = points.GetVisualDescendants().OfType<TextBox>().ToHashSet();
        ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == "back");
        Dispatcher.UIThread.RunJobs();
        var after = points.GetVisualDescendants().OfType<TextBox>().ToList();
        Assert.All(after, b => Assert.Contains(b, before));
        // and they show the new piece
        Assert.Equal(ed.CurrentPiece!.Points.Where(p => !p.IsHidden).SelectMany(p => new[] { p.Name, p.X, p.Y }), after.Select(b => b.Text));

        ed.SelectedPiece!.SeamAllowance = "2";
        Dispatcher.UIThread.RunJobs();
        ed.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.All(points.GetVisualDescendants().OfType<TextBox>(), b => Assert.Contains(b, before));
        Close(window, ed);
    }

    [AvaloniaFact]
    public void TextTypedInAPointStaysWithItsPiece()
    {
        var (window, ed) = OpenPiece("mens-shirt", "front");
        var box = Find<ItemsControl>(window, "PointsList").GetVisualDescendants().OfType<TextBox>().ElementAt(1);
        var other = ProjectSerializer.Serialize(new() { Pieces = [ed.Pieces.Single(p => p.Model.Id == "back").Model] });
        box.Focus();
        box.Text = "0.25";
        ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == "back");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("0.25", ed.Project.FindPiece("front")!.Points[0].X);
        Assert.Equal(other, ProjectSerializer.Serialize(new() { Pieces = [ed.Project.FindPiece("back")!] }));
        Close(window, ed);
    }

    [AvaloniaFact]
    public async Task TheCanvasStaysWhereItIsWhenSomethingIsSelected()
    {
        var (window, ed) = OpenPiece("mens-shirt", "front");
        var canvas = Find<PatternCanvas>(window, "Canvas");
        Rect Place() { Dispatcher.UIThread.RunJobs(); return new Rect(canvas.TranslatePoint(default, window)!.Value, canvas.Bounds.Size); }
        var idle = Place();
        ed.SelectedEdgeIndex = 1;
        Assert.Equal(idle, Place());
        ed.SelectedEdgeIndex = -1;
        ed.SelectedPointName = "SH";
        Assert.Equal(idle, Place());
        // nor when the check in the background is done, at whatever moment, and puts its buttons in the status line
        ed.HasFitReport = false; // it may have come already
        idle = Place();
        await ed.CheckPatternAsync();
        Assert.True(ed.HasFitReport);
        Assert.Equal(idle, Place());
        Close(window, ed);
    }

    [AvaloniaFact]
    public void AddFindsTheEdgeOrSaysWhatIsMissing()
    {
        var (window, ed) = OpenPiece("mens-pajama-pants", "front");
        Assert.True(Find<Button>(window, "AddPartButton").IsEffectivelyVisible);
        ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == "Waistband"));
        Assert.Equal("W0", ed.CurrentPiece!.Outline[ed.SelectedEdgeIndex].From);
        var form = OpenForm(window, "Waistband");
        Assert.True(form.IsOpen);
        form.Hide();
        ed.SelectedEdgeIndex = -1;
        // where a facing goes has to be chosen
        ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == "Facing"));
        Assert.True(ed.StatusIsError);
        Assert.Equal(ed.L["NoEdgeForFacing"], ed.Status);
        // every part of the menu has its form
        foreach (var part in ed.AddParts) OpenForm(window, part.Id);
        Close(window, ed);
    }

    [AvaloniaFact]
    public void NewPiecesLieFreeAndTheirHelperPointsAreHidden()
    {
        var (window, ed) = OpenPiece("mens-pajama-pants", "front");
        ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == "Pocket"));
        ed.MakeSlantPocketCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        var places = ed.Evaluated.Pieces.Select(x => (x.Source.Name, Box: new Core.Geometry.Rect(x.Bounds.X + x.Source.LayoutX, x.Bounds.Y + x.Source.LayoutY, x.Bounds.Width, x.Bounds.Height))).ToList();
        Assert.True(places.Count > 3);
        for (var i = 0; i < places.Count; i++)
            foreach (var other in places.Skip(i + 1))
                Assert.False(places[i].Box.X < other.Box.Right && other.Box.X < places[i].Box.Right && places[i].Box.Y < other.Box.Bottom && other.Box.Y < places[i].Box.Bottom, $"{places[i].Name} lies on {other.Name}");

        ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == "front");
        Assert.True(ed.HasHiddenPoints);
        Assert.DoesNotContain(ed.ShownPoints, p => p.Model.IsHidden);
        ed.ShowHiddenPoints = true;
        Assert.Equal(ed.CurrentPiece!.Points.Count, ed.ShownPoints.Count);
        Close(window, ed);
    }

    [AvaloniaFact]
    public void StyleIsSetInCentimetres()
    {
        var (window, ed) = OpenPiece("womens-wide-trousers", "front");
        ed.SideTabIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var length = ed.StyleRows[0];
        Assert.StartsWith("Długość", length.Label);
        var (formula, value, bottom) = (length.Model.Formula, double.Parse(length.Value, System.Globalization.CultureInfo.InvariantCulture), ed.CurrentEvaluated!.Bounds.Height);
        length.Value = (value + 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(bottom + 3, ed.CurrentEvaluated!.Bounds.Height, 1);
        // it still follows the body
        Assert.False(FormulaMath.IsNumber(formula));
        Assert.Equal(FormulaMath.Shift(formula, 3), ed.StyleRows[0].Model.Formula);
        ed.StyleRows[0].LessCommand.Execute(null);
        Assert.Equal(bottom + 2, ed.CurrentEvaluated!.Bounds.Height, 1);
        ed.StyleRows[0].Value = "abc";
        Assert.True(ed.StatusIsError);
        Close(window, ed);
    }

    /// <summary>Every sample offers something, never an angle or a share, and every size survives one step longer.</summary>
    [AvaloniaFact]
    public void EverySampleHasASensibleStyle()
    {
        var lines = new List<string>();
        foreach (var sample in SampleLibrary.List())
        {
            var project = SampleLibrary.Load(sample.Id);
            var style = StyleSettings.Of(project);
            Assert.NotEmpty(style);
            lines.Add(sample.Id + ": " + string.Join(" | ", style.Select(s => $"{s.Rank} {s.Variable.Description} = {s.Variable.Formula}")));
            foreach (var (variable, _) in style)
            {
                Assert.DoesNotContain("kąt", variable.Description, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("współczynnik", variable.Description, StringComparison.OrdinalIgnoreCase);
            }
            var first = style[0].Variable;
            ProjectEditor.SetVariable(project, first.Name, FormulaMath.Shift(first.Formula, 1));
            foreach (var size in project.Profiles.Select(p => p.Name).Append(""))
            {
                project.ActiveProfile = size;
                Assert.Empty(ProjectEvaluator.Evaluate(project).AllErrors);
            }
        }
        if (Environment.GetEnvironmentVariable("SEWINGCAD_STYLES") is { Length: > 0 } file) File.WriteAllLines(file, lines);
    }

    [AvaloniaFact]
    public void OnlyTheMeasurementsOfThePatternAreShown()
    {
        var (window, ed) = OpenPiece("womens-wide-trousers", "front");
        Assert.DoesNotContain(ed.Measurements, m => m.IsShown && !m.IsUsed);
        Assert.True(ed.HasUnusedMeasurements);
        Assert.True(ed.Measurements.Single(m => m.Name == "talia").IsShown);
        ed.ShowAllMeasurements = true;
        Assert.All(ed.Measurements, m => Assert.True(m.IsShown));
        var people = new PeopleViewModel(ed.Main, _ => { }, project: ed.Project);
        people.AddCommand.Execute(null);
        Assert.True(people.MarksNeeded);
        Assert.Contains(people.Fields, f => f.IsNeeded);
        Assert.Contains(people.Fields, f => !f.IsNeeded);
        Close(window, ed);
    }

    [AvaloniaFact]
    public void ElasticAddedInTheAppHasAnEndAndALengthToCut()
    {
        var (window, ed) = OpenPiece("mens-tshirt", "front");
        ed.AddAccessoryCommand.Execute("elastic");
        var row = ed.Accessories[^1];
        Assert.True(row.IsCutToLength);
        Assert.NotNull(row.Model.X2);
        Assert.Contains("szerokość 1,2 cm, długość 15 cm", ed.ShoppingListText());
        row.CutLength = "talia - 5";
        Assert.Contains("szerokość 1,2 cm, długość 81 cm", ed.ShoppingListText());
        // a button that is turned into a cord gets an end too
        ed.AddAccessoryCommand.Execute("button");
        row = ed.Accessories[^1];
        Assert.False(row.IsCutToLength);
        row.Type = "drawstring";
        Assert.DoesNotContain(PatternCheck.Run(ed.Project), i => i.Kind == IssueKind.Notion);
        Assert.NotNull(row.Model.Y2);
        Close(window, ed);
    }
}
