using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SewingCAD.Core.Editing;

namespace SewingCAD.App.Controls;

/// <summary>
/// A body outline with one measurement drawn on it: a tape around the body or a line along it.
/// Drawn in a 200×430 space and scaled to fit; back measurements show the body from behind.
/// </summary>
public sealed class BodyDiagram : Control
{
    public static readonly StyledProperty<string?> MeasurementProperty = AvaloniaProperty.Register<BodyDiagram, string?>(nameof(Measurement));
    public static readonly StyledProperty<bool> FemaleProperty = AvaloniaProperty.Register<BodyDiagram, bool>(nameof(Female), true);

    static BodyDiagram() => AffectsRender<BodyDiagram>(MeasurementProperty, FemaleProperty);

    public BodyDiagram() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>English name of a standard measurement.</summary>
    public string? Measurement
    {
        get => GetValue(MeasurementProperty);
        set => SetValue(MeasurementProperty, value);
    }

    public bool Female
    {
        get => GetValue(FemaleProperty);
        set => SetValue(FemaleProperty, value);
    }

    /// <summary>Is the measurement taken on the back of the body?</summary>
    public static bool IsBackView(string? measurement) => measurement is "backWidth" or "backLength";

    public static bool Draws(string measurement) => ProjectTemplates.Standard.Any(m => m.Name == measurement);

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush b ? b : Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        var scale = Math.Min(Bounds.Width / 200, Bounds.Height / 430);
        if (scale <= 0) return;
        using var move = context.PushTransform(Matrix.CreateScale(scale, scale) *
                                               Matrix.CreateTranslation((Bounds.Width - 200 * scale) / 2, (Bounds.Height - 430 * scale) / 2));
        var body = new Pen(Brush("TextMutedBrush"), 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var fill = Brush("CodeBackgroundBrush");

        // half widths from the centre line; the two figures differ in shoulders, waist and hips
        var f = Female;
        double shoulder = f ? 34 : 42, chest = f ? 27 : 33, waist = f ? 19 : 27, hip = f ? 33 : 28;
        Geometry Outline(Action<StreamGeometryContext> draw)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) draw(c);
            return g;
        }
        // arms first, so that the trunk covers their tops
        foreach (var side in new[] { -1.0, 1.0 })
        {
            Point At(double x, double y) => new(100 + side * x, y);
            context.DrawGeometry(fill, body, Outline(c =>
            {
                c.BeginFigure(At(shoulder - 6, 86), true);
                c.CubicBezierTo(At(shoulder + 8, 90), At(shoulder + 7, 110), At(shoulder + 9, 140));
                c.LineTo(At(shoulder + 14, 165));
                c.LineTo(At(shoulder + 19, 226));
                c.QuadraticBezierTo(At(shoulder + 24, 244), At(shoulder + 18, 254));
                c.QuadraticBezierTo(At(shoulder + 11, 250), At(shoulder + 11, 227));
                c.LineTo(At(shoulder + 3, 167));
                c.LineTo(At(chest - 1, 120));
                c.EndFigure(true);
            }));
        }
        context.DrawGeometry(fill, body, Outline(c =>
        {
            c.BeginFigure(new Point(90, 58), true);
            c.LineTo(new Point(89, 76));
            c.QuadraticBezierTo(new Point(84, 82), new Point(100 - shoulder, 88));
            c.QuadraticBezierTo(new Point(100 - shoulder - 2, 100), new Point(100 - chest, 124));
            c.CubicBezierTo(new Point(100 - chest, 150), new Point(100 - waist, 160), new Point(100 - waist, 182));
            c.CubicBezierTo(new Point(100 - waist, 198), new Point(100 - hip, 204), new Point(100 - hip, 222));
            // left leg, crotch, right leg
            c.CubicBezierTo(new Point(100 - hip, 260), new Point(79, 300), new Point(81, 322));
            c.CubicBezierTo(new Point(76, 345), new Point(82, 385), new Point(85, 402));
            c.LineTo(new Point(74, 412));
            c.LineTo(new Point(95, 412));
            c.LineTo(new Point(93, 400));
            c.LineTo(new Point(96, 325));
            c.LineTo(new Point(100, 246));
            c.LineTo(new Point(104, 325));
            c.LineTo(new Point(107, 400));
            c.LineTo(new Point(105, 412));
            c.LineTo(new Point(126, 412));
            c.LineTo(new Point(115, 402));
            c.CubicBezierTo(new Point(118, 385), new Point(124, 345), new Point(119, 322));
            c.CubicBezierTo(new Point(121, 300), new Point(100 + hip, 260), new Point(100 + hip, 222));
            c.CubicBezierTo(new Point(100 + hip, 204), new Point(100 + waist, 198), new Point(100 + waist, 182));
            c.CubicBezierTo(new Point(100 + waist, 160), new Point(100 + chest, 150), new Point(100 + chest, 124));
            c.QuadraticBezierTo(new Point(100 + shoulder + 2, 100), new Point(100 + shoulder, 88));
            c.QuadraticBezierTo(new Point(116, 82), new Point(111, 76));
            c.LineTo(new Point(110, 58));
            c.EndFigure(true);
        }));
        context.DrawEllipse(fill, body, new Point(100, 38), 18, 24);
        var thin = new Pen(Brush("TextMutedBrush"), 0.8, new DashStyle([4, 4], 0));
        if (IsBackView(Measurement)) context.DrawLine(thin, new Point(100, 76), new Point(100, 222));

        Mark(context, Measurement, shoulder, chest, waist, hip);
    }

    private void Mark(DrawingContext context, string? measurement, double shoulder, double chest, double waist, double hip)
    {
        var accent = Brush("AccentBrush");
        var tape = new Pen(accent, 3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var behind = new Pen(accent, 1.6, new DashStyle([2.5, 2.5], 0));

        void Line(params Point[] points)
        {
            for (var i = 1; i < points.Length; i++) context.DrawLine(tape, points[i - 1], points[i]);
            context.DrawEllipse(accent, null, points[0], 3.5, 3.5);
            context.DrawEllipse(accent, null, points[^1], 3.5, 3.5);
        }
        // a tape around the body: the front half is seen, the back half is dashed
        void Around(double x, double y, double rx, double ry)
        {
            Geometry Half(bool front)
            {
                var g = new StreamGeometry();
                using var c = g.Open();
                c.BeginFigure(new Point(x - rx, y), false);
                c.ArcTo(new Point(x + rx, y), new Size(rx, ry), 0, false, front ? SweepDirection.CounterClockwise : SweepDirection.Clockwise);
                c.EndFigure(false);
                return g;
            }
            context.DrawGeometry(null, behind, Half(false));
            context.DrawGeometry(null, tape, Half(true));
        }

        switch (measurement)
        {
            case "height":
                context.DrawLine(new Pen(accent, 1, new DashStyle([3, 3], 0)), new Point(100, 14), new Point(184, 14));
                context.DrawLine(new Pen(accent, 1, new DashStyle([3, 3], 0)), new Point(100, 412), new Point(184, 412));
                Line(new Point(180, 14), new Point(180, 412));
                break;
            case "chest": Around(100, 128, chest + 1, 7); break;
            case "waist": Around(100, 182, waist + 1, 6); break;
            case "hip": Around(100, 224, hip + 1, 8); break;
            case "neck": Around(100, 72, 12, 5); break;
            case "head": Around(100, 28, 20, 6); break;
            case "thigh": Around(87, 262, 14, 5); break;
            case "upperArm": Around(100 + shoulder + 4, 126, 9, 4); break;
            case "wrist": Around(100 + shoulder + 15, 226, 7, 3); break;
            case "shoulder": Line(new Point(111, 77), new Point(100 + shoulder, 87)); break;
            case "backWidth": Line(new Point(100 - chest - 1, 112), new Point(100 + chest + 1, 112)); break;
            case "backLength": Line(new Point(100, 76), new Point(100, 182)); break;
            case "armLength": Line(new Point(100 + shoulder + 1, 87), new Point(100 + shoulder + 11, 164), new Point(100 + shoulder + 16, 227)); break;
            case "inseam": Line(new Point(99, 248), new Point(94.5, 325), new Point(91, 412)); break;
            case "rise":
                context.DrawLine(new Pen(accent, 1, new DashStyle([3, 3], 0)), new Point(100, 246), new Point(160, 246));
                context.DrawLine(new Pen(accent, 1, new DashStyle([3, 3], 0)), new Point(100 + waist, 182), new Point(160, 182));
                Line(new Point(156, 182), new Point(156, 246));
                break;
        }
    }
}
