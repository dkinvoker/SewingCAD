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
    internal static (MainWindow Window, MainViewModel Vm, FakeDialogs Dialogs) Open(string lang = "en")
    {
        var dialogs = new FakeDialogs();
        var vm = new MainViewModel(dialogs, Screenshots.TempSettings()) { Language = lang };
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    internal static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new InvalidOperationException($"Control '{name}' not found");

    private static void OpenSettings(MainWindow window) => Click(Find<Button>(window, "StartSettingsButton"));

    private static void Check(RadioButton b)
    {
        b.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Click(Button b)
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
        OpenSettings(window);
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
            OpenSettings(window);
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
        Click(Find<Button>(window, "CreateProjectButton"));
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
    public async Task ARunningCopysWorkIsNotOfferedAsLost()
    {
        var settings = Screenshots.TempSettings();
        var running = new MainViewModel(new FakeDialogs(), settings) { Language = "en" };
        await running.NewProject();
        running.Editor!.AddPieceCommand.Execute(null);
        running.WriteRecovery();

        var other = new MainViewModel(new FakeDialogs(), settings) { Language = "en" };
        Assert.Empty(other.Start.Recovered);
        running.Recovery.ReleaseAll();
        other.Start.Refresh();
        var item = Assert.Single(other.Start.Recovered);
        var english = item.Details;
        other.Language = "pl";
        Assert.Contains(item.Item.SavedAt.ToString("g", SewingCAD.App.Localization.Loc.Instance.Dates), item.Details);
        other.Language = "en";
        Assert.Equal(english, item.Details);
    }

    [AvaloniaFact]
    public async Task RenamingAPieceKeepsFormulasThatNameIt()
    {
        var vm = new MainViewModel(new FakeDialogs(), Screenshots.TempSettings()) { Language = "en" };
        await vm.NewProject();
        var editor = vm.Editor!;
        editor.AddPieceCommand.Execute(null);
        var piece = editor.Project.Pieces[0];
        editor.Pieces[0].Name = "Front";
        editor.Apply(p => SewingCAD.Core.Editing.ProjectEditor.SetVariable(p, "w", $"Front.{p.Pieces[0].Outline[0].From}.len", ""));
        editor.Pieces[0].Name = "Panel";
        Assert.StartsWith("Panel.", editor.Project.Variables.Single(v => v.Name == "w").Formula);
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
        // the process dies here: nothing is closed or saved, only its file locks go away
        crashed.Recovery.ReleaseAll();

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
    public void SeamToolSewsClickedEdges()
    {
        var (window, vm, _) = Open("pl");
        vm.NewProject();
        var editor = vm.Editor!;
        foreach (var width in new[] { "40", "20", "20" })
            editor.Apply(p =>
            {
                var piece = Blocks.Rect(p, "r" + p.Pieces.Count, "R" + p.Pieces.Count, p.Materials[0].Id, width, "30");
                piece.Piece.LayoutX = (p.Pieces.Count - 1) * 50;
            });
        Dispatcher.UIThread.RunJobs();
        var canvas = Find<PatternCanvas>(window, "Canvas");
        canvas.ZoomToFit();
        Dispatcher.UIThread.RunJobs();
        void ClickEdge(int piece, int edge, RawInputModifiers keys = RawInputModifiers.None)
        {
            var source = editor.Project.Pieces[piece];
            var points = editor.Evaluated.Piece(source.Id)!.Edges[edge].Points;
            var at = canvas.TranslatePoint(canvas.Locate(source, (points[0] + points[^1]) / 2), window)!.Value;
            window.MouseMove(at, keys);
            window.MouseDown(at, MouseButton.Left, keys);
            window.MouseUp(at, MouseButton.Left, keys);
            Dispatcher.UIThread.RunJobs();
        }

        canvas.Focus();
        window.KeyPress(Key.S, RawInputModifiers.None, PhysicalKey.S, "s");
        Assert.Equal(EditorTool.Seam, editor.Tool);
        ClickEdge(0, 0);
        Assert.Single(editor.SeamDraft);
        ClickEdge(1, 0);
        Assert.False(editor.Seams.Single().IsLengthOk); // 40 against 20
        ClickEdge(2, 0, RawInputModifiers.Shift);
        var seam = editor.Seams.Single();
        Assert.True(seam.IsHighlighted);
        Assert.True(seam.IsLengthOk);
        Assert.Equal(2, seam.Model.SideB().Count());
        Screenshots.Save(window, "seam-tool");

        // the same pair again does not make a second seam; one edge twice = seam to the mirror image
        ClickEdge(1, 1);
        ClickEdge(1, 1);
        Assert.Equal(2, editor.Seams.Count);
        Assert.True(editor.Seams[1].Model.IsSelfSeam());
        ClickEdge(1, 1);
        ClickEdge(1, 1);
        Assert.Equal(2, editor.Seams.Count);

        // choose the sides of an existing seam again
        editor.Seams[1].PickCommand.Execute(null);
        ClickEdge(0, 1);
        ClickEdge(2, 3);
        Assert.Equal(2, editor.Seams.Count);
        Assert.Equal(("r0", 1, "r2", 3), (editor.Seams[1].Model.PieceA, editor.Seams[1].Model.EdgeA, editor.Seams[1].Model.PieceB, editor.Seams[1].Model.EdgeB));
        editor.UndoCommand.Execute(null);
        Assert.True(editor.Seams[1].Model.IsSelfSeam());
        window.Close();
    }

    [AvaloniaFact]
    public void MeasureToolAndPointGroups()
    {
        var (window, vm, _) = Open("pl");
        vm.NewProject();
        var editor = vm.Editor!;
        editor.Apply(p => Blocks.Rect(p, "r", "R", p.Materials[0].Id, "40", "30"));
        editor.SelectedPiece = editor.Pieces[0];
        Dispatcher.UIThread.RunJobs();
        var canvas = Find<PatternCanvas>(window, "Canvas");
        canvas.ZoomToFit();
        Dispatcher.UIThread.RunJobs();
        var piece = editor.Project.Pieces[0];
        var names = piece.Outline.Select(s => s.From).ToList();
        Point At(Core.Geometry.Vec2 v) => canvas.TranslatePoint(canvas.Locate(piece, v), window)!.Value;
        Core.Geometry.Vec2 Value(int i) => editor.Evaluated.Piece("r")!.Points[names[i]];
        void Tap(Point at, RawInputModifiers keys = RawInputModifiers.None)
        {
            window.MouseMove(at, keys);
            window.MouseDown(at, MouseButton.Left, keys);
            window.MouseUp(at, MouseButton.Left, keys);
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
        }

        editor.Tool = EditorTool.Measure;
        Tap(At(Value(0)) + new Point(3, 2)); // snaps to the corner
        Tap(At(Value(2)) - new Point(3, 2));
        Assert.Contains("50.0 cm", canvas.MeasureText!.Replace(',', '.'));
        Assert.Contains("70.0 cm", canvas.MeasureText.Replace(',', '.')); // along two edges
        Screenshots.Save(window, "measure-tool");

        // frame round the two top corners, then drag them together
        editor.Tool = EditorTool.Select;
        var top = Enumerable.Range(0, 4).OrderBy(i => Value(i).Y).Take(2).ToList();
        var bottom = Enumerable.Range(0, 4).Except(top).ToList();
        var (from, to) = (At(new Core.Geometry.Vec2(-1, -1)), At(new Core.Geometry.Vec2(41, 1)));
        window.MouseMove(from, RawInputModifiers.Shift);
        window.MouseDown(from, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseMove(to, RawInputModifiers.Shift);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(top.Select(i => names[i]).Order(), editor.SelectedPoints.Order());
        Assert.True(Find<StackPanel>(window, "PointGroupTools").IsVisible);
        var before = Enumerable.Range(0, 4).Select(Value).ToList();
        var grab = At(Value(top[0]));
        window.MouseDown(grab, MouseButton.Left);
        window.MouseMove(grab + new Point(0, 60));
        window.MouseUp(grab + new Point(0, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var moved = top.Select(i => Value(i).Y - before[i].Y).ToList();
        Assert.True(moved[0] > 1);
        Assert.Equal(moved[0], moved[1], 3);
        Assert.Equal(2, editor.SelectedPoints.Count);
        Screenshots.Save(window, "point-group");
        canvas.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Empty(editor.SelectedPoints);
        window.Close();
    }

    [AvaloniaFact]
    public void DartToolMovesADartAndSlashOpensTheHem()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-a-line-skirt");
        var editor = vm.Editor!;
        editor.SelectedPiece = editor.Pieces.First(p => p.Model.Id == "front");
        Dispatcher.UIThread.RunJobs();
        var canvas = Find<PatternCanvas>(window, "Canvas");
        canvas.ZoomToFit();
        Dispatcher.UIThread.RunJobs();
        void Tap(Core.Geometry.Vec2 v)
        {
            var at = canvas.TranslatePoint(canvas.Locate(editor.CurrentPiece!, v), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Core.Geometry.Vec2 Middle(string from)
        {
            var points = editor.CurrentEvaluated!.Edges.First(e => e.Source.From == from).Points;
            return points[points.Count / 2];
        }

        editor.Tool = EditorTool.Dart;
        var dart = Assert.Single(Core.Evaluation.Darts.Find(editor.CurrentEvaluated!));
        Tap(editor.CurrentEvaluated!.Points[dart.Tip]);
        Assert.Equal(dart.Tip, editor.PickedDart);
        Tap(Middle("WS")); // hip curve
        var moved = Assert.Single(Core.Evaluation.Darts.Find(editor.CurrentEvaluated!));
        Assert.Equal(dart.Tip, moved.Tip);
        Assert.NotEqual((dart.LegA, dart.LegB), (moved.LegA, moved.LegB));
        Assert.Empty(editor.Evaluated.AllErrors);
        Screenshots.Save(window, "dart-moved");
        editor.UndoCommand.Execute(null);

        editor.Tool = EditorTool.Slash;
        editor.SlashAmount = "8";
        var hem = editor.CurrentEvaluated!.Edges.First(e => e.Source.From == "HM").Length;
        Tap(Middle("HM"));
        Assert.NotNull(editor.SlashStart);
        Tap(editor.CurrentEvaluated!.Points["W0"] + new Core.Geometry.Vec2(2, 0));
        Assert.Null(editor.SlashStart);
        Assert.Empty(editor.Evaluated.AllErrors);
        Assert.Contains(editor.Variables, v => v.Name.StartsWith("rozcięcie"));
        Assert.True(editor.CurrentEvaluated!.Edges.Where(e => e.Source.From != "W0").Sum(e => e.Length) > hem + 8);
        Screenshots.Save(window, "slash");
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
        // an indented line continues its list item
        Assert.Equal(2, MarkdownView.Parse("1. Sew the side\n   and press.\n2. Turn.").Count);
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
    public async Task FitReportShowsTheChosenSizeAndProblemsOfOthers()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("mens-polo");
        var ed = vm.Editor!;
        ed.ActiveProfile = "M";
        await ed.CheckPatternAsync();
        Assert.True(ed.HasFitReport);
        Assert.False(ed.HasFitProblem);
        Assert.Contains("M", ed.FitSize);
        Assert.Equal("+12", ed.FitRows[0].Ease);
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, "FitReportButton");
        Assert.True(button.IsEffectivelyVisible);
        button.Flyout!.ShowAt(button);
        Screenshots.Save(window, "fit-report");
        // too tight in the largest size only
        ed.Apply(p => ProjectEditor.SetVariable(p, "q", "min(klatka/4 + 3; 24)"));
        await ed.CheckPatternAsync();
        Assert.True(ed.HasFitProblem);
        Assert.StartsWith("XL: ", ed.FitOtherSizes);
        Assert.DoesNotContain(ed.FitRows, r => r.IsProblem);
        Screenshots.Save(window, "fit-report-problem");
        ed.IsDirty = false;
        window.Close();
    }

    /// <summary>The form the "Add…" menu opened for a part.</summary>
    internal static Flyout OpenForm(Window window, string id)
    {
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, "AddPartButton").TryFindResource($"Add{id}Form", out var form);
        return Assert.IsType<Flyout>(form);
    }

    [AvaloniaFact]
    public void FacingButtonMakesAPieceFromTheSelectedEdge()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-shift-dress");
        var ed = vm.Editor!;
        ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == "front");
        ed.SelectedEdgeIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, "AddPartButton").IsEffectivelyVisible);
        ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == "Facing"));
        Assert.True(OpenForm(window, "Facing").IsOpen);
        var before = ed.Pieces.Count;
        ed.FacingWidth = "40";
        ed.MakeFacingCommand.Execute(null);
        Assert.True(ed.StatusIsError);
        Assert.Equal(before, ed.Pieces.Count);
        ed.FacingWidth = "4,5";
        ed.MakeFacingCommand.Execute(null);
        Assert.Equal(before + 1, ed.Pieces.Count);
        Assert.Equal("Przód – odszycie", ed.SelectedPiece!.Model.Name);
        ed.Undo();
        Assert.Equal(before, ed.Pieces.Count);
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void StandardSizesAreAddedInTheMeasurementsTab()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-a-line-skirt");
        var ed = vm.Editor!;
        ed.Project.Profiles.RemoveAll(p => p.Name != "40");
        Dispatcher.UIThread.RunJobs();
        Find<TabItem>(window, "MeasurementsTab").IsSelected = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, Find<ComboBox>(window, "SizeTableCombo").SelectedIndex);
        Assert.Equal(["40"], ed.SizeChoices.Where(c => c.IsPresent).Select(c => c.Name));
        ed.SizeChoices.Single(c => c.Name == "36").IsChosen = true;
        ed.SizeChoices.Single(c => c.Name == "44").IsChosen = true;
        var button = Find<Button>(window, "AddSizesButton");
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        ScreenshotTo(window, "sizes");
        button.Command!.Execute(null);
        Assert.Equal(["36", "40", "44"], ed.Project.Profiles.Select(p => p.Name));
        Assert.Contains("36, 44", ed.Status);
        Assert.Contains("36", ed.ProfileChoices);
        ed.SizeTableIndex = 1;
        Assert.Contains(ed.SizeChoices, c => c.Name == "XXL");
        ed.Undo();
        Assert.Equal(["40"], ed.Project.Profiles.Select(p => p.Name));
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void PocketFlyAndWaistbandStartFromAnEdge()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("mens-pajama-pants");
        var ed = vm.Editor!;
        void Select(string piece, string from)
        {
            ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == piece);
            ed.SelectedEdgeIndex = ed.CurrentPiece!.Outline.FindIndex(s => s.From == from);
            Dispatcher.UIThread.RunJobs();
        }
        bool Fits(string id) => ed.AddParts.Single(p => p.Id == id).Fits();
        void Form(string id, string shot)
        {
            ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == id));
            var form = OpenForm(window, id);
            Assert.True(form.IsOpen);
            ScreenshotTo(window, shot);
            form.Hide();
        }
        Select("front", "HI");
        Assert.False(Fits("Pocket") || Fits("Fly") || Fits("Waistband"));
        Select("front", "WS");
        Assert.True(Fits("Pocket"));
        Assert.False(Fits("Waistband"));
        Form("Pocket", "pocket");
        ed.PocketDown = "15,5";
        ed.MakeSlantPocketCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.Equal("Obłożenie kieszeni", ed.SelectedPiece!.Model.Name);
        ScreenshotTo(window, "pocket-made");

        Select("front", "P3");
        Select("front", "C0");
        Assert.True(Fits("Fly"));
        ed.MakeFlyCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.Contains(ed.Project.Pieces, p => p.Name == "Obłożenie rozporka");

        Select("front", "W0");
        Assert.True(Fits("Waistband"));
        Assert.False(Fits("Pocket")); // it has one
        Form("Waistband", "waistband");
        ed.MakeWaistbandCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.Equal("Pasek", ed.SelectedPiece!.Model.Name);
        // round the front, the pocket and the back
        Assert.Equal(3, ed.Project.Seams.Single(s => s.Name == "Pasek").SideB().Count());
        for (var i = 0; i < 3; i++) ed.Undo();
        Assert.Equal(2, ed.Project.Pieces.Count);
        ed.IsDirty = false;
        window.Close();
    }

    [AvaloniaFact]
    public void AZipOpensTheFoldAndTheWaistbandFollowsIt()
    {
        var (window, vm, _) = Open("pl");
        vm.OpenSample("womens-half-circle-skirt");
        var ed = vm.Editor!;
        ProjectEditor.RemovePiece(ed.Project, "waistband");
        ed.Project.Accessories.Clear();
        void Select(string piece, string from)
        {
            ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == piece);
            ed.SelectedEdgeIndex = ed.CurrentPiece!.Outline.FindIndex(s => s.From == from);
            Dispatcher.UIThread.RunJobs();
        }
        bool Shows(string part) => ed.AddParts.Single(p => p.Id == part).Fits();
        // the waist of a circle skirt falls as far as it runs across, and is the waist all the same
        Select("back", "W0");
        Assert.True(Shows("Waistband"));
        Assert.False(Shows("Zip"));
        Select("back", "HM");
        Assert.False(Shows("Waistband") || Shows("Zip"));
        Select("back", "C0");
        Assert.True(Shows("Zip"));
        ed.StartAddPartCommand.Execute(ed.AddParts.Single(p => p.Id == "Zip"));
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, "AddPartButton").TryFindResource("AddZipForm", out var zipForm);
        var zip = Assert.IsType<Flyout>(zipForm);
        Assert.True(zip.IsOpen);
        ScreenshotTo(window, "zip");
        zip.Hide();
        var steps = ed.Project.Instructions.Count;
        ed.MakeZipCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.False(ed.Project.FindPiece("back")!.CutOnFold);
        Assert.Equal(steps + 1, ed.Project.Instructions.Count);
        Select("back", "W0");
        Assert.Equal((int)WaistbandOpening.Back, ed.WaistbandOpeningIndex);
        ed.WaistbandOpeningIndex = (int)WaistbandOpening.Front;
        ed.MakeWaistbandCommand.Execute(null);
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.Contains("a zamek jest na środku tyłu", ed.Status);
        ed.IsDirty = false;
        window.Close();
    }

    /// <summary>Saves the window when SEWINGCAD_ASSISTANT_SHOTS names a folder.</summary>
    private static void ScreenshotTo(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SEWINGCAD_ASSISTANT_SHOTS") is not { Length: > 0 } dir) return;
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(Directory.CreateDirectory(dir).FullName, name + ".png"));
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

    [AvaloniaFact]
    public async Task ExportsProjectorFileAndDxf()
    {
        var (window, vm, dialogs) = Open();
        vm.OpenSample("mens-tshirt");
        Dispatcher.UIThread.RunJobs();
        var editor = Assert.IsType<EditorViewModel>(vm.Content);
        var dir = Directory.CreateTempSubdirectory("sewingcad-export").FullName;

        dialogs.NextSave = Path.Combine(dir, "p.pdf");
        editor.ProjectorDark = true;
        await editor.ExportProjectorCommand.ExecuteAsync(null);
        Assert.StartsWith("%PDF", File.ReadAllText(dialogs.NextSave));

        dialogs.NextSave = Path.Combine(dir, "one.dxf");
        await editor.ExportDxfCommand.ExecuteAsync(null);
        var one = File.ReadAllText(dialogs.NextSave);
        Assert.Contains("AC1009", one);
        dialogs.NextSave = Path.Combine(dir, "all.dxf");
        editor.NestSizes = true;
        await editor.ExportDxfCommand.ExecuteAsync(null);
        Assert.True(File.ReadAllText(dialogs.NextSave).Length > one.Length * 1.5);
        Assert.Contains("all.dxf", editor.Status);
        Directory.Delete(dir, true);
        window.Close();
    }
}
