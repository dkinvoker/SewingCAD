using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace SewingCAD.App.Controls;

/// <summary>A 20×20 line icon drawn in the surrounding text colour (buttons and tool toggles).</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    static Icon() => AffectsRender<Icon>(DataProperty, TextElement.ForegroundProperty);

    public Icon()
    {
        Width = Height = 20;
        IsHitTestVisible = false;
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } data) return;
        var pen = new Pen(GetValue(TextElement.ForegroundProperty), 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, pen, data);
    }
}
