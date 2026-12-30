using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.Services;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SkiaSharp;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Saved versions, what counts as unsaved, the photo to trace and all sizes on the canvas.</summary>
public class HistoryAndPhotoTests
{
    private static string TempFile(string name) => Path.Combine(Directory.CreateTempSubdirectory("swcad-ui").FullName, name);

    /// <summary>A drawn "scan": paper, a pattern outline turned a little and a 5 cm square of 100 px.</summary>
    private static string Scan(int width = 1200, int height = 900)
    {
        var path = TempFile("scan.jpg");
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var c = surface.Canvas;
        c.Clear(new SKColor(240, 228, 200));
        using var ink = new SKPaint { Color = new SKColor(60, 40, 30), StrokeWidth = 5, IsStroke = true, IsAntialias = true };
        c.DrawRect(100, 100, 100, 100, ink);
        c.DrawLine(500, 100, 1000, 140, ink);
        c.DrawLine(1000, 140, 1060, 800, ink);
        c.DrawLine(1060, 800, 440, 780, ink);
        c.DrawLine(440, 780, 500, 100, ink);
        using var data = surface.Snapshot().Encode(SKEncodedImageFormat.Jpeg, 90);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SEWINGCAD_LAYOUT_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    [AvaloniaFact]
    public void UndoingBackToTheSavedStateIsNotAChange()
    {
        using var d = new Desk("skirt");
        var ed = d.Editor;
        Assert.True(ed.IsDirty);
        Assert.True(ed.SaveTo(TempFile("a.swcad")));
        ed.ProjectName = "Other";
        Assert.True(ed.IsDirty);
        ed.Undo();
        Assert.False(ed.IsDirty);
        ed.Undo();
        Assert.True(ed.IsDirty); // before the save
        ed.Redo();
        Assert.False(ed.IsDirty);
        ed.Redo();
        Assert.True(ed.IsDirty);
        // typed back by hand
        ed.ProjectName = ProjectSerializer.Load(ed.FilePath!).Name;
        Assert.False(ed.IsDirty);
    }

    [AvaloniaFact]
    public void ARecoveredProjectStaysUnsaved()
    {
        using var d = new Desk("skirt");
        var main = d.Editor.Main;
        main.Recovery.Write("lost", d.Editor.Project, null);
        main.Recovery.ReleaseAll();
        main.RestoreRecovered(main.Recovery.List().Single());
        var ed = main.Editor!;
        ed.ProjectName = "x";
        ed.Undo();
        Assert.True(ed.IsDirty);
        ed.IsDirty = false;
    }

    [AvaloniaFact]
    public void AnEarlierSaveComesBackAsAnUndoableStep()
    {
        using var d = new Desk("skirt");
        var ed = d.Editor;
        var path = TempFile("skirt.swcad");
        // written by somebody else before: overwriting it must not lose it
        ProjectSerializer.Save(SampleLibrary.Load("mens-shirt"), path);
        Assert.True(ed.SaveTo(path, overwrite: true));
        var pieces = ed.Pieces.Count;
        ed.AddBlockCommand.Execute("sleeve");
        Assert.True(ed.SaveTo(path));
        Dispatcher.UIThread.RunJobs();

        var button = Find<Button>(d.Window, "HistoryButton");
        d.Click(button.TranslatePoint(new Point(10, 10), d.Window)!.Value);
        Assert.True(button.Flyout!.IsOpen);
        Assert.Equal(3, ed.Versions.Count);
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
        Assert.True(ed.Versions[0].IsCurrent);
        Assert.StartsWith("dzisiaj, ", ed.Versions[0].Time);
        Assert.All(ed.Versions, v => Assert.NotEmpty(v.Outlines!));
        Assert.Equal($"Elementy: {pieces}", ed.Versions[1].Details);
        Shot(d.Window, "history");

        var list = (HistoryList)((Flyout)button.Flyout).Content!;
        var restore = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && Equals(b.Content, "Przywróć")).ToList();
        Assert.Equal(2, restore.Count);
        var root = TopLevel.GetTopLevel(restore[0])!;
        var at = restore[0].TranslatePoint(new Point(5, 5), root)!.Value;
        root.MouseDown(at, MouseButton.Left);
        root.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(button.Flyout.IsOpen);
        Assert.Equal(pieces, ed.Pieces.Count);
        Assert.True(ed.IsDirty);
        ed.Undo();
        Assert.Equal(pieces + 1, ed.Pieces.Count);
        Assert.False(ed.IsDirty);
        Assert.Equal(SampleLibrary.Load("mens-shirt").Name, ed.Main.History.Load(ed.Versions[2].Version).Name);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APhotoIsScaledByTwoClicksAndTraced(bool dark)
    {
        using var d = new Desk(dark: dark);
        var ed = d.Editor;
        Assert.True(ed.ShowFirstSteps);
        Assert.True(await ed.LoadUnderlay(Scan()));
        Dispatcher.UIThread.RunJobs();
        Assert.False(ed.ShowFirstSteps);
        Assert.Equal(EditorTool.Underlay, ed.Tool);
        Shot(d.Window, "photo-new" + (dark ? "-dark" : ""));

        // the ends of the square are 100 px apart and 5 cm in reality
        Point Pixel(double x, double y) => d.Canvas.TranslatePoint(d.Canvas.Locate(new Core.Model.Piece(), ed.Project.Underlay!.ToCanvas(ed.UnderlayImage!, new Vec2(x, y))), d.Window)!.Value;
        d.Click(Pixel(100, 100));
        Assert.False(ed.HasUnderlayMarks);
        d.Click(Pixel(200, 100));
        Assert.True(ed.HasUnderlayMarks);
        var box = Find<TextBox>(d.Window, "PhotoDistanceBox");
        Assert.True(box.IsFocused);
        d.Window.KeyTextInput("5");
        Dispatcher.UIThread.RunJobs();
        Shot(d.Window, "photo-marked" + (dark ? "-dark" : ""));
        d.Key(Key.Enter);
        Assert.Equal(0.05, ed.Project.Underlay!.Scale, 3);
        Assert.False(ed.StatusIsError);

        // dragging moves it, a corner turns it, undo takes one step at a time
        var x = ed.Project.Underlay.X;
        d.Drag(Pixel(600, 450), Pixel(600, 450) + new Point(60, 0));
        Assert.Equal(60 / d.Canvas.Scale, ed.Project.Underlay!.X - x, 2);
        d.Drag(Pixel(0, 0), Pixel(0, 0) + new Point(40, -30));
        Assert.InRange(ed.Project.Underlay!.Rotation, 1, 40);
        ed.Undo();
        Assert.Equal(0, ed.Project.Underlay!.Rotation);
        ed.Undo();
        Assert.Equal(x, ed.Project.Underlay!.X, 3);

        ed.UnderlayLocked = true;
        d.Drag(Pixel(600, 450), Pixel(600, 450) + new Point(60, 0));
        Assert.Equal(x, ed.Project.Underlay!.X, 3);
        Assert.False(Find<TextBox>(d.Window, "PhotoAngleBox").IsEffectivelyEnabled);

        // traced with the pen: the photo does not get in the way
        ed.DrawNewPieceCommand.Execute(null);
        foreach (var (px, py) in new[] { (500, 100), (1000, 140), (1060, 800), (440, 780), (500, 100) }) d.Click(Pixel(px, py), RawInputModifiers.Control);
        Assert.Equal(4, d.Piece.Outline.Count);
        Assert.Equal(25.1, ed.CurrentEvaluated!.Edges[0].Length, 0);
        ed.Tool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();
        Shot(d.Window, "photo-traced" + (dark ? "-dark" : ""));
        ed.ShowUnderlay = false;
        Assert.True(ed.Project.Underlay!.Hidden);

        // the photo is stored with the project, and gone when it is removed
        var path = TempFile("traced.swcad");
        Assert.True(ed.SaveTo(path));
        Assert.Equal(ed.UnderlayImage!.Data, ProjectSerializer.Load(path).Images.Single().Data);
        ed.RemoveUnderlayCommand.Execute(null);
        Assert.Empty(ed.Project.Images);
        ed.Undo();
        Assert.True(ed.HasUnderlay);
    }

    [AvaloniaFact]
    public void APhonePhotoIsTurnedUpright()
    {
        var jpeg = File.ReadAllBytes(Scan(400, 200));
        // an EXIF block saying "turn by 90 degrees"
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        using var turned = SKBitmap.Decode(ImageImport.Prepare([.. jpeg[..2], .. exif, .. jpeg[2..]]));
        Assert.Equal((200, 400), (turned.Width, turned.Height));
        using var plain = SKBitmap.Decode(ImageImport.Prepare(jpeg));
        Assert.Equal((400, 200), (plain.Width, plain.Height));
        // what was at the left lies at the top
        Assert.True(turned.GetPixel(200 - 100 - 1, 150).Red < 120);
        Assert.True(plain.GetPixel(150, 100).Red < 120);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AllSizesLieRoundTheActiveOne(bool dark)
    {
        using var d = new Desk(sample: "womens-a-line-skirt", dark: dark);
        var ed = d.Editor;
        Assert.Empty(d.Canvas.DrawnSizes);
        Find<Button>(d.Window, "ViewMenuButton").Flyout!.ShowAt(Find<Button>(d.Window, "ViewMenuButton"));
        Dispatcher.UIThread.RunJobs();
        Shot(d.Window, "view-menu" + (dark ? "-dark" : ""));
        Find<Button>(d.Window, "ViewMenuButton").Flyout!.Hide();
        ed.ShowAllSizes = true;
        Dispatcher.UIThread.RunJobs();
        Shot(d.Window, "sizes" + (dark ? "-dark" : ""));
        d.Window.CaptureRenderedFrame()?.Dispose();
        Assert.Equal(ed.Project.Profiles.Select(p => p.Name).Where(n => n != ed.Project.ActiveProfile), d.Canvas.DrawnSizes);
        // they follow an edit
        var before = ed.AllSizes[0];
        Assert.Same(before, ed.AllSizes[0]);
        ed.SelectedPiece!.SeamAllowance = "3";
        Assert.NotSame(before, ed.AllSizes[0]);
        ed.ShowAllSizes = false;
        Assert.Empty(ed.AllSizes);
        ed.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task AFileThatIsNoPictureIsExplained()
    {
        using var d = new Desk("skirt");
        var ed = d.Editor;
        var (text, empty) = (TempFile("notes.jpg"), TempFile("empty.png"));
        File.WriteAllText(text, "not a picture");
        File.WriteAllBytes(empty, []);
        var cut = TempFile("cut.jpg");
        File.WriteAllBytes(cut, File.ReadAllBytes(Scan())[..300]);
        foreach (var (file, key) in new[] { (text, "NotAPicture"), (empty, "PictureEmpty"), (cut, "NotAPicture"), (TempFile("gone.jpg"), "ReadGone") })
        {
            Assert.False(await ed.LoadUnderlay(file));
            Assert.True(ed.StatusIsError);
            Assert.EndsWith(ed.L[key], ed.Status);
            ed.Status = "";
            ed.AddImageFigureFromFile(file, 0);
            Assert.True(ed.StatusIsError);
            Assert.EndsWith(ed.L[key], ed.Status);
        }
        Assert.Empty(ed.Project.Images);
    }

    [AvaloniaFact]
    public async Task AProjectThatCannotBeOpenedIsExplainedWhereOneLooks()
    {
        using var d = new Desk("skirt");
        var (ed, main) = (d.Editor, d.Editor.Main);
        var bad = TempFile("bad.swcad");
        foreach (var text in new[] { "", "{", "[]", "{\"pieces\":[null]}", "{\"pieces\":5}" })
        {
            File.WriteAllText(bad, text);
            ed.Status = "";
            if (main.OpenFile(bad)) { main.Content = ed; continue; } // read as far as possible
            Assert.True(ed.StatusIsError, text);
            Assert.Contains("bad.swcad", ed.Status);
            Assert.DoesNotContain("LineNumber", ed.Status);
        }
        File.Delete(bad);
        Assert.False(main.OpenFile(bad));
        Assert.EndsWith(ed.L["ReadGone"], ed.Status);
        await main.DropFile("/x/photo.jpg");
        Assert.Contains("photo.jpg", ed.Status);
        Assert.Same(ed, main.Editor);
        main.Content = main.Start;
        Assert.False(main.OpenFile(bad));
        Assert.EndsWith(ed.L["ReadGone"], main.Start.Error);
        main.Content = ed;
    }

    [AvaloniaFact]
    public void VersionsFollowTheFileAndAFailureIsTold()
    {
        using var d = new Desk("skirt");
        var (ed, main) = (d.Editor, d.Editor.Main);
        var path = TempFile("a.swcad");
        Assert.True(ed.SaveTo(path));
        ed.ProjectName = "Two";
        Assert.True(ed.SaveTo(path));
        ed.Undo();
        ed.ProjectName = "Three";
        Assert.True(ed.SaveTo(path)); // undo has not lost the id
        var moved = Path.Combine(Path.GetDirectoryName(path)!, "moved.swcad");
        File.Move(path, moved);
        Assert.True(main.OpenFile(moved));
        ed = main.Editor!;
        ed.LoadVersions();
        Assert.Equal(3, ed.Versions.Count);
        var other = TempFile("other.swcad");
        Assert.True(ed.SaveTo(other));
        ed.LoadVersions();
        Assert.Equal(3, ed.Versions.Count);
        Assert.NotEqual(ProjectSerializer.ReadId(moved), ProjectSerializer.ReadId(other));

        var folder = Path.Combine(Path.GetDirectoryName(main.Recovery.Directory)!, "history");
        Directory.Delete(folder, true);
        File.WriteAllText(folder, "");
        ed.ProjectName = "Four";
        Assert.True(ed.SaveTo(other));
        Assert.EndsWith(ed.L["HistoryNotKept"], ed.Status);
        Assert.False(ed.IsDirty);
    }

    [AvaloniaFact]
    public void ASafetyCopyThatCannotBeWrittenIsToldOnce()
    {
        using var d = new Desk("skirt");
        var (ed, main) = (d.Editor, d.Editor.Main);
        if (Directory.Exists(main.Recovery.Directory)) Directory.Delete(main.Recovery.Directory, true);
        File.WriteAllText(main.Recovery.Directory, "");
        Assert.False(main.TryWriteRecovery());
        Assert.Equal(ed.L["RecoveryNotWritten"], ed.Status);
        ed.Status = "";
        Assert.False(main.WriteRecovery());
        Assert.Equal("", ed.Status);
        Assert.Empty(main.Recovery.List());
        ed.IsDirty = false;
    }
}
