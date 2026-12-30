using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Typing into the boxes of the editor with the keyboard, saving and exporting.</summary>
public class EditingTests
{
    private static TextBox Box<TRow>(MainWindow window, Func<TRow, bool> row, string text) where TRow : class =>
        window.GetVisualDescendants().OfType<TextBox>().First(b => b.DataContext is TRow r && row(r) && b.Text == text);

    private static void Type(MainWindow window, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers keys = RawInputModifiers.None)
    {
        window.KeyPress(key, keys, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static (MainWindow, MainViewModel, FakeDialogs, EditorViewModel, TextBox Waist) Measurements(string lang = "en")
    {
        var (window, vm, dialogs) = Open(lang);
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        editor.Points.First(p => p.Name == "B").X = lang == "pl" ? "talia/2" : "waist/2";
        editor.SideTabIndex = 1;
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs, editor, Box<MeasurementRow>(window, r => r.Name is "waist" or "talia", "86"));
    }

    private static double Waist(EditorViewModel e) => e.Project.Measurements.First(m => m.Name is "waist" or "talia").Value;

    [AvaloniaFact]
    public void EnterTakesOverTheTypedValue()
    {
        var (window, _, _, editor, box) = Measurements();
        Type(window, box, "90,5");
        Assert.Equal(86, Waist(editor));
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(90.5, Waist(editor));
        Assert.Equal("90.5", box.Text);
        Assert.Equal(45.25, editor.CurrentEvaluated!.Points["B"].X, 3);
        Assert.True(box.IsFocused);
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void ValueInTheFocusedBoxIsSavedPrintedAndKeptOnTabChange()
    {
        var (window, _, dialogs, editor, box) = Measurements();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".swcad");
        dialogs.NextSave = path;
        Type(window, box, "91");
        Press(window, Key.S, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(91, Waist(new EditorViewModel(editor.Main, ProjectSerializer.Load(path), null)));
        Assert.False(editor.IsDirty);

        Type(window, box, "92");
        Press(window, Key.P, PhysicalKey.P, RawInputModifiers.Control);
        Assert.Equal(92, Waist(editor));
        // the print dialog is ready for Enter
        Assert.NotNull(editor.PrintPage);
        Press(window, Key.Enter, PhysicalKey.Enter);
        for (var i = 0; i < 500 && editor.PrintPage != null; i++)
        {
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Single(dialogs.Opened);

        Type(window, box, "93");
        Press(window, Key.D4, PhysicalKey.Digit4, RawInputModifiers.Control);
        Assert.Equal(3, editor.SelectedTabIndex);
        Assert.Equal(93, Waist(editor));
        editor.IsDirty = false;
        File.Delete(path);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ValueInTheFocusedBoxCountsAsAnUnsavedChange()
    {
        var (window, vm, dialogs, editor, box) = Measurements();
        editor.IsDirty = false;
        Type(window, box, "94");
        dialogs.NextAskSave = null;
        await vm.GoHome();
        Assert.Equal(1, dialogs.AskSaveCount);
        Assert.Equal(94, Waist(editor));
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void ImpossibleMeasurementsAreRefusedWithAReason()
    {
        var (window, _, _, editor, box) = Measurements("pl");
        var row = editor.Measurements.First(m => m.Name == "talia");
        foreach (var (text, message) in new[] { ("abc", "„abc” to nie jest liczba"), ("0", "większą od zera"), ("-50", "większą od zera"), ("99999", "za dużo") })
        {
            Type(window, box, text);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Assert.Equal(86, Waist(editor));
            Assert.Equal("86", box.Text);
            Assert.Contains(message, row.Problem);
            Assert.Contains("invalid", box.Classes);
        }
        // the same when leaving the box (the hips are not used in this pattern: shown on request)
        editor.ShowAllMeasurements = true;
        Dispatcher.UIThread.RunJobs();
        Type(window, box, "xyz");
        Box<MeasurementRow>(window, r => r.Name == "biodra", "100").Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("86", box.Text);
        Assert.Contains("xyz", row.Problem);

        // odd but possible (a doll?): accepted and pointed out
        Type(window, box, "860");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(860, Waist(editor));
        Assert.Contains("nietypowa", row.Problem);
        Assert.Equal((0, 3), (box.SelectionStart, box.SelectionEnd)); // ready to be typed over
        Screenshots.Save(window, "measurement-problem");
        Type(window, box, "87");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Null(row.Problem);
        Assert.DoesNotContain("invalid", box.Classes);
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void OneMistakeIsShownAtTheFieldThatCausesIt()
    {
        var (window, _, _, editor, _) = Measurements("pl");
        editor.Apply(p => ProjectEditor.SetVariable(p, "luz", "6"));
        editor.Points.First(p => p.Name == "C").Y = "luz * 5";
        Dispatcher.UIThread.RunJobs();
        var variable = Box<VariableRow>(window, _ => true, "6");
        Type(window, variable, "nic + 1");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Contains("invalid", variable.Classes);
        Assert.Contains("nic", (string)ToolTip.GetTip(variable)!);
        Assert.Single(editor.Errors);
        // the point is only a consequence
        Assert.False(editor.Points.First(p => p.Name == "C").HasYError);
        editor.Points.First(p => p.Name == "B").X = "nieznane";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("invalid", Box<PointRow>(window, r => r.Name == "B", "nieznane").Classes);
        Screenshots.Save(window, "formula-problem");
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void RefusedFormulaKeepsTheSelectionAndShowsTheOldText()
    {
        var (window, _, _, editor, _) = Measurements();
        editor.AddPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var piece = editor.SelectedPiece;
        var box = Box<PointRow>(window, r => r.Name == "C", "40");
        Type(window, box, "40 +");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Same(piece, editor.SelectedPiece);
        Assert.Equal("40", box.Text);
        Assert.True(editor.StatusIsError);
        Type(window, box, "max(2,5)");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.False(editor.StatusIsError);
        Assert.Contains("comma", editor.Status);
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void TypedCutCountIsSavedToo()
    {
        var (window, _, dialogs, editor, _) = Measurements();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".swcad");
        dialogs.NextSave = path;
        var number = window.GetVisualDescendants().OfType<NumericUpDown>().First(n => n.Value == 1 && n.Maximum == 20);
        Type(window, number.GetVisualDescendants().OfType<TextBox>().First(), "4");
        Press(window, Key.S, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(4, ProjectSerializer.Load(path).Pieces[0].CutCount);
        File.Delete(path);
        window.Close();
    }

    [AvaloniaFact]
    public void UnexpectedErrorDialogOpens()
    {
        var (window, _, _, editor, _) = Measurements("pl");
        var shown = ConfirmDialog.ShowErrorAsync(window, App.Localization.Loc.T("UnexpectedErrorKept"), new InvalidOperationException("boom").ToString());
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.OwnedWindows);
        Screenshots.Save((Window)dialog, "error-dialog");
        Click(dialog.GetVisualDescendants().OfType<Button>().First(b => b.IsDefault));
        Assert.True(shown.IsCompleted);
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public async Task ExportToAnOpenFileExplainsAndKeepsIt()
    {
        var (window, _, dialogs, editor, _) = Measurements("pl");
        var dir = Directory.CreateTempSubdirectory("sewingcad-export").FullName;
        dialogs.NextSave = Path.Combine(dir, "wykrój.pdf");
        File.WriteAllText(dialogs.NextSave, "old");
        using (new FileStream(dialogs.NextSave, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            foreach (var command in new[] { editor.ExportPdfCommand, editor.ExportSvgCommand, editor.ExportDxfCommand, editor.ExportProjectorCommand, editor.ExportBookletCommand, editor.SavePreviewImageCommand })
            {
                editor.Status = "";
                await command.ExecuteAsync(null);
                Assert.Equal("Plik wykrój.pdf jest otwarty w innym programie. Zamknij go i spróbuj ponownie.", editor.Status);
                Assert.True(editor.StatusIsError);
                Assert.False(editor.HasExportedFile);
            }
        }
        Assert.Equal("old", File.ReadAllText(dialogs.NextSave));
        await editor.ExportPdfCommand.ExecuteAsync(null);
        Assert.StartsWith("%PDF", File.ReadAllText(dialogs.NextSave));
        Assert.False(editor.StatusIsError);
        Assert.Single(Directory.GetFiles(dir)); // no temporary files left
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, "OpenFolderButton").IsVisible);
        Screenshots.Save(window, "exported");
        editor.OpenExportFolderCommand.Execute(null);
        Assert.Equal("folder of " + dialogs.NextSave, dialogs.Opened.Single());

        dialogs.NextSave = Path.Combine(dir, "missing", "x.svg");
        await editor.ExportSvgCommand.ExecuteAsync(null);
        Assert.True(editor.StatusIsError);
        editor.IsDirty = false;
        Directory.Delete(dir, true);
        window.Close();
    }

    [AvaloniaFact]
    public void EveryPrintoutIsANewFileAndAMissingViewerIsReported()
    {
        var (window, _, dialogs, editor, _) = Measurements();
        editor.PrintCommand.Execute(null);
        using (new FileStream(dialogs.Opened[0], FileMode.Open, FileAccess.Read, FileShare.None)) editor.PrintCommand.Execute(null);
        Assert.Equal(2, dialogs.Opened.Distinct().Count());
        Assert.False(editor.StatusIsError);
        dialogs.HasViewer = false;
        editor.PrintCommand.Execute(null);
        Assert.True(editor.StatusIsError);
        Assert.Contains(dialogs.Opened[2], editor.Status);
        Assert.True(editor.HasExportedFile);
        foreach (var f in dialogs.Opened) File.Delete(f);
        editor.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public async Task UnexpectedErrorKeepsTheWork()
    {
        var (window, vm, dialogs, editor, _) = Measurements();
        var stop = SewingCAD.App.App.CatchUnexpectedErrors(vm);
        Dispatcher.UIThread.Post(() => throw new InvalidOperationException("boom"));
        Dispatcher.UIThread.RunJobs();
        stop();
        Assert.Contains("put aside", Assert.Single(dialogs.Errors));
        Assert.Single(vm.Recovery.List());
        editor.IsDirty = false;
        await vm.ReportUnexpectedErrorAsync(new InvalidOperationException("boom"));
        Assert.DoesNotContain("put aside", dialogs.Errors[1]);
        window.Close();
    }
}
