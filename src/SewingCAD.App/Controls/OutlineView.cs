using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SewingCAD.Core.Geometry;

namespace SewingCAD.App.Controls;

/// <summary>A small picture of a pattern: the outlines of its pieces, fitted into the control.</summary>
public sealed class OutlineView : Control
{
    public static readonly StyledProperty<IReadOnlyList<IReadOnlyList<Vec2>>?> OutlinesProperty =
        AvaloniaProperty.Register<OutlineView, IReadOnlyList<IReadOnlyList<Vec2>>?>(nameof(Outlines));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<OutlineView, IBrush?>(nameof(Stroke));

    static OutlineView() => AffectsRender<OutlineView>(OutlinesProperty, StrokeProperty);

    public IReadOnlyList<IReadOnlyList<Vec2>>? Outlines
    {
        get => GetValue(OutlinesProperty);
        set => SetValue(OutlinesProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Outlines is not { Count: > 0 } outlines) return;
        var box = Core.Geometry.Rect.FromPoints(outlines.SelectMany(o => o));
        if (box.Width <= 0 || box.Height <= 0) return;
        var scale = Math.Min((Bounds.Width - 2) / box.Width, (Bounds.Height - 2) / box.Height);
        var origin = new Point((Bounds.Width - box.Width * scale) / 2, (Bounds.Height - box.Height * scale) / 2);
        Point Map(Vec2 v) => origin + new Point((v.X - box.X) * scale, (v.Y - box.Y) * scale);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
            foreach (var outline in outlines)
            {
                g.BeginFigure(Map(outline[0]), false);
                foreach (var v in outline.Skip(1)) g.LineTo(Map(v));
                g.EndFigure(true);
            }
        context.DrawGeometry(null, new Pen(Stroke, 1), geometry);
    }
}
