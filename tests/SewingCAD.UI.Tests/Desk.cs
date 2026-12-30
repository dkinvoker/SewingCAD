using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>An editor window with the mouse over its canvas.</summary>
internal sealed class Desk : IDisposable
{
    public Desk(string? block = null, string lang = "pl", bool dark = false, string? sample = null)
    {
        (Window, var vm, _) = Open(lang);
        if (dark) vm.Theme = "Dark";
        if (sample != null) vm.OpenSample(sample);
        else vm.NewProject();
        Editor = vm.Editor!;
        if (block != null) Editor.AddBlockCommand.Execute(block);
        Dispatcher.UIThread.RunJobs();
        Canvas = Find<PatternCanvas>(Window, "Canvas");
        Canvas.ZoomToFit();
        Canvas.Focus();
        Dispatcher.UIThread.RunJobs();
    }

    public MainWindow Window { get; }
    public EditorViewModel Editor { get; }
    public PatternCanvas Canvas { get; }
    public Piece Piece => Editor.CurrentPiece!;
    public Vec2 At(string point) => Editor.CurrentEvaluated!.Points[point];

    /// <summary>A place of the current piece in window coordinates.</summary>
    public Point On(Vec2 p) => Canvas.TranslatePoint(Canvas.Locate(Piece, p), Window)!.Value;
    public Point On(string point) => On(At(point));
    public Point Middle(string from, string to) => On((At(from) + At(to)) / 2);
    /// <summary>A free place of the canvas.</summary>
    public Point Free(double x, double y) => Canvas.TranslatePoint(new Point(x, y), Window)!.Value;

    public void Move(Point to, RawInputModifiers keys = RawInputModifiers.None)
    {
        Window.MouseMove(to, keys);
        Dispatcher.UIThread.RunJobs();
    }

    public void Press(Point at, RawInputModifiers keys = RawInputModifiers.None)
    {
        Move(at, keys);
        Window.MouseDown(at, MouseButton.Left, keys);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Shows a piece by its name.</summary>
    public Piece Show(string name)
    {
        Editor.SelectPiece(Editor.Project.Pieces.First(p => p.Name == name));
        Dispatcher.UIThread.RunJobs();
        return Piece;
    }

    public List<MenuItem> Menu(Point at)
    {
        Move(at);
        Window.MouseDown(at, MouseButton.Right, RawInputModifiers.None);
        Window.MouseUp(at, MouseButton.Right, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        return Canvas.OpenMenu!.Items.OfType<MenuItem>().ToList();
    }

    public void Release(Point at, RawInputModifiers keys = RawInputModifiers.None)
    {
        Window.MouseUp(at, MouseButton.Left, keys);
        Dispatcher.UIThread.RunJobs();
    }

    public void Click(Point at, RawInputModifiers keys = RawInputModifiers.None)
    {
        Press(at, keys);
        Release(at, keys);
    }

    public void Drag(Point from, Point to, RawInputModifiers keys = RawInputModifiers.None)
    {
        Press(from);
        Move(to, keys);
        Release(to, keys);
    }

    public void Key(Key key, RawInputModifiers keys = RawInputModifiers.None)
    {
        Window.KeyPress(key, keys, PhysicalKey.None, null);
        Window.KeyRelease(key, keys, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        ((MainViewModel)Window.DataContext!).Theme = "Light";
        Window.Close();
    }
}
