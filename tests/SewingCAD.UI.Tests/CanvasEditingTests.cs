using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Drawing with the pen, picking things on the canvas and editing whole pieces.</summary>
public class CanvasEditingTests
{
    private static string Json(EditorViewModel editor) => ProjectSerializer.Serialize(editor.Project);

    private static Desk Drawing(bool dark = false)
    {
        var d = new Desk(dark: dark);
        d.Editor.DrawNewPieceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return d;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenOutlineIsNoErrorWhileItIsDrawn(bool dark)
    {
        using var d = Drawing(dark);
        foreach (var (x, y) in new[] { (200, 160), (400, 160), (400, 400), (250, 420) }) d.Click(d.Free(x, y));
        d.Move(d.Free(200, 330));
        Assert.True(d.Editor.CurrentEvaluated!.IsOpen);
        Assert.Empty(d.Editor.Errors);
        Assert.False(d.Editor.SelectedPiece!.HasError);
        Assert.DoesNotContain("⚠", d.Editor.SelectedPiece.Summary);
        await d.Editor.CheckPatternAsync();
        Assert.Empty(d.Editor.Issues);
        Screenshots.Save(d.Window, dark ? "pen-open-dark" : "pen-open");
        d.Key(Key.Escape); // left like that it is one
        Assert.Single(d.Editor.Errors);
        Assert.True(d.Editor.SelectedPiece.HasError);
        // the pen goes on from the end
        d.Click(d.Free(200, 330));
        Assert.Empty(d.Editor.Errors);
        Assert.Equal(4, d.Piece.Outline.Count);
        d.Click(d.On(d.Piece.Outline[0].From));
        Assert.False(d.Editor.CurrentEvaluated!.IsOpen);
        Assert.Empty(d.Editor.Evaluated.AllErrors);
    }

    [AvaloniaFact]
    public void PenHandlesWorkLikeInADrawingProgram()
    {
        using var d = Drawing();
        d.Drag(d.Free(200, 300), d.Free(200, 240), RawInputModifiers.Shift); // a handle upwards out of the first point
        var piece = d.Piece;
        d.Press(d.Free(400, 300));
        d.Move(d.Free(400, 300));
        var preview = d.Canvas.PenEdge!;
        d.Release(d.Free(400, 300));
        var first = piece.Outline[0];
        Assert.Equal(SegmentKind.Cubic, first.Kind);
        Assert.Equal(d.At(first.From).X, d.At(first.Control1!).X, 0.02);
        Assert.True(d.At(first.Control1!).Y < d.At(first.From).Y - 1);
        // what was shown is what was made
        var made = d.Editor.CurrentEvaluated!.Edges[0].Points;
        Assert.True(Vec2.Distance(preview[16], made[made.Count / 2]) < 0.1);

        // a smooth point: the next edge leaves in line although it is only clicked
        d.Drag(d.Free(560, 300), d.Free(600, 330));
        d.Move(d.Free(600, 450));
        Screenshots.Save(d.Window, "pen-smooth");
        d.Click(d.Free(600, 450));
        var (before, after) = (piece.Outline[1], piece.Outline[2]);
        Assert.Equal(SegmentKind.Cubic, after.Kind);
        var node = d.At(before.To);
        Assert.True(Math.Abs(Vec2.Cross((node - d.At(before.Control2!)).Normalized, (d.At(after.Control1!) - node).Normalized)) < 0.02);

        // Alt while pulling: a corner, only the next edge follows the pointer
        d.Press(d.Free(450, 520));
        d.Move(d.Free(410, 520));
        d.Move(d.Free(450, 460), RawInputModifiers.Alt);
        d.Release(d.Free(450, 460), RawInputModifiers.Alt);
        d.Click(d.Free(300, 520));
        var (into, away) = (piece.Outline[3], piece.Outline[4]);
        var corner = d.At(into.To);
        Assert.Equal(corner.Y, d.At(into.Control2!).Y, 0.3);
        Assert.True(d.At(into.Control2!).X > corner.X + 1);
        Assert.Equal(corner.X, d.At(away.Control1!).X, 0.3);
        Assert.True(d.At(away.Control1!).Y < corner.Y - 1);

        // closing with a click: smooth, because the first point was
        d.Click(d.On(first.From));
        var last = piece.Outline[^1];
        Assert.Equal(first.From, last.To);
        Assert.True(Math.Abs(Vec2.Cross((d.At(first.From) - d.At(last.Control2!)).Normalized, new Vec2(0, 1))) < 0.02);
        Screenshots.Save(d.Window, "pen-curves");
    }

    [AvaloniaTheory]
    [InlineData(Key.Delete)]
    [InlineData(Key.Back)]
    public void PenTakesBackItsLastPoint(Key key)
    {
        using var d = Drawing();
        d.Drag(d.Free(200, 300), d.Free(200, 240));
        d.Click(d.Free(400, 300));
        d.Click(d.Free(400, 420));
        d.Key(key);
        Assert.Equal(1, d.Piece.Outline.Count);
        Assert.Equal(["A", "B", "h1", "h2"], d.Piece.Points.Select(p => p.Name).Order());
        d.Key(key);
        Assert.Equal("A", Assert.Single(d.Piece.Points).Name);
        // the line goes on from A, with the handle it had
        d.Click(d.Free(420, 340));
        Assert.Equal(("A", SegmentKind.Cubic), (d.Piece.Outline.Single().From, d.Piece.Outline.Single().Kind));
        d.Key(key);
        d.Key(key);
        Assert.Empty(d.Piece.Points);
        d.Click(d.Free(300, 300));
        Assert.Single(d.Piece.Points);
    }

    [AvaloniaFact]
    public void UndoWithThePenGoesOnFromThePointBefore()
    {
        using var d = Drawing();
        foreach (var (x, y) in new[] { (200, 160), (400, 160), (400, 400) }) d.Click(d.Free(x, y));
        d.Key(Key.Z, RawInputModifiers.Control);
        Assert.Single(d.Piece.Outline);
        d.Click(d.Free(500, 300));
        Assert.Equal(["A–B", "B–C"], d.Piece.Outline.Select(s => $"{s.From}–{s.To}"));
    }

    [AvaloniaFact]
    public void EndOfTheFoldSlidesAlongIt()
    {
        using var d = new Desk(sample: "mens-tshirt");
        d.Editor.SelectPiece(d.Editor.Project.Pieces.First(p => p.Outline.Any(s => s.IsFold)));
        Dispatcher.UIThread.RunJobs();
        var fold = d.Piece.Outline.First(s => s.IsFold);
        var start = d.At(fold.To);
        var to = d.On(start + new Vec2(2, 3));
        d.Press(d.On(fold.To));
        d.Move(to);
        Screenshots.Save(d.Window, "fold-slide");
        d.Release(to);
        Assert.Equal(start.X, d.At(fold.To).X, 0.001);
        Assert.Equal(start.Y + 3, d.At(fold.To).Y, 0.3);
        // the arrows do the same and say why nothing moves
        d.Key(Key.Right);
        Assert.Equal(start.X, d.At(fold.To).X, 0.001);
        Assert.Contains("złożeniu", d.Editor.Status);
        // Alt lets it go
        start = d.At(fold.To);
        d.Press(d.On(fold.To), RawInputModifiers.Alt);
        d.Move(d.On(start + new Vec2(2, 0)), RawInputModifiers.Alt | RawInputModifiers.Control);
        d.Release(d.On(start + new Vec2(2, 0)), RawInputModifiers.Alt | RawInputModifiers.Control);
        Assert.Equal(start.X + 2, d.At(fold.To).X, 0.3);
        Assert.Contains(PatternCheck.Run(d.Editor.Project), i => i.Kind == IssueKind.Grainline && i.Message.Contains("złożenia"));
    }

    [AvaloniaFact]
    public void ButtonsAndSlitsAreDraggedNotThePiece()
    {
        using var d = new Desk(sample: "mens-shirt");
        var row = d.Editor.Project.Accessories.First(a => a is { Type: "button", Count: > 3 });
        d.Editor.SelectPiece(d.Editor.Project.FindPiece(row.PieceId)!);
        Dispatcher.UIThread.RunJobs();
        var place = (d.Piece.LayoutX, d.Piece.LayoutY);
        var at = AccessoryGeometry.Positions(d.Editor.Project, row)[3];
        var before = Json(d.Editor);
        d.Press(d.On(at));
        d.Move(d.On(at + new Vec2(3, 0)));
        Assert.Equal(before, Json(d.Editor));
        Screenshots.Save(d.Window, "drag-button");
        d.Key(Key.Escape);
        d.Release(d.On(at + new Vec2(3, 0)));
        Assert.Equal(before, Json(d.Editor));

        d.Drag(d.On(at), d.On(at + new Vec2(3, 0)), RawInputModifiers.Control);
        Assert.Equal(place, (d.Piece.LayoutX, d.Piece.LayoutY));
        Assert.Equal(at.X + 3, AccessoryGeometry.Positions(d.Editor.Project, row)[3].X, 0.06);
        Assert.Equal(at.Y, AccessoryGeometry.Positions(d.Editor.Project, row)[3].Y, 0.06);
        // its card is shown
        Assert.Equal(3, d.Editor.SideTabIndex);
        var card = d.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("highlight") && b.DataContext is AccessoryRow && b.IsEffectivelyVisible);
        Assert.Same(row, ((AccessoryRow)card.DataContext!).Model);
        Screenshots.Save(d.Window, "button-selected");

        foreach (var name in new[] { "Rękaw", "Mankiet" })
        {
            var piece = d.Show(name);
            var line = piece.InternalLines[0];
            var points = d.Editor.CurrentEvaluated!.InternalLines[0].Points;
            var free = EditorViewModel.FreeEnds(piece, line);
            var (from, layout) = (points[0] * 0.4 + points[^1] * 0.6, piece.LayoutX);
            var old = free.Select(d.At).ToList();
            d.Drag(d.On(from), d.On(from + new Vec2(2, 0)), RawInputModifiers.Control);
            Assert.Equal(layout, piece.LayoutX);
            Assert.Same(line, d.Editor.SelectedLine);
            Assert.NotEmpty(free);
            Assert.All(free.Zip(old), z => Assert.Equal(z.Second.X + 2, d.At(z.First).X, 0.3));
        }
        Screenshots.Save(d.Window, "line-selected");
        d.Key(Key.Delete);
        Assert.Null(d.Editor.SelectedLine);
        Assert.Empty(d.Editor.Evaluated.AllErrors);
    }

