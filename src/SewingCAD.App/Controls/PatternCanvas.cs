using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Interactive 2D drafting canvas: zoom/pan, select and drag points/pieces, draw points, lines, curves and embroidery.</summary>
public sealed partial class PatternCanvas : Control
{
    public static readonly StyledProperty<EditorViewModel?> EditorProperty =
        AvaloniaProperty.Register<PatternCanvas, EditorViewModel?>(nameof(Editor));

    private double _scale = 6; // px per cm
    private Vector _offset = new(40, 40);
    private bool _fitted;

    private enum DragMode { None, Pan, Point, Edge, Piece, Embroidery, PenHandle, Marquee, Shape, Notion, Walk, Underlay }

    /// <summary>The pointer has to move this far (px) before a press becomes a drag: a click must not change the pattern.</summary>
    private const double DragThreshold = 4;
    /// <summary>How near (px) points snap, and from which zoom on the steps are millimetres.</summary>
    private const double SnapReach = 8, FineScale = 40;

    private DragMode _drag;
    private bool _dragStarted;
    private Point _dragStart;
    private Point _lastPointer;
    private Piece? _dragPiece;
    private Vec2 _dragDelta;
    /// <summary>Points held by the pointer (one, a group or both ends of an edge); the first is the one under it.</summary>
    private List<string> _dragPoints = [];
    private PointDrag? _pointDrag;
    private Vec2 _shapeStart;
    private string? _lineStart;
    private readonly List<Vec2> _stroke = [];
    private Point? _hover;
    private readonly PenDraft _pen = new();
    private Vec2 _penWorld;
    /// <summary>The handles being pulled out of the point pressed with the pen, relative to it.</summary>
    private Vec2? _penIn, _penOut;
    private NotionDrag? _notionDrag;
    /// <summary>The right button is down: a drag pans, a click opens the menu.</summary>
    private bool _rightDown;
    /// <summary>Edge pressed with Shift: a click adds it to the selection, a drag draws a frame.</summary>
    private int _shiftEdge = -1;
    /// <summary>Where a point was picked last, and whether the press now is another click there: it picks the next one.</summary>
    private Point? _pickedAt;
    private bool _pickNext;
    private bool _steppingBack;
    private bool _spaceDown;
    private bool _shiftDown;
    private bool _ctrlDown;
    private bool _altDown;
    private int _hoverEdge = -1;
    /// <summary>What is being drawn: the evaluated project or, while points are dragged, the one it would become.</summary>
    private EvaluatedProject? _shown;
    // seam tool: edge of any piece under the pointer
    private (string Piece, int Edge)? _hoverSeamEdge;
    // tape measure (canvas cm); the end is null while it follows the pointer
    private MeasureSpot? _measureStart;
    private MeasureSpot? _measureEnd;

    /// <summary>A place the tape is held at: free on the canvas or, with a piece, on its point or outline.</summary>
    private readonly record struct MeasureSpot(Vec2 At, EvaluatedPiece? Piece, string Name);

    /// <summary>Text shown next to the tape measure, the hovered edge or the line being drawn.</summary>
    public string? MeasureText { get; private set; }

    /// <summary>The pattern as it would be if the points being dragged were let go now.</summary>
    public EvaluatedProject? LivePattern => _drag is DragMode.Point or DragMode.Edge && _dragStarted ? _pointDrag?.Current(_altDown) : null;

    /// <summary>The edge being drawn with the pen as it would be if the button were let go now: its flattened points, or null.</summary>
    public IReadOnlyList<Vec2>? PenEdge { get; private set; }

    /// <summary>Lengths written on the edges at the last drawing.</summary>
    public IReadOnlyList<string> EdgeTexts => _edgeTexts;
    private readonly List<string> _edgeTexts = [];
    private readonly List<Rect> _edgeLabels = [];

    /// <summary>The menu of the last right click.</summary>
    public MenuFlyout? OpenMenu { get; private set; }

    private double GridStep => _scale >= FineScale ? Snapper.FineGrid : Snapper.Grid;

