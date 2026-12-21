using SewingCAD.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;

namespace SewingCAD.UI.Tests;

public class UiTests
{
    private static (MainWindow Window, MainViewModel Vm, FakeDialogs Dialogs) Open(string lang = "en")
    {
        var dialogs = new FakeDialogs();
        var vm = new MainViewModel(dialogs, Screenshots.TempSettings()) { Language = lang };
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new InvalidOperationException($"Control '{name}' not found");

    private static void Check(RadioButton b)
    {
        b.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Button b)
    {
        if (b.Command != null) b.Command.Execute(b.CommandParameter);
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void StartPageShowsActionsAndSamples()
    {
        var (window, vm, _) = Open();
        Assert.IsType<StartViewModel>(vm.Content);
        Assert.Equal("New project", Find<Button>(window, "NewButton").Content);
        Screenshots.Save(window, "start-page-en");
        window.Close();
    }

    [AvaloniaFact]
    public void LanguageSwitchUpdatesUi()
    {
        var (window, vm, _) = Open();
        Check(Find<RadioButton>(window, "LangPl"));
        Assert.Equal("pl", Loc.Instance.Language);
        Assert.Equal("Nowy projekt", Find<Button>(window, "NewButton").Content);
        Screenshots.Save(window, "start-page-pl");
        Check(Find<RadioButton>(window, "LangEn"));
        Assert.Equal("New project", Find<Button>(window, "NewButton").Content);
        Assert.True(Find<RadioButton>(window, "LangEn").IsChecked);
        Assert.False(Find<RadioButton>(window, "LangPl").IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void DarkThemeIsAppliedAndRemembered()
    {
        var (window, vm, _) = Open();
        try
        {
            Check(Find<RadioButton>(window, "ThemeDark"));
            Assert.Equal("Dark", vm.Settings.Theme);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, Avalonia.Application.Current!.ActualThemeVariant);
            Assert.True(window.TryFindResource("SurfaceBrush", window.ActualThemeVariant, out var surface));
            Assert.Equal(Avalonia.Media.Color.Parse("#22252C"), ((Avalonia.Media.ISolidColorBrush)surface!).Color);
            vm.ToggleThemeCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Light", vm.Settings.Theme);
            Assert.True(Find<RadioButton>(window, "ThemeLight").IsChecked);
        }
        finally
        {
            vm.Theme = "Light";
            window.Close();
        }
    }

    [AvaloniaFact]
    public void NewProjectOpensEditorAndAddsPiece()
    {
        var (window, vm, _) = Open();
        Click(Find<Button>(window, "NewButton"));
        var editor = Assert.IsType<EditorViewModel>(vm.Content);
        Assert.Empty(editor.Project.Pieces);

        Click(Find<Button>(window, "AddPieceButton"));
        Assert.Single(editor.Project.Pieces);
        Assert.Equal(editor.Pieces[0], editor.SelectedPiece);
        Assert.Equal(6, editor.Points.Count); // A B C D + grainline points
        Assert.Empty(editor.Errors);

        var canvas = Find<PatternCanvas>(window, "Canvas");
        Assert.True(canvas.Bounds.Width > 100);
        Screenshots.Save(window, "editor-new-piece");
        window.Close();
    }

    [AvaloniaFact]
    public void EditingPointFormulaRedrawsAndUndoRestores()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        Dispatcher.UIThread.RunJobs();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var pointB = editor.Points.First(p => p.Name == "B");
        pointB.X = "waist/2";
        Assert.Equal("waist/2", editor.Project.Pieces[0].FindPoint("B")!.X);
        Assert.Equal(43, editor.CurrentEvaluated!.Points["B"].X, 3);
        Assert.True(editor.IsDirty);

        editor.Undo();
        Assert.Equal("30", editor.Project.Pieces[0].FindPoint("B")!.X);
        editor.Redo();
        Assert.Equal("waist/2", editor.Project.Pieces[0].FindPoint("B")!.X);
        window.Close();
    }

    [AvaloniaFact]
    public void InvalidFormulaShowsStatusAndKeepsModel()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        editor.Points.First(p => p.Name == "C").Y = "40 +";
        Assert.Equal("40", editor.Project.Pieces[0].FindPoint("C")!.Y);
        Assert.False(string.IsNullOrEmpty(editor.Status));
        window.Close();
    }

    [AvaloniaFact]
    public void ProfilesChangeEvaluatedGeometry()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        editor.Points.First(p => p.Name == "B").X = "waist/4";
        editor.NewProfileName = "Big";
        editor.AddProfileCommand.Execute(null);
        Assert.Equal("Big", editor.ActiveProfile);
        editor.Measurements.First(m => m.Name == "waist").Value = "120";
        Assert.Equal(30, editor.CurrentEvaluated!.Points["B"].X, 3);
        editor.ActiveProfile = Loc.T("DefaultMeasurements");
        Assert.Equal(21.5, editor.CurrentEvaluated!.Points["B"].X, 3);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SaveAndReopenProject()
    {
        var (window, vm, dialogs) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.ProjectName = "Round trip";
        editor.AddPieceCommand.Execute(null);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".swcad");
        dialogs.NextSave = path;
        Assert.True(await editor.Save());
        Assert.False(editor.IsDirty);
        Assert.True(File.Exists(path));

        vm.GoHome();
        Assert.Contains(vm.Start.Recent, r => r.Path == Path.GetFullPath(path));
        Assert.True(vm.OpenFile(path));
        Assert.Equal("Round trip", vm.Editor!.Project.Name);
        File.Delete(path);
        window.Close();
    }