    [AvaloniaFact]
    public void NotchIsDraggedByItsMark()
    {
        using var d = new Desk("skirt");
        // a point on the hem: its mark is drawn at the cutting line, 3 cm lower
        var hem = d.Editor.CurrentEvaluated!.Edges.MaxBy(e => e.Points.Average(q => q.Y))!;
        var middle = hem.Points[hem.Points.Count / 2];
        if (hem.Points.Count == 2) middle = (hem.Points[0] + hem.Points[1]) / 2;
        d.Editor.Apply(p =>
        {
            foreach (var s in d.Piece.Outline) if (s == hem.Source) s.SeamAllowance = "3";
            ProjectEditor.SetPoint(p, d.Piece.Id, "Z", Core.Expressions.Expression.FormatNumber(middle.X), Core.Expressions.Expression.FormatNumber(middle.Y));
            d.Piece.Notches.Add("Z");
        });
        Dispatcher.UIThread.RunJobs();
        var mark = Core.Export.PatternRenderer.NotchLine(d.Editor.CurrentEvaluated!, "Z")!.Value;
        var (at, layout) = (mark.From * 0.6 + mark.To * 0.4, d.Piece.LayoutX);
        d.Drag(d.On(at), d.On(at + new Vec2(2, 0)));
        Assert.Equal(layout, d.Piece.LayoutX);
        Assert.Equal("Z", d.Editor.SelectedPointName);
        Assert.Equal(middle.X + 2, d.At("Z").X, 0.3);
    }

