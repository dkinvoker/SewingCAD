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

/// <summary>Drawing and dragging on the canvas with the mouse and the keyboard.</summary>
public class DraftingCanvasTests
{
    /// <summary>An editor window with the mouse over its canvas.</summary>
    private sealed class Desk : IDisposable
    {
        public Desk(string? block = null, string lang = "pl", bool dark = false)
        {
            (Window, var vm, _) = Open(lang);
            if (dark) vm.Theme = "Dark";
            vm.NewProject();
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

    private static string Json(EditorViewModel editor) => ProjectSerializer.Serialize(editor.Project);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutlineFollowsTheDraggedPointBeforeItIsLetGo(bool dark)
    {
        using var d = new Desk("bodice-front", dark: dark);
        var before = Json(d.Editor);
        var (start, formula) = (d.At("AP"), d.Piece.FindPoint("AP")!.X);
        var (from, to) = (d.On("AP"), d.On(d.At("AP") + new Vec2(3.1, 0.04)));
        d.Press(from);
        d.Move(to);
        var live = d.Canvas.LivePattern!.Piece(d.Piece.Id)!;
        Assert.Equal(start.X + 3, live.Points["AP"].X, 0.001); // a round correction
        Assert.Equal(start.Y, live.Points["AP"].Y, 0.001);
        Assert.Contains(live.SeamLine, p => Vec2.Distance(p, live.Points["AP"]) < 0.01);
        Assert.Equal(before, Json(d.Editor)); // nothing is changed yet
        Screenshots.Save(d.Window, dark ? "drag-point-dark" : "drag-point");

        // Esc: it stays where it was
        d.Key(Key.Escape);
        Assert.Null(d.Canvas.LivePattern);
        d.Release(to);
        Assert.Equal(before, Json(d.Editor));

        d.Drag(d.On("AP"), to);
        Assert.Equal(live.Points["AP"], d.At("AP"));
        Assert.Equal(formula + " + 3", d.Piece.FindPoint("AP")!.X);
        Assert.Equal($"Zmieniona formuła: AP.x: {formula} → {formula} + 3", d.Editor.Status);
    }

    [AvaloniaFact]
    public void ClickWithATremblingHandChangesNothing()
    {
        using var d = new Desk("bodice-front");
        var before = Json(d.Editor);
        foreach (var at in new[] { d.On("AP"), d.Middle("AP", "HS"), d.On(new Vec2(8, 30)) })
        {
            d.Press(at);
            d.Move(at + new Point(3, 2));
            Assert.Null(d.Canvas.LivePattern);
            d.Release(at + new Point(3, 2));
            Assert.Equal(before, Json(d.Editor));
        }
    }

    [AvaloniaFact]
    public void HandlesGoWithTheirPointAndSelectedPointShowsWhereItComesFrom()
    {
        using var d = new Desk("skirt");
        var curve = d.Piece.Outline.First(s => s is { Kind: SegmentKind.Cubic, Control2: not null });
        var handle = curve.Control2!;
        d.Editor.Apply(p => ProjectEditor.SetPoint(p, d.Piece.Id, handle, "14", "0.5"));
        var (node, held) = (d.At(curve.To), d.At(handle));
        d.Drag(d.On(curve.To), d.On(node + new Vec2(2, 1)), RawInputModifiers.Control);
        var moved = d.At(curve.To) - node;
        Assert.True(moved.Length > 1.5);
        Assert.True(Vec2.Distance(d.At(handle) - held, moved) < 0.02);

        d.Click(d.On("HM"));
        var row = d.Editor.Points.Single(p => p.Name == "HM");
        Assert.Matches(@"^= \d+,\d+; \d+,\d+ cm$", row.Result);
        Assert.Contains(d.Editor.Points, p => p.IsReferenced && p.Name == "H");
        Assert.DoesNotContain(d.Editor.Points, p => p.IsReferenced && p.Name == "HM");
        var shown = d.Window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "PointResult" && t.IsEffectivelyVisible).ToList();
        Assert.Equal(row.Result, Assert.Single(shown).Text);
        Screenshots.Save(d.Window, "point-result");
    }