    public PatternCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        LayoutUpdated += (_, _) => StayUnderPointer();
    }

    public EditorViewModel? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    public double Scale => _scale;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorProperty)
        {
            if (change.OldValue is EditorViewModel old)
            {
                old.RedrawRequested -= OnRedraw;
                old.FitRequested -= OnFitRequested;
                old.PropertyChanged -= OnEditorPropertyChanged;
                if (old.CancelDrag == CancelDrag) old.CancelDrag = null;
            }
            if (change.NewValue is EditorViewModel ed)
            {
                ed.RedrawRequested += OnRedraw;
                ed.FitRequested += OnFitRequested;
                ed.PropertyChanged += OnEditorPropertyChanged;
                ed.CancelDrag = CancelDrag;
            }
            ResetTool();
            _fitted = false;
            InvalidateVisual();
        }
    }

    private void OnRedraw(object? sender, EventArgs e)
    {
        // the pattern changed under the tape
        if (_measureStart is { } start && Editor is { } ed && new[] { start.Piece, _measureEnd?.Piece }.Any(p => p != null && !ed.Evaluated.Pieces.Contains(p)))
            _measureStart = _measureEnd = null;
        // the last point drawn was deleted: there is nothing to go on from
        if (!_steppingBack && _pen.Previous is { } last && Editor?.CurrentPiece?.FindPoint(last) == null) ResetTool();
        InvalidateVisual();
    }
    private void OnFitRequested(object? sender, EventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(ZoomToFit);

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(EditorViewModel.Tool) or nameof(EditorViewModel.SelectedPiece))) return;
        var drawn = Editor?.DrawnPieceId;
        ResetTool();
        if (e.PropertyName == nameof(EditorViewModel.Tool) && Editor?.Tool == EditorTool.Walk) Focus(); // arrows and Enter are meant for the drawing
        // undo gives the piece back as a new object: the line goes on from where it ended before
        if (drawn != null && Editor is { Tool: EditorTool.Pen, CurrentEvaluated: { } piece } ed && piece.Source.Id == drawn && _pen.Resume(piece)) ed.DrawnPieceId = drawn;
    }

    private double? _top;

    /// <summary>The tool bar above gets another row when an edge is selected. The pattern must not jump then, least of all
    /// between pressing and letting go of the mouse button.</summary>
    private void StayUnderPointer()
    {
        var top = TopLevel.GetTopLevel(this) is { } window && IsEffectivelyVisible ? this.TranslatePoint(default, window)?.Y : null;
        if (top is { } now && _top is { } before && now != before && _fitted)
        {
            var up = new Vector(0, before - now);
            _offset += up;
            _dragStart += up;
            _lastPointer += up;
            if (_hover is { } h) _hover = h + up;
            InvalidateVisual();
        }
        _top = top;
    }

    // ---------------------------------------------------------------- transforms

    private Point ToScreen(Vec2 w) => new(w.X * _scale + _offset.X, w.Y * _scale + _offset.Y);
    private Vec2 ToWorld(Point s) => new((s.X - _offset.X) / _scale, (s.Y - _offset.Y) / _scale);
    private static Vec2 Layout(Piece p) => new(p.LayoutX, p.LayoutY);
    /// <summary>Where a piece is drawn: its layout place, or on its way to a new one.</summary>
    private Vec2 Place(Piece p) => _drag == DragMode.Piece && _dragPiece == p ? Layout(p) + _dragDelta : Layout(p);

    /// <summary>Where a place of a piece is shown on the canvas.</summary>
    public Point Locate(Piece piece, Vec2 p) => ToScreen(p + Layout(piece));

    public void ZoomToFit() => Fit(invalidate: true);

    private void Fit(bool invalidate)
    {
        var ev = Editor?.Evaluated;
        if (ev == null || Bounds.Width < 50 || Bounds.Height < 50) return;
        Core.Geometry.Rect? all = null;
        foreach (var p in ev.Pieces)
        {
            if (p.Points.Count == 0) continue;
            var b = p.Bounds;
            var r = new Core.Geometry.Rect(b.X + p.Source.LayoutX, b.Y + p.Source.LayoutY, b.Width, b.Height);
            all = all == null ? r : all.Value.Union(r);
        }
        if (Editor!.Walk is not null) all = WalkBounds();
        else if (ShowsPhoto && Editor!.Project.Underlay!.Corners(Editor.UnderlayImage!) is var corners)
            all = Core.Geometry.Rect.FromPoints(corners) is var photo && all is { } drawn ? drawn.Union(photo) : photo;
        if (all is not { } a || a.Width <= 0 || a.Height <= 0)
        {
            _scale = 6;
            _offset = new Vector(40, 40);
        }
        else
        {
            a = a.Inflate(1);
            // the hint, the scale bar and the pointer position lie along the lower edge
            const double margin = 14;
            var bottom = Bounds.Height < 300 ? margin : Editor!.ShowCanvasHint ? 70 : 42;
            var (w, h) = (Bounds.Width - 2 * margin, Bounds.Height - margin - bottom);
            _scale = Math.Clamp(Math.Min(w / a.Width, h / a.Height), 0.5, 80);
            _offset = new Vector(margin - a.X * _scale + (w - a.Width * _scale) / 2, margin - a.Y * _scale + (h - a.Height * _scale) / 2);
        }
        _fitted = true;
        if (invalidate) InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? around = null)
    {
        var c = around ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var w = ToWorld(c);
        _scale = Math.Clamp(_scale * factor, 0.3, 200);
        _offset = new Vector(c.X - w.X * _scale, c.Y - w.Y * _scale);
        InvalidateVisual();
    }
}
