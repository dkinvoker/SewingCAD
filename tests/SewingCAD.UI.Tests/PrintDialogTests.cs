using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.Export;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

public class PrintDialogTests
{
    private static async Task Settle(PrintViewModel page)
    {
        await page.Counting;
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task ItCountsTheSheetsOfWhatIsChosen()
    {
        var (window, vm, dialogs) = Open("pl");
        vm.OpenSample("mens-shirt");
        var ed = vm.Editor!;
        ed.ShowPrintCommand.Execute(null);
        var page = ed.PrintPage!;
        await Settle(page);
        var (portrait, landscape) = PrintExporter.SheetCounts(ed.Evaluated, new PrintOptions { Paper = ed.Paper, Language = "pl" });
        Assert.Contains(portrait.ToString(), page.PortraitText);
        Assert.Contains(landscape.ToString(), page.LandscapeText);
        Assert.Equal(landscape < portrait, page.IsLandscape);
        Assert.Equal(Math.Min(portrait, landscape), page.Layout!.Tiles.Count);
        Assert.Contains("100%", Find<TextBlock>(window, "PrintScaleNote").Text);

        // the other way of the paper
        page.IsLandscape = !page.IsLandscape;
        page.IsPortrait = !page.IsLandscape;
        Assert.Equal(page.IsLandscape ? landscape : portrait, page.Layout.Tiles.Count);

        // one small piece needs few sheets, and only it is in the file
        page.NoPiecesCommand.Execute(null);
        Assert.True(page.HasProblem);
        Assert.False(Find<Button>(window, "PrintNowButton").IsEffectivelyEnabled);
        page.Pieces.Single(p => p.Id == "pocket").IsChosen = true;
        await Settle(page);
        Assert.False(page.HasProblem);
        Assert.InRange(page.Layout!.Tiles.Count, 1, 2);

        // several sizes on one pattern
        foreach (var s in page.Sizes) s.IsChosen = s.Name is "S" or "XL";
        await Settle(page);
        Assert.False(page.HasProblem);
        foreach (var s in page.Sizes) s.IsChosen = false;
        Assert.True(page.HasProblem);
        page.Sizes.Single(s => s.Name == "L").IsChosen = true;
        await Settle(page);

        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        dialogs.NextSave = file;
        await page.SavePdfCommand.ExecuteAsync(null);
        Assert.Null(ed.PrintPage);
        var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file));
        // the cover and the sheets
        Assert.Equal(page.Layout!.Tiles.Count + 1, System.Text.RegularExpressions.Regex.Count(text, @"/Type\s*/Page\b"));
        File.Delete(file);
        // the dialog is not an edit
        Assert.False(ed.IsDirty);
        Assert.Equal("", ed.Project.ActiveProfile);
        window.Close();
    }

    [AvaloniaFact]
    public async Task EscapeClosesItAndKeysDoNotReachThePattern()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("mens-shirt");
        var ed = vm.Editor!;
        ed.SelectedPiece = ed.Pieces[0];
        ed.SelectedPointName = "SH";
        Dispatcher.UIThread.RunJobs();
        ed.ShowPrintCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, "PrintNowButton").IsFocused);
        var points = ed.CurrentPiece!.Points.Count;
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        window.KeyPress(Key.D4, RawInputModifiers.Control, PhysicalKey.Digit4, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(points, ed.CurrentPiece.Points.Count);
        Assert.Equal(0, ed.SelectedTabIndex);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(ed.PrintPage);
        Assert.Empty(window.GetVisualDescendants().OfType<PrintView>());
        ed.ShowPrint();
        ed.PrintPage!.PaperIndex = ed.PrintPage.PaperNames.Count - 1;
        await Settle(ed.PrintPage);
        Assert.False(ed.PrintPage.IsTiled);
        Assert.False(ed.PrintPage.HasMap);
        Assert.True(ed.PrintPage.CanPrint);
        ed.IsDirty = false;
        window.Close();
    }
}
