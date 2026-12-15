using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SewingCAD.Core.Export;
using CoreDrawing = SewingCAD.Core.Export.Drawing;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Shows a vector <see cref="CoreDrawing"/> (instruction figures) scaled to the available width.</summary>
public sealed class DrawingView : Control
{
    public static readonly StyledProperty<CoreDrawing?> DrawingProperty =
        AvaloniaProperty.Register<DrawingView, CoreDrawing?>(nameof(Drawing));

    /// <summary>Largest height in pixels (the figure keeps its aspect ratio).</summary>
    public static readonly StyledProperty<double> MaxDrawingHeightProperty =
        AvaloniaProperty.Register<DrawingView, double>(nameof(MaxDrawingHeight), 420);

    static DrawingView()
    {
        AffectsMeasure<DrawingView>(DrawingProperty, MaxDrawingHeightProperty);
        AffectsRender<DrawingView>(DrawingProperty);
    }

    public CoreDrawing? Drawing
    {
        get => GetValue(DrawingProperty);
        set => SetValue(DrawingProperty, value);
    }

    public double MaxDrawingHeight
    {
        get => GetValue(MaxDrawingHeightProperty);
        set => SetValue(MaxDrawingHeightProperty, value);
    }

    private static readonly Typeface Font = new(FontFamily.Default);

    protected override Size MeasureOverride(Size availableSize)
    {
        var d = Drawing;
        if (d == null || d.Bounds.Width <= 0 || d.Bounds.Height <= 0) return new Size(0, 0);
        var natural = d.Bounds.Width * d.PaperScale * 37.8; // printed size at 96 dpi
        var w = double.IsInfinity(availableSize.Width) ? natural : Math.Min(availableSize.Width, Math.Max(natural, availableSize.Width * 0.6));
        var h = w * d.Bounds.Height / d.Bounds.Width;
        if (h > MaxDrawingHeight)
        {
            h = MaxDrawingHeight;
            w = h * d.Bounds.Width / d.Bounds.Height;
        }
        return new Size(w, h);
    }

    public override void Render(DrawingContext ctx)
    {
        var d = Drawing;
        if (d == null || d.Bounds.Width <= 0 || d.Bounds.Height <= 0) return;
        var s = Math.Min(Bounds.Width / d.Bounds.Width, Bounds.Height / d.Bounds.Height); // px per drawing cm
        var ox = (Bounds.Width - d.Bounds.Width * s) / 2;
        var oy = (Bounds.Height - d.Bounds.Height * s) / 2;
        Point P(Vec2 v) => new(ox + (v.X - d.Bounds.X) * s, oy + (v.Y - d.Bounds.Y) * s);
        var pxPerPaperMm = s / d.PaperScale / 10; // pixels per printed millimetre

        foreach (var item in d.Items)
        {
            switch (item)
            {
                case PolylinePrimitive pl when pl.Points.Count > 1:
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(P(pl.Points[0]), pl.Fill != null);
                        for (var i = 1; i < pl.Points.Count; i++) c.LineTo(P(pl.Points[i]));
                        c.EndFigure(pl.Closed);
                    }
                    var width = Math.Max(0.6, pl.WidthMm * pxPerPaperMm);
                    var dash = pl.DashMm == null ? null : new DashStyle(pl.DashMm.Select(x => x * pxPerPaperMm / width), 0);
                    var pen = new Pen(Brush(pl.Color), width, dash, PenLineCap.Flat, PenLineJoin.Round);
                    ctx.DrawGeometry(pl.Fill != null ? Brush(pl.Fill) : null, pen, g);
                    break;
                }
                case CirclePrimitive c:
                    ctx.DrawEllipse(c.Fill != null ? Brush(c.Fill) : null, new Pen(Brush(c.Color), Math.Max(0.5, c.WidthMm * pxPerPaperMm)),
                        P(c.Center), c.Radius * s, c.Radius * s);
                    break;
                case TextPrimitive t:
                {
                    var size = Math.Max(6, t.Size * s);
                    var ft = new FormattedText(t.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Font, size, Brush(t.Color));
                    var at = P(t.At);
                    var dx = t.Anchor switch { TextAnchor.Middle => -ft.Width / 2, TextAnchor.End => -ft.Width, _ => 0 };
                    // drawing text positions are baselines
                    var origin = new Point(at.X + dx, at.Y - ft.Baseline);
                    if (Math.Abs(t.Rotation) > 0.01)
                    {
                        using (ctx.PushTransform(Matrix.CreateTranslation(-at.X, -at.Y) * Matrix.CreateRotation(t.Rotation * Math.PI / 180) * Matrix.CreateTranslation(at.X, at.Y)))
                            ctx.DrawText(ft, origin);
                    }
                    else ctx.DrawText(ft, origin);
                    break;
                }
            }
        }
    }

    private static readonly Dictionary<string, IBrush> Brushes = [];

    private static IBrush Brush(string hex)
    {
        lock (Brushes)
        {
            if (!Brushes.TryGetValue(hex, out var b))
                Brushes[hex] = b = new SolidColorBrush(Color.TryParse(hex, out var c) ? c : Colors.Black);
            return b;
        }
    }
}
