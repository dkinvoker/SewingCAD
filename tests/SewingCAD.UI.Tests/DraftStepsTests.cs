using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SewingCAD.App.ViewModels;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

public class DraftStepsTests
{
    [AvaloniaFact]
    public void AProjectWithoutStepsOffersADraft()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("mens-shirt");
        var ed = vm.Editor!;
        ed.Apply(p => p.Instructions.Clear());
        ed.SelectedTabIndex = 2;
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, "DraftStepsButton");
        Assert.True(button.IsEffectivelyVisible);
        Screenshots.Save(window, "no-steps");
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(ed.HasSteps);
        Assert.True(ed.ShowStepEditor);
        Assert.False(button.IsEffectivelyVisible);
        Screenshots.Save(window, "draft-steps");
        ed.Undo();
        Assert.False(ed.HasSteps);
        ed.IsDirty = false;
        window.Close();
    }
}
