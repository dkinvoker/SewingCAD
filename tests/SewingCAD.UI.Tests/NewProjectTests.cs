using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

public class NewProjectTests
{
    [AvaloniaFact]
    public void ANewProjectAsksForWhom()
    {
        var (window, vm, _) = Open("pl");
        vm.People.People.Add(new Person { Id = "ania", Name = "Ania", Values = new() { ["waist"] = 71, ["height"] = 168, ["hip"] = 97 } });
        vm.People.Save();
        vm.AskNewProject();
        Dispatcher.UIThread.RunJobs();
        Screenshots.Save(window, "new-project");
        var page = vm.NewProjectPage!;
        Assert.Equal("40", page.Sizes.Single(s => s.IsChosen).Name);
        page.Audiences[2].ChooseCommand.Execute(null);
        page.Sizes.Single(s => s.Name == "116").ChooseCommand.Execute(null);
        page.Sizes.Single(s => s.Name == "116").ChooseCommand.Execute(null); // a second click does not release it
        page.CreateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.NewProjectPage);
        var project = vm.Editor!.Project;
        Assert.Equal(("kids", "116"), (project.Audience, project.ActiveProfile));
        Assert.Equal(55.5, project.Measurements.Single(m => m.Name == "talia").Value);

        vm.AskNewProject();
        page = vm.NewProjectPage!;
        page.People.Single(p => p.Label == "Ania").ChooseCommand.Execute(null);
        Assert.False(page.HasSizes);
        page.CreateCommand.Execute(null);
        Assert.Equal("Ania", vm.Editor!.SewingFor);
        Assert.Equal("women", vm.Editor.Project.Audience);

        // Escape: the open project stays
        var open = vm.Editor;
        vm.AskNewProject();
        Dispatcher.UIThread.RunJobs();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Null(vm.NewProjectPage);
        Assert.Same(open, vm.Editor);
        open.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void InstructionsCanBeCompleted()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-wide-trousers");
        var ed = vm.Editor!;
        var first = ed.Project.Seams[0].Id;
        var title = ed.Project.Instructions[0].Title;
        ed.Apply(p => p.Instructions.RemoveAll(s => s.Seams.Contains(first)));
        ed.SelectedTabIndex = 2;
        ed.EditInstructions = true;
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, "CompleteStepsButton");
        Assert.True(button.IsEffectivelyVisible);
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Screenshots.Save(window, "complete-steps");
        Assert.Contains(ed.Project.Instructions, s => s.Seams.Contains(first));
        Assert.Equal(title, ed.Project.Instructions[0].Title);
        Assert.True(InstructionDraft.IsComplete(ed.Project, true));
        var count = ed.Steps.Count;
        button.Command!.Execute(null);
        Assert.Equal(count, ed.Steps.Count);
        Assert.StartsWith("Niczego nie brakuje", ed.Status);
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void TheStyleOfASkirtHasItsLengthAndNoRadius()
    {
        var p = ProjectTemplates.Blank(true, "women");
        using (SewingCAD.Core.Localization.CoreText.Use("pl")) BlockLibrary.Insert(p, "skirt");
        Assert.Equal("Długość spódnicy od talii", StyleSettings.LabelOf(StyleSettings.Of(p)[0].Variable));
        Assert.DoesNotContain(StyleSettings.Of(SampleLibrary.Load("womens-half-circle-skirt")), s => s.Variable.Description.Contains("romień"));
        Assert.DoesNotContain(StyleSettings.Of(SampleLibrary.Load("womens-leggings")), s => s.Variable.Description.StartsWith("Długość pasa"));
    }

    [AvaloniaFact]
    public void AHalfWidthIsShownWhole()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-wide-trousers");
        var ed = vm.Editor!;
        var row = ed.StyleRows.Single(r => r.Label == "Szerokość przodu u dołu");
        double Half() => ed.Evaluated.Values["połDołu"];
        var was = Half();
        Assert.Equal(2 * was, double.Parse(row.Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture), 0.06);
        row.Value = "40";
        Assert.Equal(20, Half(), 0.06);
        Assert.Equal("Width of the front at the hem", StyleSettings.LabelOf(new Variable { Description = "Half width of the front at the hem" }));
        ed.IsDirty = false;
        window.Close();
    }
}
