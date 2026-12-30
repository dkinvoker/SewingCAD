using Avalonia.Headless.XUnit;
using SewingCAD.App.ViewModels;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Ticks belong to one project and to a step, not to a name.</summary>
public class ProgressTests
{
    private static EditorViewModel WithSteps(MainViewModel vm, params string[] titles)
    {
        vm.Content = new EditorViewModel(vm, Core.Editing.ProjectTemplates.Blank(true), null);
        var ed = vm.Editor!;
        ed.Apply(p => p.Instructions.AddRange(titles.Select(t => new Core.Model.InstructionStep { Title = t })));
        return ed;
    }

    private static string[] Done(EditorViewModel ed) => [.. ed.Project.Instructions.Where(ed.IsStepDone).Select(s => s.Title)];

    [AvaloniaFact]
    public void TicksStayWithTheirStep()
    {
        var (window, vm, _) = Open("pl");
        var ed = WithSteps(vm, "A", "B", "C");
        ed.SetStepDone(ed.Project.Instructions[1], true);
        ed.Apply(p => p.Instructions[1].Title = "B2");
        Assert.Equal(["B2"], Done(ed));
        ed.Undo();
        Assert.Equal(["B"], Done(ed));
        ed.Redo();
        Assert.Equal(["B2"], Done(ed));
        // moved, and given the title of another step
        ed.Apply(p => p.Instructions.Reverse());
        ed.Apply(p => p.Instructions[0].Title = "B2");
        Assert.False(ed.IsStepDone(ed.Project.Instructions[0]));
        Assert.True(ed.IsStepDone(ed.Project.Instructions[1]));
        ed.Undo();
        ed.Apply(p => p.Instructions.RemoveAt(1));
        Assert.Empty(Done(ed));
        ed.Undo();
        Assert.Equal(["B2"], Done(ed));
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public async Task NewProjectsDoNotShareTicksAndSavingKeepsThem()
    {
        var (window, vm, dialogs) = Open("pl");
        var first = WithSteps(vm, "A", "B");
        first.SetStepDone(first.Project.Instructions[0], true);
        var other = new EditorViewModel(vm, Core.Editing.ProjectTemplates.Blank(true), null);
        other.Apply(p => p.Instructions.Add(new Core.Model.InstructionStep { Title = "A" }));
        Assert.Equal(first.Project.Name, other.Project.Name);
        Assert.Empty(Done(other));

        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".swcad");
        dialogs.NextSave = file;
        Assert.True(await first.Save());
        Assert.Equal(["A"], Done(first));
        var again = new EditorViewModel(vm, Core.IO.ProjectSerializer.Load(file), file);
        Assert.Equal(["A"], Done(again));

        // started from the beginning: the backup of the progress file does not bring the ticks back
        again.ResetProgressCommand.Execute(null);
        Assert.Empty(Done(new EditorViewModel(vm, Core.IO.ProjectSerializer.Load(file), file)));
        first.IsDirty = false;
        File.Delete(file);
        window.Close();
    }
}
