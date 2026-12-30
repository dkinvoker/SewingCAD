using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;

namespace SewingCAD.App.Controls;

/// <summary>The sheets of a printout laid next to each other, with the outlines of the pieces on them.</summary>
public sealed class SheetMap : Control
{
    public static readonly StyledProperty<PrintLayout?> LayoutProperty = AvaloniaProperty.Register<SheetMap, PrintLayout?>(nameof(Layout));
    /// <summary>Paper that is printed.</summary>
    public static readonly StyledProperty<IBrush?> SheetProperty = AvaloniaProperty.Register<SheetMap, IBrush?>(nameof(Sheet));
    public static readonly StyledProperty<IBrush?> SheetBorderProperty = AvaloniaProperty.Register<SheetMap, IBrush?>(nameof(SheetBorder));
    public static readonly StyledProperty<IBrush?> OutlineProperty = AvaloniaProperty.Register<SheetMap, IBrush?>(nameof(Outline));
    public static readonly StyledProperty<IBrush?> LabelProperty = AvaloniaProperty.Register<SheetMap, IBrush?>(nameof(Label));

    static SheetMap() => AffectsRender<SheetMap>(LayoutProperty, SheetProperty, SheetBorderProperty, OutlineProperty, LabelProperty);

    public PrintLayout? Layout { get => GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }
    public IBrush? Sheet { get => GetValue(SheetProperty); set => SetValue(SheetProperty, value); }
    public IBrush? SheetBorder { get => GetValue(SheetBorderProperty); set => SetValue(SheetBorderProperty, value); }
    public IBrush? Outline { get => GetValue(OutlineProperty); set => SetValue(OutlineProperty, value); }
    public IBrush? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Layout is not { } layout) return;
        var (w, h) = (layout.Columns * layout.SheetWidth, layout.Rows * layout.SheetHeight);
        var scale = Math.Min((Bounds.Width - 2) / w, (Bounds.Height - 2) / h);
        if (scale <= 0) return;
        var origin = new Point((Bounds.Width - w * scale) / 2, (Bounds.Height - h * scale) / 2);
        Point Map(Vec2 v) => origin + new Point(v.X * scale, v.Y * scale);

        // sheets left out are gaps: only the printed ones are drawn as paper
        var border = new Pen(SheetBorder, 1);
        foreach (var tile in layout.Tiles)
            context.DrawRectangle(Sheet, border, new Avalonia.Rect(Map(new Vec2(tile.Area.X, tile.Area.Y)), Map(new Vec2(tile.Area.Right, tile.Area.Bottom))));

        var pen = new Pen(Outline, 1);
        foreach (var line in layout.Drawing.Items.OfType<PolylinePrimitive>().Where(l => l.Closed && l.Points.Count > 2))
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(Map(line.Points[0]), false);
                foreach (var p in line.Points.Skip(1)) g.LineTo(Map(p));
                g.EndFigure(true);
            }
            context.DrawGeometry(null, pen, geometry);
        }

        var size = Math.Clamp(layout.SheetHeight * scale * 0.2, 8, 13);
        foreach (var tile in layout.Tiles)
        {
            var id = new FormattedText(tile.Id, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElementFont()), size, Label);
            if (id.Width < tile.Area.Width * scale - 4) context.DrawText(id, Map(new Vec2(tile.Area.X, tile.Area.Y)) + new Point(3, 1));
        }
    }

    private FontFamily TextElementFont() => GetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty);
}
