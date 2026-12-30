using System.Globalization;
using Avalonia;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Model;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>What lies under the drawing to compare it with: the photo being traced and the other sizes.</summary>
public sealed partial class PatternCanvas
{
    private const double TurnHandle = 10;

    private readonly PhotoUnderlay _photo = new();
    /// <summary>Where the photo would be if the button were let go now.</summary>
    private Underlay? _photoMoved;
    private bool _photoTurns;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _photo.Dispose();
    }

    private bool ShowsPhoto => Editor is { HasUnderlay: true, ShowUnderlay: true };

    /// <summary>The fabric colour of the pieces must not cover the photo or the smaller sizes below.</summary>
    private double FillStrength => ShowsPhoto || Editor is { AllSizes.Count: > 0 } ? 0.3 : 1;

    private void DrawPhoto(DrawingContext ctx, EditorViewModel ed)
    {
        if (ed.UnderlayImage is { } image) _photo.Draw(ctx, _photoMoved ?? ed.Project.Underlay!, image, new Matrix(_scale, 0, 0, _scale, _offset.X, _offset.Y));
    }

    private void DrawPhotoTool(DrawingContext ctx, EditorViewModel ed)
    {
        if (!ShowsPhoto || ed.UnderlayImage is not { } image) return;
        var photo = _photoMoved ?? ed.Project.Underlay!;
        var corners = photo.Corners(image);
        ctx.DrawGeometry(null, P.MarqueePen, Polyline(corners, true));
        if (!photo.Locked)
            foreach (var corner in corners) ctx.DrawEllipse(P.Halo, P.ShapePen, ToScreen(corner), 5, 5);

        var (a, b) = ed.UnderlayMarks;
        if (a is not { } from) return;
        var start = ToScreen(photo.ToCanvas(image, from));
        Point? end = b is { } to ? ToScreen(photo.ToCanvas(image, to)) : _drag == DragMode.None ? _hover : null;
        if (end is { } e)
        {
            ctx.DrawLine(P.MeasurePen, start, e);
            DrawCross(ctx, e);
            var length = Vector.Distance(start, e) / _scale;
            DrawLabel(ctx, [Loc.Numbers($"{length:0.0} cm")], start + (e - start) / 2);
        }
        DrawCross(ctx, start);
    }

    private void DrawCross(DrawingContext ctx, Point at)
    {
        ctx.DrawLine(P.MeasurePen, at - new Vector(9, 0), at + new Vector(9, 0));
        ctx.DrawLine(P.MeasurePen, at - new Vector(0, 9), at + new Vector(0, 9));
        ctx.DrawEllipse(null, P.MeasurePen, at, 5, 5);
    }

    /// <summary>A press with the photo tool: a corner turns the photo, the rest of it moves. Beside a photo or on a locked one the view is moved.</summary>
    private void PressPhoto(EditorViewModel ed, Point pos)
    {
        _drag = DragMode.Pan;
        if (!ShowsPhoto || ed.UnderlayImage is not { } image || ed.Project.Underlay is not { Locked: false } photo) return;
        _photoTurns = photo.Corners(image).Any(c => Vector.Distance(ToScreen(c), pos) <= TurnHandle);
        if (_photoTurns || photo.Contains(image, ToWorld(pos))) _drag = DragMode.Underlay;
    }

    private void DragPhoto(EditorViewModel ed)
    {
        if (ed.Project.Underlay is not { } photo || !_dragStarted && Vector.Distance(_lastPointer, _dragStart) <= DragThreshold) return;
        _dragStarted = true;
        _photoMoved = new Underlay { ImageId = photo.ImageId, X = photo.X, Y = photo.Y, Scale = photo.Scale, Rotation = photo.Rotation, Opacity = photo.Opacity };
        if (_photoTurns)
        {
            double Angle(Point p) => ToWorld(p) - new Vec2(photo.X, photo.Y) is var v ? Math.Atan2(v.Y, v.X) * 180 / Math.PI : 0;
            var turned = photo.Rotation + Angle(_lastPointer) - Angle(_dragStart);
            _photoMoved.Rotation = _shiftDown ? Math.Round(turned / 15) * 15 : Math.Round(turned, 1);
            return;
        }
        var by = (_lastPointer - _dragStart) / _scale;
        if (_shiftDown) by = Math.Abs(by.X) >= Math.Abs(by.Y) ? by.WithY(0) : by.WithX(0);
        (_photoMoved.X, _photoMoved.Y) = (photo.X + by.X, photo.Y + by.Y);
    }

    private void ReleasePhoto(EditorViewModel ed, Underlay? moved)
    {
        if (moved != null) ed.PlaceUnderlay(moved);
        else if (ed.UnderlayImage is { } image && ed.Project.Underlay is { } photo && photo.Contains(image, ToWorld(_dragStart)))
            ed.MarkUnderlay(photo.ToPicture(image, ToWorld(_dragStart)));
    }

    // ------------------------------------------------------------------ all sizes

    /// <summary>Names of the sizes whose outlines were drawn last.</summary>
    public IReadOnlyList<string> DrawnSizes => _drawnSizes;
    private readonly List<string> _drawnSizes = [];

    /// <summary>The outlines of the other sizes in the colours of the nested print; the active one is the pattern itself.</summary>
    private void DrawSizes(DrawingContext ctx, EditorViewModel ed)
    {
        _drawnSizes.Clear();
        var sizes = ed.AllSizes;
        for (var i = 0; i < sizes.Count; i++)
        {
            if (sizes[i].Name == ed.Project.ActiveProfile) continue;
            _drawnSizes.Add(sizes[i].Name);
            var pen = new Pen(SizeBrush(i), 1.1);
            foreach (var piece in sizes[i].Project.Pieces)
            {
                if (ed.Project.FindPiece(piece.Source.Id) is not { } shown || Line(piece) is not { Count: >= 3 } line) continue;
                // the same in both sizes: a coloured line over the outline would only confuse
                if (ed.Evaluated.Piece(shown.Id) is { } own && Same(Line(own), line)) continue;
                ctx.DrawGeometry(null, pen, Polyline(line.Select(p => p + Place(shown)), true));
            }
        }

        List<Vec2> Line(EvaluatedPiece piece) => ed.ShowSeamAllowance ? piece.CutLine : piece.SeamLine;
        static bool Same(List<Vec2> a, List<Vec2> b) => a.Count == b.Count && a.Zip(b).All(p => Vec2.Distance(p.First, p.Second) < 0.01);
    }

    private void DrawSizeLegend(DrawingContext ctx, EditorViewModel ed)
    {
        var sizes = ed.AllSizes;
        if (sizes.Count == 0) return;
        var texts = sizes.Select((s, i) => s.Name == ed.Project.ActiveProfile
            ? new FormattedText(s.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(UiFont.FontFamily, FontStyle.Normal, FontWeight.Bold), 12, P.Accent)
            : new FormattedText(s.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiFont, 12, SizeBrush(i))).ToList();
        const double gap = 12, height = 18;
        double x = 8, y = 6;
        var places = new List<Point>();
        foreach (var t in texts)
        {
            if (x > 8 && x + t.Width + 8 > Bounds.Width - 16) (x, y) = (8, y + height);
            places.Add(new Point(x, y));
            x += t.Width + gap;
        }
        var width = places.Zip(texts).Max(p => p.First.X + p.Second.Width) + 8;
        ctx.DrawRectangle(P.LabelBack, null, new Rect(8, 8, width, y + height + 4), 4, 4);
        foreach (var (at, text) in places.Zip(texts)) ctx.DrawText(text, at + new Point(8, 8));
    }

    private IBrush SizeBrush(int index)
    {
        var color = Color.Parse(NestedSizes.StyleOf(index).Color);
        if (P != CanvasPalette.Dark) return new SolidColorBrush(color);
        // the print colours are too dark for the dark canvas
        byte Lighter(byte c) => (byte)(c + (255 - c) * 0.45);
        return new SolidColorBrush(Color.FromRgb(Lighter(color.R), Lighter(color.G), Lighter(color.B)));
    }
}