    [AvaloniaFact]
    public void PenStartsAtItsFirstClickAndTakesExactLengths()
    {
        using var d = new Desk();
        d.Editor.DrawNewPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        d.Click(d.Free(200, 160));
        var piece = d.Piece;
        Assert.Equal(("0", "0"), (piece.Points[0].X, piece.Points[0].Y));
        Assert.True(piece.LayoutX > 5 && piece.LayoutY > 5);

        // nearly level with Shift: exactly level; the typed number is the length
        d.Move(d.Free(330, 175), RawInputModifiers.Shift);
        Assert.EndsWith("cm · 0°", d.Canvas.MeasureText);
        Screenshots.Save(d.Window, "pen-shift");
        d.Key(Key.D1);
        d.Key(Key.D4);
        d.Key(Key.OemComma);
        d.Key(Key.D5);
        d.Move(d.Free(331, 175), RawInputModifiers.Shift);
        Assert.StartsWith("14,5 cm · 0°", d.Canvas.MeasureText);
        d.Key(Key.Enter);
        Assert.Equal(("14.5", "0"), (piece.Points[1].X, piece.Points[1].Y));

        // straight below the second point, half a centimetre steps
        var below = d.On(d.At(piece.Points[1].Name) + new Vec2(0.3, 12.1));
        d.Move(below);
        Assert.Equal("12,0 cm · 90°", d.Canvas.MeasureText);
        Screenshots.Save(d.Window, "pen-snap");
        d.Click(below);
        // level with the third and below the first
        d.Click(d.On(new Vec2(-0.4, 11.7)));
        Assert.Equal(["0; 0", "14.5; 0", "14.5; 12", "0; 12"], piece.Points.Select(p => $"{p.X}; {p.Y}"));
        d.Click(d.On(piece.Points[0].Name));
        Assert.Equal(piece.Outline[0].From, piece.Outline[^1].To);
        Assert.Empty(d.Editor.Evaluated.AllErrors);
    }

