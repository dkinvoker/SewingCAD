using Avalonia.Media;

namespace SewingCAD.App.Controls;

/// <summary>Colours of the drafting canvas for the light and the dark theme.</summary>
public sealed class CanvasPalette
{
    public required IBrush Background { get; init; }
    public required IPen MinorGrid { get; init; }
    public required IPen MajorGrid { get; init; }
    public required IPen CutPen { get; init; }
    public required IPen SelectedCutPen { get; init; }
    public required IPen SeamPen { get; init; }
    public required IPen InternalPen { get; init; }
    public required IPen ControlPen { get; init; }
    public required IPen EdgeHighlightPen { get; init; }
    public required IPen HoverEdgePen { get; init; }
    public required IPen PenPreview { get; init; }
    public required IPen ErrorPen { get; init; }
    public required IPen FoldPen { get; init; }
    public required IPen GrainPen { get; init; }
    public required IPen ScaleBarPen { get; init; }
    public required IPen CloseHintPen { get; init; }
    public required IPen AccessoryOutline { get; init; }
    public required IPen PointOutline { get; init; }
    /// <summary>The two sides of the seam being chosen or highlighted.</summary>
    public required IPen SeamSideA { get; init; }
    public required IPen SeamSideB { get; init; }
    /// <summary>Edges that already belong to a seam.</summary>
    public required IPen SewnEdge { get; init; }
    public required IPen MeasurePen { get; init; }
    /// <summary>The outline before the drag.</summary>
    public required IPen GhostPen { get; init; }
    /// <summary>From a point to the one it is in line with.</summary>
    public required IPen GuidePen { get; init; }
    /// <summary>Points the selected point is calculated from.</summary>
    public required IPen ReferencePen { get; init; }
    public required IPen EdgeLabelPen { get; init; }
    public required IPen ShapePen { get; init; }
    public required IPen MarqueePen { get; init; }
    public required IBrush MarqueeFill { get; init; }
    public required IBrush LabelBack { get; init; }
    public required IBrush Ink { get; init; }
    public required IBrush InkMuted { get; init; }
    public required IBrush Accent { get; init; }
    public required IBrush PatternPoint { get; init; }
    public required IBrush ConstructionPoint { get; init; }
    public required IBrush PointLabel { get; init; }
    public required IBrush Halo { get; init; }

    private static SolidColorBrush B(string hex, double opacity = 1) => new(Color.Parse(hex), opacity);

    public static readonly CanvasPalette Light = Create(dark: false);
    public static readonly CanvasPalette Dark = Create(dark: true);

    private static CanvasPalette Create(bool dark)
    {
        var ink = dark ? "#E5E7EB" : "#000000";
        var muted = dark ? "#9CA3AF" : "#696969";
        var accent = dark ? "#818CF8" : "#4F46E5";
        var orange = dark ? "#F0A35E" : "#E67E22";
        return new CanvasPalette
        {
            Background = B(dark ? "#1B1E24" : "#FBFBFD"),
            MinorGrid = new Pen(B(dark ? "#252931" : "#EEF0F4"), 1),
            MajorGrid = new Pen(B(dark ? "#323844" : "#DDE1E8"), 1),
            CutPen = new Pen(B(ink), 1.4),
            SelectedCutPen = new Pen(B(accent), 2.4),
            SeamPen = new Pen(B(dark ? "#E5E7EB" : muted), 1, new DashStyle([5, 3], 0)),
            InternalPen = new Pen(B(dark ? "#60A5FA" : "#1E5AA8"), 1.2),
            ControlPen = new Pen(B(orange), 1, new DashStyle([3, 3], 0)),
            EdgeHighlightPen = new Pen(B("#F59E0B"), 4),
            HoverEdgePen = new Pen(B(accent, 0.35), 6),
            PenPreview = new Pen(B(accent), 1.5, new DashStyle([4, 3], 0)),
            ErrorPen = new Pen(B(dark ? "#F87171" : "#B91C1C"), 1.5, new DashStyle([4, 2], 0)),
            FoldPen = new Pen(B(ink), 2, new DashStyle([10, 3, 2, 3], 0)),
            GrainPen = new Pen(B(ink), 1.2),
            ScaleBarPen = new Pen(B(dark ? "#C7CBD3" : "#374151"), 1.5),
            CloseHintPen = new Pen(B(dark ? "#4ADE80" : "#16A34A"), 2),
            AccessoryOutline = new Pen(B(dark ? "#C7CBD3" : "#374151"), 1),
            PointOutline = new Pen(B(dark ? "#1B1E24" : "#FFFFFF"), 1),
            SeamSideA = new Pen(B(accent), 5, lineCap: PenLineCap.Round),
            SeamSideB = new Pen(B(dark ? "#F472B6" : "#DB2777"), 5, lineCap: PenLineCap.Round),
            SewnEdge = new Pen(B(dark ? "#4ADE80" : "#16A34A", dark ? 0.45 : 0.8), 5),
            MeasurePen = new Pen(B(dark ? "#22D3EE" : "#0E7490"), 1.8),
            GhostPen = new Pen(B(dark ? "#F9FAFB" : muted, dark ? 0.8 : 0.6), 1.2),
            GuidePen = new Pen(B(dark ? "#FBCFE8" : "#DB2777"), 1.2, new DashStyle([6, 3], 0)),
            ReferencePen = new Pen(B(dark ? "#22D3EE" : "#0E7490"), 2),
            EdgeLabelPen = new Pen(B("#F59E0B"), 1),
            ShapePen = new Pen(B(accent), 2),
            MarqueePen = new Pen(B(accent), 1, new DashStyle([4, 3], 0)),
            MarqueeFill = B(accent, 0.1),
            LabelBack = B(dark ? "#2A2F38" : "#FFFFFF", 0.94),
            Ink = B(ink),
            InkMuted = B(muted),
            Accent = B(accent),
            PatternPoint = B(dark ? "#F87171" : "#C0392B"),
            ConstructionPoint = B(dark ? "#F0A35E" : "#B45309"),
            PointLabel = B(dark ? "#FCA5A5" : "#8B0000"),
            Halo = B(dark ? "#1B1E24" : "#FFFFFF"),
        };
    }
}