    [AvaloniaFact]
    public void NearestPointIsPickedAndAnotherClickPicksTheNext()
    {
        using var d = new Desk();
        d.Editor.Apply(p =>
        {
            var piece = ProjectEditor.AddPiece(p, "Panel");
            foreach (var (name, x, y) in new[] { ("A", "0", "0"), ("B", "30", "0"), ("C", "30", "20"), ("D", "0", "20"), ("N", "0.1", "0"), ("M", "30", "0"), ("K", "20", "0") })
                ProjectEditor.SetPoint(p, piece.Id, name, x, y, construction: name is "M" or "K" ? true : null);
            ProjectEditor.AddSegment(p, piece.Id, "A", "B", SegmentKind.Cubic, "K", "M");
            foreach (var (from, to) in new[] { ("B", "C"), ("C", "D"), ("D", "A") }) ProjectEditor.AddSegment(p, piece.Id, from, to);
        });
        d.Editor.SelectPiece(d.Editor.Project.Pieces[0]);
        Dispatcher.UIThread.RunJobs();
        d.Canvas.ZoomToFit();
        d.Click(d.On("A") - new Point(1, 0));
        Assert.Equal("A", d.Editor.SelectedPointName); // not N, which is listed later
        d.Click(d.On("A") - new Point(1, 0));
        Assert.Equal("N", d.Editor.SelectedPointName);
        d.Click(d.On("A") - new Point(1, 0));
        Assert.Equal("A", d.Editor.SelectedPointName);
        // a handle lying on its point: the point first, the second click reaches the handle and it can be dragged out
        d.Click(d.On("B"));
        Assert.Equal("B", d.Editor.SelectedPointName);
        d.Click(d.On("B"));
        Assert.Equal("M", d.Editor.SelectedPointName);
        d.Drag(d.On("B"), d.On(new Vec2(25, 5)));
        Assert.Equal(new Vec2(30, 0), d.At("B"));
        Assert.True(Vec2.Distance(new Vec2(25, 5), d.At("M")) < 0.3);
    }

