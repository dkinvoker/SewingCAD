using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>An own top from an empty project, made with the mouse and the keyboard only.</summary>
public class OwnGarmentUiTests
{
    /// <summary>Half of a top with the pen: neckline, shoulder, armhole, side, hem and the centre.</summary>
    private static Desk Drawn(bool dark = false, string lang = "pl")
    {
        var d = new Desk(lang: lang, dark: dark);
        d.Key(Key.P);
        d.Click(d.Free(330, 90));
        Vec2[] corners = [new(7, -8), new(19, -4), new(25, 15), new(26, 52), new(0, 52)];
        foreach (var c in corners) d.Click(d.On(c), RawInputModifiers.Control);
        d.Click(d.On(new Vec2(0, 0)));
        return d;
    }

    private static void Press(Window window, string button)
    {
        var b = Find<Button>(window, button);
        Assert.True(b.IsEffectivelyVisible && b.IsEffectivelyEnabled, button);
        b.Command!.Execute(b.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void ATopDrawnFromNothingFitsEverySize()
    {
        using var d = Drawn();
        var (ed, window) = (d.Editor, d.Window);
        // closing the outline said what the piece is
        Assert.Equal(("Przód", "front", true), (d.Piece.Name, d.Piece.Placement.Region, d.Piece.CutOnFold));
        Assert.Equal(2, d.Piece.Grainline.Count);
        Assert.Contains("Przód (tułów)", ed.Status);
        Assert.True(Find<ComboBox>(window, "PieceRegionCombo").IsEffectivelyVisible);
        // all of it is one step back
        ed.UndoCommand.Execute(null);
        Assert.Empty(d.Piece.Grainline);
        Assert.Equal(5, d.Piece.Outline.Count);
        ed.RedoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        ed.Tool = EditorTool.Select;
        foreach (var edge in new[] { 0, 2 })
        {
            ed.SelectOnlyEdge(edge);
            Press(window, "CurveEdgeButton");
        }
        // hollow the neckline and the armhole
        var (neck, arm) = (d.Piece.Outline[0], d.Piece.Outline[2]);
        d.Drag(d.On(neck.Control1!), d.On(new Vec2(4, 0)));
        d.Drag(d.On(neck.Control2!), d.On(new Vec2(6.5, -3)));
        d.Drag(d.On(arm.Control1!), d.On(new Vec2(16.5, 5)));
        d.Drag(d.On(arm.Control2!), d.On(new Vec2(18, 15)));

        // tie it to the body
        List<Vec2> OnTable() => ed.CurrentEvaluated!.SeamLine.Select(q => q + new Vec2(d.Piece.LayoutX, d.Piece.LayoutY)).ToList();
        var before = OnTable();
        d.Click(d.On(new Vec2(4, 30)));
        Assert.True(ed.IsPieceSelected);
        Screenshots.Save(window, "own-1-drawn");
        Press(window, "LinkPieceButton");
        Assert.Equal(5, ed.LinkRows.Count);
        ed.LinkRows.Single(r => r.Id == "width").Formula = "klatka/4";
        Screenshots.Save(window, "own-2-link");
        var form = OpenForm(window, "LinkPiece");
        Assert.True(form.IsOpen);
        ed.LinkPieceCommand.Execute(null);
        form.Hide();
        Dispatcher.UIThread.RunJobs();
        Assert.False(ed.StatusIsError, ed.Status);
        var after = OnTable();
        for (var i = 0; i < before.Count; i++) Assert.True(Vec2.Distance(before[i], after[i]) < 0.01);

        // the back
        ed.IsPieceSelected = true;
        Press(window, "MakeBackButton");
        Assert.Equal(("Tył", "back"), (d.Piece.Name, d.Piece.Placement.Region));
        Assert.Equal(2, ed.Project.Seams.Count);
        Screenshots.Save(window, "own-3-back");

        // walk the armhole-side seam and notch it with the keyboard
        var side = ed.Project.Seams.Single(s => s.Name.Contains("bok", StringComparison.OrdinalIgnoreCase));
        ed.StartWalk(side.Id);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Walk, ed.Tool);
        Assert.True(Find<Button>(window, "WalkNotchButton").IsEffectivelyVisible);
        var a = ed.Walk!.A;
        var from = d.Canvas.TranslatePoint(d.Canvas.Locate(a.Source, a.Edges[3].Points[0]), window)!.Value;
        var to = d.Canvas.TranslatePoint(d.Canvas.Locate(a.Source, Vec2.Lerp(a.Edges[3].Points[0], a.Edges[3].Points[^1], 0.4)), window)!.Value;
        d.Drag(from, to);
        Assert.InRange(ed.WalkAt, 13, 16);
        d.Key(Key.Enter);
        Assert.All(ed.Project.Pieces, p => Assert.Single(p.Notches));
        Assert.True(Assert.Single(ed.Walk!.NotchesA).Meets);
        Screenshots.Save(window, "own-4-walk");
        ed.UndoCommand.Execute(null);
        Assert.Empty(ed.Walk!.NotchesA);
        ed.RedoCommand.Execute(null);
        d.Key(Key.Escape);
        Assert.Equal(EditorTool.Select, ed.Tool);

        // another size
        SewingCAD.Core.Editing.SizeTables.Add(ed.Project, "women");
        ed.Apply(p => p.Name = "Własny top");
        var narrow = double.MaxValue;
        foreach (var profile in ed.Project.Profiles.Select(p => p.Name).ToList())
        {
            ed.ActiveProfile = profile;
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(ed.Evaluated.Errors);
            Assert.All(ed.Evaluated.Pieces, p => Assert.True(p.IsValid));
            narrow = Math.Min(narrow, ed.Evaluated.Pieces[0].Bounds.Width);
        }
        Assert.True(ed.Evaluated.Pieces[0].Bounds.Width > narrow + 5);
        Assert.Empty(PatternCheck.Run(ed.Project).Where(i => i.IsError || i.SeamId != null));
        Screenshots.Save(window, "own-5-largest");
        if (Environment.GetEnvironmentVariable("SEWINGCAD_SCREENSHOTS") is { Length: > 0 } dir)
        {
            ProjectSerializer.Save(ed.Project, Path.Combine(dir, "own-top-largest.swcad"));
            ed.Project.ActiveProfile = "";
            ProjectSerializer.Save(ed.Project, Path.Combine(dir, "own-top.swcad"));
        }
    }

    [AvaloniaTheory]
    [InlineData("pl", false)]
    [InlineData("en", true)]
    public void ThePieceRowFitsOnOneLine(string lang, bool dark)
    {
        using var d = Drawn(dark, lang);
        d.Window.Width = 1280;
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Find<DockPanel>(d.Window, "ContextRow").Bounds.Height, 30, 42);
        Screenshots.Save(d.Window, "own-row-" + lang);
        d.Editor.SelectOnlyEdge(3);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Find<DockPanel>(d.Window, "ContextRow").Bounds.Height, 30, 42);
        Press(d.Window, "LinkEdgeButton");
        Assert.NotEmpty(d.Editor.EdgeLinks);
        Screenshots.Save(d.Window, "own-edge-" + lang);
        d.Editor.LinkEdgeCommand.Execute(null);
        Assert.False(d.Editor.StatusIsError, d.Editor.Status);
    }

    [AvaloniaFact]
    public void TheGrainLineIsDraggedAndLaidAlongAnEdge()
    {
        using var d = Drawn();
        d.Editor.Tool = EditorTool.Select;
        var (one, two) = (d.Piece.Grainline[0], d.Piece.Grainline[1]);
        var (a, b) = (d.At(one), d.At(two));
        d.Click(d.On((a + b) / 2));
        d.Drag(d.On((a + b) / 2), d.On((a + b) / 2 + new Vec2(-3, 0)));
        Assert.Equal(a.X - 3, d.At(one).X, 1);
        Assert.Equal(b.X - 3, d.At(two).X, 1);
        // an end turns the arrow
        d.Drag(d.On(one), d.On(d.At(one) + new Vec2(4, 0)));
        Assert.Equal(a.X + 1, d.At(one).X, 1);
        Assert.Equal(b.X - 3, d.At(two).X, 1);

        var item = d.Menu(d.Middle("B", "C")).Single(m => Equals(m.Header, "Nitka prosta wzdłuż tej krawędzi"));
        item.Command!.Execute(null);
        var arrow = d.At(d.Piece.Grainline[1]) - d.At(d.Piece.Grainline[0]);
        Assert.Equal(0, Vec2.Cross(arrow.Normalized, (d.At("C") - d.At("B")).Normalized), 3);
    }

    [AvaloniaFact]
    public void ACopyOfTheFrontIsTheBackAndANameMovesThePiece()
    {
        using var d = Drawn();
        d.Key(Key.D, RawInputModifiers.Control);
        Assert.Equal("back", d.Piece.Placement.Region);
        Assert.Contains("Tył", d.Editor.Status);
        // with a back in place a further copy stays what it is
        d.Show("Przód");
        d.Key(Key.D, RawInputModifiers.Control);
        Assert.Equal("front", d.Piece.Placement.Region);
        d.Editor.SelectedPiece!.Name = "Rękaw";
        Assert.Equal(("sleeve-left", 2), (d.Piece.Placement.Region, d.Piece.CutCount));
        d.Editor.PieceRegion = "hood";
        Assert.Equal("hood", d.Piece.Placement.Region);
    }

    [AvaloniaFact]
    public void ASeamIsWalkedFromItsEdge()
    {
        using var d = Drawn();
        Press(d.Window, "MakeBackButton");
        d.Show("Przód");
        d.Editor.Tool = EditorTool.Select;
        var items = d.Menu(d.Middle("D", "E"));
        items.Single(m => Equals(m.Header, "Przyłóż krawędzie…")).Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Walk, d.Editor.Tool);
        for (var i = 0; i < 3; i++) d.Key(Key.Down, RawInputModifiers.Shift);
        Assert.Equal(3, d.Editor.WalkAt, 3);
        Press(d.Window, "WalkEndButton");
        Assert.Equal(d.Editor.WalkLength - 3, d.Editor.WalkAt, 3);
        // without its seam the walk is over
        d.Editor.Apply(p => p.Seams.Clear());
        Assert.Equal(EditorTool.Select, d.Editor.Tool);
    }

    /// <summary>A waistband goes round the front and the back: the piece that touches changes at the side seam.</summary>
    [AvaloniaFact]
    public void AWaistbandIsWalkedRoundFrontAndBack()
    {
        using var d = new Desk(sample: "mens-chinos");
        var ed = d.Editor;
        ed.StartWalk(ed.Project.Seams.Single(s => s.Name == "Pasek").Id);
        Dispatcher.UIThread.RunJobs();
        Assert.False(ed.StatusIsError, ed.Status);
        Assert.Equal((EditorTool.Walk, "waistband"), (ed.Tool, ed.SelectedPiece!.Model.Id));
        ed.WalkAt = 15;
        Screenshots.Save(d.Window, "walk-band-front");
        // the pointer catches on the side seam
        var walk = ed.Walk!;
        var off = walk.TouchA(walk.Joints[0] + 0.1).At;
        d.Drag(d.On(walk.TouchA(15).At), d.On(off));
        Assert.Equal(walk.Joints[0], ed.WalkAt, 0.2);
        ed.WalkAt = 40;
        Assert.Equal("back", walk.TouchingB(ed.WalkAt).Source.Id);
        var (before, onBack) = (walk.A.Source.Notches.Count, walk.TouchingB(40).Source.Notches.Count);
        d.Key(Key.Enter);
        Screenshots.Save(d.Window, "walk-band-back");
        Assert.False(ed.StatusIsError, ed.Status);
        // one on the back, two on the band: left and right
        Assert.Equal((before + 2, onBack + 1), (ed.Project.FindPiece("waistband")!.Notches.Count, ed.Project.FindPiece("back")!.Notches.Count));
        Assert.All(ed.Walk!.NotchesB, n => Assert.True(n.Meets, $"{n}"));
    }

    [AvaloniaFact]
    public void TheShoppingListNamesTheStabiliser()
    {
        using var d = new Desk(sample: "tote-bag");
        Assert.Contains("- Flizelina do haftu, zrywalna: 1 × 28 × 20 cm", d.Editor.ShoppingListText());
    }
}
