using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.IO;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Following the instructions: reading view, "Szyję to", ticks, shopping list, shrinkage.</summary>
public class SewingViewTests
{
    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void InstructionsOpenForReadingAndCanBeEdited()
    {
        var (window, vm, _) = Open();
        vm.OpenSample("tote-bag");
        var editor = vm.Editor!;
        editor.SelectedTabIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<ScrollViewer>(window, "ReadingScroll").IsVisible);
        Assert.False(Find<Grid>(window, "StepEditorGrid").IsVisible);
        Assert.Equal(editor.Steps.Count, Find<ItemsControl>(window, "ReadingList").ItemCount);
        Find<Avalonia.Controls.Primitives.ToggleButton>(window, "EditStepsToggle").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Grid>(window, "StepEditorGrid").IsVisible);
        Assert.False(Find<ScrollViewer>(window, "ReadingScroll").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void TicksArePersonalAndSurviveARestart()
    {
        GarmentView.Synchronous = true;
        var settings = Screenshots.TempSettings();
        try
        {
            var vm = new MainViewModel(new FakeDialogs(), settings) { Language = "pl" };
            var window = new MainWindow { DataContext = vm, Width = 1000, Height = 640 };
            window.Show();
            vm.SewAlong("tote-bag");
            Dispatcher.UIThread.RunJobs();
            var editor = vm.Editor!;
            Assert.True(editor.IsSewing);
            var view = window.GetVisualDescendants().OfType<SewView>().Single();
            Assert.Equal(0, editor.SelectedStepIndex);

            Press(window, Key.Right, PhysicalKey.ArrowRight);
            Assert.Equal(1, editor.SelectedStepIndex);
            Press(window, Key.Left, PhysicalKey.ArrowLeft);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Assert.Equal(1, editor.SelectedStepIndex);
            Assert.True(editor.Steps[0].IsDone);
            Assert.False(editor.IsDirty);
            Assert.False(editor.CanUndo);
            Screenshots.Save(window, "sew-along");

            Press(window, Key.Escape, PhysicalKey.Escape);
            Assert.False(editor.IsSewing);
            Assert.Empty(window.GetVisualDescendants().OfType<SewView>());
            window.Close();

            var again = new MainViewModel(new FakeDialogs(), settings) { Language = "pl" };
            again.SewAlong("tote-bag");
            Assert.True(again.Editor!.Steps[0].IsDone);
            // goes on where it stopped
            Assert.Equal(1, again.Editor.SelectedStepIndex);

            // saving the sample as an own file takes the ticks along
            var file = Path.Combine(Path.GetDirectoryName(settings)!, "torba.swcad");
            Assert.True(again.Editor.SaveTo(file, overwrite: true));
            var third = new MainViewModel(new FakeDialogs(), settings);
            Assert.True(third.OpenFile(file));
            Assert.True(third.Editor!.Steps[0].IsDone);
            Assert.DoesNotContain("done", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
        }
        finally { GarmentView.Synchronous = false; }
    }

    [AvaloniaFact]
    public void ShoppingListIsCopiedAndCountsShrinkage()
    {
        var (window, vm, dialogs) = Open("pl");
        vm.OpenSample("tote-bag");
        var editor = vm.Editor!;
        var before = SewingCAD.Core.Export.CuttingLayout.Compute(editor.Evaluated)[0].BuyLength;
        Assert.DoesNotContain("skurcz", editor.ShoppingListText());
        editor.Materials[0].Shrinkage = "20";
        var after = SewingCAD.Core.Export.CuttingLayout.Compute(editor.Evaluated)[0].BuyLength;
        Assert.True(after > before, $"{before} -> {after}");
        Assert.Contains("skurcz", editor.FabricUsage);
        editor.CopyShoppingListCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(editor.Project.Materials[0].Name, dialogs.Clipboard);
        Assert.Contains("w tym 20% na skurcz", dialogs.Clipboard);
        editor.IsDirty = false;
        window.Close();
    }
}