    [AvaloniaFact]
    public void UndoDuringADragOnlyCallsOffTheDrag()
    {
        using var d = new Desk("bodice-front");
        d.Editor.MovePiece(d.Piece, 1, 0);
        var before = Json(d.Editor);
        var (from, to) = (d.On("AP"), d.On(d.At("AP") + new Vec2(3, 0)));
        d.Press(from);
        d.Move(to);
        d.Key(Key.Z, RawInputModifiers.Control);
        Assert.Null(d.Canvas.LivePattern);
        d.Release(to);
        Assert.Equal(before, Json(d.Editor));
        d.Key(Key.Z, RawInputModifiers.Control);
        Assert.NotEqual(before, Json(d.Editor));

        // Esc while a shape is being dragged out
        d.Key(Key.R);
        d.Press(d.Free(202, 160));
        d.Move(d.Free(320, 260));
        Assert.True(d.Editor.HasShapeDraft);
        d.Key(Key.Escape);
        d.Release(d.Free(320, 260));
        Assert.False(d.Editor.HasShapeDraft);
        Assert.Equal(EditorTool.Shape, d.Editor.Tool);
    }

    [AvaloniaFact]
    public void PiecesAreCopiedTurnedNudgedAndDeleted()
    {
        using var d = new Desk("bodice-front");
        var original = d.Piece;
        var inside = d.On(new Vec2(8, 30));
        d.Click(inside);
        d.Key(Key.Right);
        d.Key(Key.Down, RawInputModifiers.Shift);
        Assert.Equal((1, 10), (original.LayoutX, original.LayoutY));
        d.Key(Key.Z, RawInputModifiers.Control);
        original = d.Piece;
        Assert.Equal((0, 0), (original.LayoutX, original.LayoutY)); // one step

        d.Key(Key.C, RawInputModifiers.Control);
        d.Key(Key.V, RawInputModifiers.Control);
        Assert.Equal(2, d.Editor.Project.Pieces.Count);
        Assert.Equal(original.Name + " (2)", d.Piece.Name);
        Assert.True(d.Piece.LayoutX > original.LayoutX + 10);
        d.Key(Key.Delete);
        Assert.Same(original, Assert.Single(d.Editor.Project.Pieces));
        d.Key(Key.Delete); // nothing was clicked since: the other piece is safe
        Assert.Single(d.Editor.Project.Pieces);

        var box = d.Editor.CurrentEvaluated!.Bounds;
        var centre = box.Center;
        var menu = d.Menu(d.On(new Vec2(8, 30)));
        Screenshots.Save(d.Window, "menu-piece");
        Assert.Contains(menu, m => (string)m.Header! == "Powiel");
        var turn = menu.Single(m => (string)m.Header! == "Obróć o 90° w prawo");
        turn.Command!.Execute(turn.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        var turned = d.Editor.CurrentEvaluated!.Bounds;
        Assert.Equal((box.Width, box.Height), (turned.Height, turned.Width));
        Assert.True(Vec2.Distance(centre, turned.Center + new Vec2(d.Piece.LayoutX, d.Piece.LayoutY)) < 0.05); // in its place
        Assert.Contains("3D", d.Editor.Status);
        Screenshots.Save(d.Window, "piece-turned");
    }

    [AvaloniaFact]
    public void SeveralEdgesAreSelectedMovedAndMeasuredTogether()
    {
        using var d = new Desk("bodice-front", dark: true);
        var armhole = d.Piece.Outline.Where(s => s.Kind == SegmentKind.Cubic).Take(2).ToList();
        Point On(Segment s)
        {
            var p = d.Editor.CurrentEvaluated!.Edges.First(e => e.Source == s).Points;
            return d.On(p[p.Count / 2]);
        }
        d.Click(On(armhole[0]));
        Assert.True(d.Editor.SelectedEdgeIsCurve);
        d.Click(On(armhole[1]), RawInputModifiers.Shift);
        Assert.Equal(2, d.Editor.SelectedEdgeIndexes.Count);
        Assert.True(d.Editor.HasEdgeGroup);
        var label = Find<TextBlock>(d.Window, "EdgeGroupLabel");
        Assert.True(label.IsEffectivelyVisible);
        Assert.StartsWith("Krawędzie: 2, razem ", label.Text);
        Screenshots.Save(d.Window, "edges-dark");
        d.Click(On(armhole[1]), RawInputModifiers.Shift);
        Assert.False(d.Editor.HasEdgeGroup);
        d.Click(On(armhole[1]), RawInputModifiers.Shift);

        Assert.True(d.Editor.HasEdgeGroup); // and quick clicks did not split the edge

        var ends = armhole.SelectMany(s => new[] { s.From, s.To }).Distinct().ToDictionary(n => n, d.At);
        d.Drag(On(armhole[0]), On(armhole[0]) + new Point(d.Canvas.Scale, 0), RawInputModifiers.Control);
        if (ProjectEditor.FoldSlide(d.Piece, d.Editor.CurrentEvaluated!.Points, ends.Keys) == null)
            Assert.All(ends, e => Assert.Equal(e.Value.X + 1, d.At(e.Key).X, 0.06));
        Assert.True(d.Editor.HasEdgeGroup);
        // the menu of a group offers what makes sense for all of them
        Assert.DoesNotContain(d.Menu(On(armhole[0])), m => (string)m.Header! == "Dodaj tu punkt");
        Assert.True(d.Editor.HasEdgeGroup);
        d.Key(Key.Escape);
        d.Click(On(armhole[0]));
        Assert.False(d.Editor.HasEdgeGroup);
    }

    [AvaloniaFact]
    public void SewnEdgeShowsItsPartnerWhileItIsDragged()
    {
        using var d = new Desk(sample: "mens-tshirt");
        var seam = d.Editor.Project.Seams.First(s => !s.IsSelfSeam() && s.PieceA != s.PieceB && s.AllEdges().Count() == 2);
        d.Editor.SelectPiece(d.Editor.Project.FindPiece(seam.PieceA)!);
        Dispatcher.UIThread.RunJobs();
        var edge = d.Piece.Outline[seam.EdgeA];
        var partner = d.Editor.Project.FindPiece(seam.PieceB)!.Name;
        var at = d.At(edge.To);
        d.Press(d.On(edge.To));
        d.Move(d.On(at + new Vec2(0, 3)));
        Screenshots.Save(d.Window, "partner-length");
        Assert.Contains(d.Canvas.EdgeTexts, t => t.Contains(partner) && t.Contains('→') && t.Contains(','));
        d.Release(d.On(at));
    }
}