    [AvaloniaFact]
    public async Task LeavingUnsavedProjectAsksFirst()
    {
        var (window, vm, dialogs) = Open();
        await vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        Assert.True(editor.IsDirty);

        dialogs.NextAskSave = null; // cancel: stay in the editor
        await vm.GoHome();
        Assert.Same(editor, vm.Content);
        await vm.NewProject();
        Assert.Same(editor, vm.Content);
        Assert.Equal(2, dialogs.AskSaveCount);

        dialogs.NextAskSave = false; // don't save: leave
        await vm.GoHome();
        Assert.IsType<StartViewModel>(vm.Content);
        window.Close();
    }

    [AvaloniaFact]
    public async Task UnsavedWorkIsRecoveredAfterACrash()
    {
        var settings = Screenshots.TempSettings();
        var crashed = new MainViewModel(new FakeDialogs(), settings) { Language = "en" };
        await crashed.NewProject();
        crashed.Editor!.ProjectName = "Lost waistcoat";
        crashed.Editor.AddPieceCommand.Execute(null);
        crashed.WriteRecovery();
        // the process dies here: nothing is closed or saved

        var window = new MainWindow();
        var vm = new MainViewModel(new FakeDialogs(), settings) { Language = "en" };
        window.DataContext = vm;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var item = Assert.Single(vm.Start.Recovered);
        Assert.Equal("Lost waistcoat", item.Name);
        Assert.True(Find<Border>(window, "RecoveredPanel").IsVisible);

        item.RestoreCommand.Execute(null);
        var editor = Assert.IsType<EditorViewModel>(vm.Content);
        Assert.Equal("Lost waistcoat", editor.Project.Name);
        Assert.True(editor.IsDirty);
        Assert.Single(editor.Pieces);

        // saving removes the recovery copy
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".swcad");
        Assert.True(editor.SaveTo(path));
        Assert.Empty(vm.Recovery.List());
        File.Delete(path);
        window.Close();
    }

    [AvaloniaFact]
    public void CanvasPointToolAddsPoint()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var canvas = Find<PatternCanvas>(window, "Canvas");
        editor.Tool = EditorTool.Point;
        var before = editor.Project.Pieces[0].Points.Count;
        var center = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before + 1, editor.Project.Pieces[0].Points.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void PenDrawsClosedOutlineWithCurve()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsEmptyProject);
        Assert.True(Find<Border>(window, "FirstSteps").IsVisible);
        editor.DrawNewPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Pen, editor.Tool);
        var canvas = Find<PatternCanvas>(window, "Canvas");
        Point At(double x, double y) => canvas.TranslatePoint(new Point(x, y), window)!.Value;
        void Tap(Point p)
        {
            window.MouseMove(p);
            window.MouseDown(p, MouseButton.Left);
            window.MouseUp(p, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Tap(At(200, 150));
        Tap(At(420, 150));
        // click and drag = smooth curve
        var c = At(420, 400);
        window.MouseMove(c);
        window.MouseDown(c, MouseButton.Left);
        window.MouseMove(c + new Point(60, 40));
        window.MouseUp(c + new Point(60, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Tap(At(200, 400));
        Tap(At(200, 150)); // back to the first point closes the outline
        var piece = editor.CurrentPiece!;
        Assert.Equal(4, piece.Outline.Count);
        Assert.Equal(piece.Outline[0].From, piece.Outline[^1].To);
        Assert.Equal(SegmentKind.Cubic, piece.Outline[1].Kind);
        Assert.Empty(editor.Evaluated.AllErrors);
        Assert.True(editor.Evaluated.Piece(piece.Id)!.SeamLine.Count > 4);
        Assert.False(editor.IsEmptyProject);
        window.Close();
    }

    [AvaloniaFact]
    public void BlockAndEdgeTools()
    {
        var (window, vm, _) = Open("pl");
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddBlockCommand.Execute("bodice-front");
        Dispatcher.UIThread.RunJobs();
        var piece = editor.CurrentPiece!;
        Assert.Equal("Przód korpusu", piece.Name);
        Assert.Empty(editor.Evaluated.AllErrors);
        var side = piece.Outline.FindIndex(s => s.From == "AP");
        editor.SelectedEdgeIndex = side;
        Assert.True(editor.SelectedEdgeIsLine);
        editor.CurveSelectedEdgeCommand.Execute(null);
        Assert.True(editor.SelectedEdgeIsCurve);
        editor.SplitSelectedEdgeCommand.Execute(null);
        Assert.NotNull(editor.SelectedPointName);
        Assert.Empty(editor.Evaluated.AllErrors);
        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.Equal(SegmentKind.Line, editor.CurrentPiece!.Outline[side].Kind);
        window.Close();
    }

    [AvaloniaFact]
    public void CanvasDragMovesPiece()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var canvas = Find<PatternCanvas>(window, "Canvas");
        canvas.ZoomToFit();
        var piece = editor.Project.Pieces[0];
        // middle of the piece (away from its points)
        var start = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2 + 3, canvas.Bounds.Height / 2 + 25), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(50, 0));
        window.MouseUp(start + new Point(50, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(piece.LayoutX > 0);
        window.Close();
    }

    [AvaloniaFact]
    public void InstructionsStepsCanBeAddedAndReordered()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddStepCommand.Execute(null);
        editor.AddStepCommand.Execute(null);
        Assert.Equal(2, editor.Steps.Count);
        editor.Steps[1].Title = "Second";
        editor.SelectedStep = editor.Steps[1];
        editor.MoveStepUpCommand.Execute(null);
        Assert.Equal("Second", editor.Project.Instructions[0].Title);
        editor.SelectedTabIndex = 2;
        Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public void SampleProjectsOpenWithoutErrors()
    {
        var (window, vm, _) = Open();
        foreach (var sample in SampleLibrary.List())
        {
            vm.OpenSample(sample.Id);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(vm.Editor!.Errors);
        }
        window.Close();
    }

    [AvaloniaFact]
    public void HoodDownIsOfferedOnlyForHoods()
    {
        var (window, vm, _) = Open();
        vm.OpenSample("mens-shirt");
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.Editor!.HasHood);
        vm.OpenSample("mens-hoodie");
        Dispatcher.UIThread.RunJobs();
        var editor = vm.Editor!;
        Assert.True(editor.HasHood);
        editor.HoodDown = true;
        Assert.True(editor.Project.Preview.HoodDown);
        Assert.True(editor.IsDirty);
        window.Close();
    }

    [AvaloniaFact]
    public void MarkdownViewRendersBlocks()
    {
        var blocks = MarkdownView.Parse("# Title\n\nSome **bold** text.\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |");
        Assert.Equal(5, blocks.Count);
    }

    [AvaloniaFact]
    public void BlankProjectHasStandardMeasurements()
    {
        var p = ProjectTemplates.Blank(polish: true);
        Assert.Contains(p.Measurements, m => m.Name == "talia");
        Assert.DoesNotContain(p.Measurements, m => m.Name == "waist");
        Assert.Equal("Nowy projekt", p.Name);
        var en = ProjectTemplates.Blank(polish: false);
        Assert.Contains(en.Measurements, m => m.Name == "waist");
    }

    [AvaloniaFact]
    public void PreviewTabRenders3DAndRotates()
    {
        GarmentView.Synchronous = true;
        try
        {
            var (window, vm, _) = Open();
            vm.NewProject();
            var editor = vm.Editor!;
            editor.AddPieceCommand.Execute(null);
            editor.SelectedTabIndex = 1;
            Dispatcher.UIThread.RunJobs();
            var view = Find<GarmentView>(window, "Garment");
            Assert.True(view.Bounds.Width > 100);
            Assert.Same(editor.Project, view.Project);
            editor.ViewBackCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(180, view.Angle);
            var png = view.RenderPng(200, 260);
            Assert.True(png.Length > 1000);
            Screenshots.Save(window, "editor-3d");
            window.Close();
        }
        finally { GarmentView.Synchronous = false; }
    }

    [AvaloniaFact]
    public void StepPoseIsStoredInProject()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        editor.AddStepCommand.Execute(null);
        var toggle = editor.SelectedStep!.PieceToggles.First();
        toggle.IsIncluded = true;
        toggle = editor.SelectedStep!.PieceToggles.First();
        toggle.RotY = 90;
        Assert.Equal(90, editor.Project.Instructions[0].Poses[editor.Project.Pieces[0].Id].RotY);
        Assert.Equal(0, editor.SelectedStepIndex);
        window.Close();
    }

    [AvaloniaFact]
    public void ExternalChangeToFileIsReloaded()
    {
        var (window, vm, _) = Open();
        vm.NewProject();
        var editor = vm.Editor!;
        var path = Path.Combine(Path.GetTempPath(), "swcad-reload-" + Guid.NewGuid().ToString("N") + ".swcad");
        Assert.True(editor.SaveTo(path));
        var other = ProjectSerializer.Load(path);
        other.Name = "Changed by agent";
        ProjectSerializer.Save(other, path);
        editor.ReloadFromDisk();
        Assert.Equal("Changed by agent", editor.Project.Name);
        Assert.False(editor.IsDirty);
        window.Close();
        File.Delete(path);
    }

    [AvaloniaFact]
    public async Task PatternCheckListsProblemsAndOpensThem()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("mens-tshirt");
        var ed = vm.Editor!;
        await ed.CheckPatternAsync();
        Assert.True(ed.IsPatternOk);
        // a sleeve cap no longer fitted to the armhole
        ed.Apply(p => ProjectEditor.SetVariable(p, "wysGłówki", "18"));
        await ed.CheckPatternAsync();
        Assert.True(ed.HasIssues);
        ed.SelectedTabIndex = 1;
        ed.Issues.First(i => i.Issue.SeamId != null).GoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, ed.SelectedTabIndex);
        Assert.Equal(4, ed.SideTabIndex);
        Assert.Single(ed.Seams, s => s.IsHighlighted);
        Find<Button>(window, "IssuesButton").Flyout!.ShowAt(Find<Button>(window, "IssuesButton"));
        Screenshots.Save(window, "pattern-check");
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void SeamCardAddsAndRemovesEdges()
    {
        var (window, vm, _) = Open();
        vm.OpenSample("mens-tshirt");
        var ed = vm.Editor!;
        var row = ed.Seams.First(s => s.Model.MoreB.Count == 0);
        row.AddEdgeToBCommand.Execute(null);
        Assert.Single(row.Model.MoreB);
        row.MoreB[0].RemoveCommand.Execute(null);
        Assert.Empty(row.Model.MoreB);
        ed.IsDirty = false;
        window.Close();
    }
}