    [AvaloniaFact]
    public void SelectedEdgeHasALengthCanBeDraggedAndRemoved()
    {
        using var d = new Desk();
        d.Editor.Apply(p =>
        {
            var piece = ProjectEditor.AddPiece(p, "Panel");
            foreach (var (name, x, y) in new[] { ("A", "0", "0"), ("B", "30", "0"), ("C", "30", "20"), ("D", "25", "25"), ("E", "0", "25") }) ProjectEditor.SetPoint(p, piece.Id, name, x, y);
            foreach (var (from, to) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "E"), ("E", "A") }) ProjectEditor.AddSegment(p, piece.Id, from, to);
        });
        d.Editor.SelectPiece(d.Editor.Project.Pieces[0]);
        Dispatcher.UIThread.RunJobs();
        d.Canvas.ZoomToFit();
        // a new row of tools appears; the drawing stays under the pointer
        var middle = d.Middle("B", "C");
        d.Click(middle);
        Assert.Equal(1, d.Editor.SelectedEdgeIndex);
        Assert.True(Vector.Distance(middle, d.Middle("B", "C")) < 1);
        var box = Find<TextBox>(d.Window, "EdgeLengthBox");
        Assert.True(box.IsEffectivelyVisible);
        Assert.Equal("20,0", box.Text);
        var card = d.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("highlight") && b.DataContext is SegmentRow && b.IsEffectivelyVisible);
        Assert.Equal(1, ((SegmentRow)card.DataContext!).Index);
        Screenshots.Save(d.Window, "edge-selected");

        box.Focus();
        box.Text = "18,5";
        d.Key(Key.Enter);
        Assert.Equal(18.5, Vec2.Distance(d.At("B"), d.At("C")), 0.001);
        Assert.Equal("18,5", box.Text);

        // both ends move, level because of Shift
        d.Drag(d.Middle("B", "C"), d.On((d.At("B") + d.At("C")) / 2 + new Vec2(4, 0.6)), RawInputModifiers.Shift);
        Assert.Equal(("34", "0", "34", "18.5"), (d.Piece.FindPoint("B")!.X, d.Piece.FindPoint("B")!.Y, d.Piece.FindPoint("C")!.X, d.Piece.FindPoint("C")!.Y));

        d.Click(d.Middle("C", "D"));
        d.Key(Key.Delete);
        Assert.Equal(4, d.Piece.Outline.Count);
        Assert.Equal(d.Piece.Outline[0].From, d.Piece.Outline[^1].To);
        Assert.Empty(d.Editor.Evaluated.AllErrors);
        Assert.False(d.Editor.HasSelectedEdge);
    }

    [AvaloniaTheory]
    [InlineData(ShapeBottom.Pointed, false)]
    [InlineData(ShapeBottom.Rounded, true)]
    public void ShapeToolMakesAPieceOfExactSize(ShapeBottom bottom, bool half)
    {
        using var d = new Desk(dark: half);
        d.Key(Key.R);
        Assert.Equal(EditorTool.Shape, d.Editor.Tool);
        Assert.False(Find<Border>(d.Window, "FirstSteps").IsVisible); // it would lie on the shape
        d.Editor.ShapeName = "Kieszeń";
        d.Drag(d.Free(202, 160), d.Free(202 + 14.1 * d.Canvas.Scale, 160 + 15.9 * d.Canvas.Scale));
        Assert.True(d.Editor.HasShapeDraft);
        Assert.Equal(("14", "16"), (d.Editor.ShapeWidth, d.Editor.ShapeHeight));
        // the width is ready to be typed over
        var width = Find<TextBox>(d.Window, "ShapeWidthBox");
        Assert.True(width.IsFocused);
        width.Text = "15,5";
        d.Editor.ShapeBottomIndex = (int)bottom;
        d.Editor.ShapeOnFold = half;
        Dispatcher.UIThread.RunJobs();
        Screenshots.Save(d.Window, half ? "shape-rounded-half-dark" : "shape-pointed");
        d.Key(Key.Enter);
        var piece = d.Editor.Project.Pieces.Single();
        Assert.Equal("Kieszeń", piece.Name);
        Assert.Equal(EditorTool.Select, d.Editor.Tool);
        Assert.Equal(half, piece.CutOnFold);
        Assert.Equal(["15,5", "16"], d.Editor.Project.Variables.Select(v => v.Formula));
        var box = Core.Geometry.Rect.FromPoints(d.Editor.Evaluated.Piece(piece.Id)!.SeamLine);
        Assert.Equal((half ? 7.75 : 15.5, 16), (Math.Round(box.Width, 3), Math.Round(box.Height, 3)));
        Assert.Empty(d.Editor.Evaluated.AllErrors);
        d.Canvas.ZoomToFit();
        Screenshots.Save(d.Window, half ? "shape-done-dark" : "shape-done");
        d.Editor.UndoCommand.Execute(null);
        Assert.Empty(d.Editor.Project.Pieces);
        Assert.Empty(d.Editor.Project.Variables);
    }

    [AvaloniaFact]
    public void ShapeWithImpossibleSizeSaysWhyAndKeepsTheDraft()
    {
        using var d = new Desk();
        d.Editor.Tool = EditorTool.Shape;
        d.Click(d.Free(200, 160)); // a place without a size: the last one is offered
        d.Editor.ShapeHeight = "abc";
        d.Editor.CreateShapeCommand.Execute(null);
        Assert.Empty(d.Editor.Project.Pieces);
        Assert.True(d.Editor.HasShapeDraft);
        Assert.NotEqual("", d.Editor.Status);
        Screenshots.Save(d.Window, "shape-error");
        d.Canvas.Focus();
        d.Key(Key.Escape);
        Assert.False(d.Editor.HasShapeDraft);
        d.Key(Key.Escape);
        Assert.Equal(EditorTool.Select, d.Editor.Tool);
    }
}
