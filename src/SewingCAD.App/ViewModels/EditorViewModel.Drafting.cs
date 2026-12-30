using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>A block in the "New piece from block" menu.</summary>
public sealed record BlockItem(string Id, string Name, string Description);

/// <summary>Drafting tools: pen, block library, edge editing and tool hints.</summary>
public partial class EditorViewModel
{
    public bool HasSelectedEdge => CurrentPiece is { } p && SelectedEdgeIndex >= 0 && SelectedEdgeIndex < p.Outline.Count;
    public bool SelectedEdgeIsCurve => HasSelectedEdge && CurrentPiece!.Outline[SelectedEdgeIndex].Kind != SegmentKind.Line;
    public bool SelectedEdgeIsLine => HasSelectedEdge && CurrentPiece!.Outline[SelectedEdgeIndex].Kind == SegmentKind.Line;

    public IReadOnlyList<BlockItem> Blocks =>
        BlockLibrary.All.Select(b => new BlockItem(b.Id, b.Name(Loc.Instance.Language), b.Description(Loc.Instance.Language))).ToList();

    /// <summary>Short instruction for the active tool, shown on the canvas.</summary>
    public string ToolHint => L["Tool" + Tool] + ": " + Tool switch
    {
        EditorTool.Pen => L["HintPen"],
        EditorTool.Point => L["HintPoint"],
        EditorTool.Line => L["HintLine"],
        EditorTool.Curve => L["HintCurve"],
        EditorTool.Embroidery => L["HintEmbroidery"],
        EditorTool.Seam => L[_seamDraft.Count > 0 ? "HintSeamSecond" : _lastPickedSeam != null ? "HintSeamDone" : "HintSeam"],
        EditorTool.Measure => L["HintMeasure"],
        EditorTool.Dart => L[PickedDart != null ? "HintDartMove" : "HintDart"],
        EditorTool.Slash => L[SlashStart != null ? "HintSlashEnd" : "HintSlash"],
        EditorTool.Shape => L[HasShapeDraft ? "HintShapeSize" : "HintShape"],
        EditorTool.Select when HasSelectedEdge => L["HintEdge"],
        _ => L["HintSelect"],
    };

    /// <summary>The line on the drawing: short enough to be read whole; <see cref="ToolHint"/> is in the "?" tooltip.</summary>
    public string ToolHintShort => L["Tool" + Tool] + ": " + L[Tool switch
    {
        EditorTool.Seam => _seamDraft.Count > 0 ? "ShortSeamSecond" : _lastPickedSeam != null ? "ShortSeamDone" : "ShortSeam",
        EditorTool.Dart => PickedDart != null ? "ShortDartMove" : "ShortDart",
        EditorTool.Slash => SlashStart != null ? "ShortSlashEnd" : "ShortSlash",
        EditorTool.Shape => HasShapeDraft ? "ShortShapeSize" : "ShortShape",
        EditorTool.Select when HasSelectedEdge => "ShortEdge",
        _ => "Short" + Tool,
    }];

    partial void OnToolChanged(EditorTool value)
    {
        ClearSeamDraft();
        ClearConstruction();
        PrepareShapeTool();
        OnPropertyChanged(nameof(ToolHint));
        OnPropertyChanged(nameof(ShowFirstSteps));
    }

    /// <summary>True when the project has no pieces yet.</summary>
    public bool IsEmptyProject => Project.Pieces.Count == 0;

    /// <summary>The canvas of an empty project shows a "first steps" card until a tool to draw with is picked.</summary>
    public bool ShowFirstSteps => IsEmptyProject && Tool == EditorTool.Select;

    [RelayCommand]
    private void AddBlock(string blockId)
    {
        string? id = null;
        if (Apply(p => id = BlockLibrary.Insert(p, blockId).Id))
        {
            SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == id);
            Tool = EditorTool.Select;
            RequestFit();
        }
        OnPropertyChanged(nameof(IsEmptyProject));
        OnPropertyChanged(nameof(ShowFirstSteps));
    }

    /// <summary>Creates an empty piece and switches to the pen so the outline can be drawn by clicking.</summary>
    [RelayCommand]
    private void DrawNewPiece()
    {
        var name = UniqueName(L["PieceDefaultName"] + " ", n => Project.Pieces.Any(p => p.Name == n));
        string? id = null;
        Apply(p =>
        {
            var piece = ProjectEditor.AddPiece(p, name);
            piece.LayoutX = p.Pieces.Count <= 1 ? 0 : p.Pieces.Where(x => x != piece).Max(x => x.LayoutX) + 70;
            id = piece.Id;
        });
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == id);
        Tool = EditorTool.Pen;
        OnPropertyChanged(nameof(IsEmptyProject));
        OnPropertyChanged(nameof(ShowFirstSteps));
    }

    [RelayCommand]
    private void SplitSelectedEdge()
    {
        if (!HasSelectedEdge) return;
        SplitEdgeAt(CurrentPiece!, SelectedEdgeIndex, 0.5);
    }

    /// <summary>Finished width of a new facing, a formula in cm.</summary>
    [ObservableProperty] private string _facingWidth = "5";

    /// <summary>Makes a facing of the selected edge as a new piece.</summary>
    [RelayCommand]
    private void MakeFacing()
    {
        if (!HasSelectedEdge) return;
        var (piece, edge) = (CurrentPiece!.Id, SelectedEdgeIndex);
        Piece? facing = null;
        if (!Apply(p => facing = ProjectEditor.FacingFromEdges(p, piece, [edge], FacingWidth))) return;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == facing!.Id);
        RequestFit();
        Status = Loc.Instance.Format("FacingMade", facing!.Name);
    }

    public void SplitEdgeAt(Piece piece, int edge, double t)
    {
        string? name = null;
        if (Apply(p => name = ProjectEditor.SplitEdge(p, piece.Id, edge, t)))
        {
            SelectedEdgeIndex = -1;
            SelectedPointName = name;
        }
    }

    [RelayCommand]
    private void CurveSelectedEdge()
    {
        if (!SelectedEdgeIsLine) return;
        var piece = CurrentPiece!;
        var edge = SelectedEdgeIndex;
        // slight bulge so the user immediately sees it is a curve; handles can then be dragged
        if (Apply(p => ProjectEditor.MakeEdgeCurve(p, piece.Id, edge, bulge: 0.12)))
        {
            ShowConstruction = true;
            OnSelectedEdgeIndexChanged(edge);
        }
    }

    [RelayCommand]
    private void StraightenSelectedEdge()
    {
        if (!SelectedEdgeIsCurve) return;
        var piece = CurrentPiece!;
        var edge = SelectedEdgeIndex;
        if (Apply(p => ProjectEditor.MakeEdgeStraight(p, piece.Id, edge))) OnSelectedEdgeIndexChanged(edge);
    }

    [RelayCommand]
    private void ToggleFoldSelectedEdge()
    {
        if (!HasSelectedEdge) return;
        var piece = CurrentPiece!;
        var seg = piece.Outline[SelectedEdgeIndex];
        Apply(_ =>
        {
            seg.IsFold = !seg.IsFold;
            piece.CutOnFold = piece.Outline.Any(s => s.IsFold);
        });
    }

    // ---------------------------------------------------------------- pen

    /// <summary>
    /// Pen click at (x, y) in piece space, or on an existing point. Adds a point (unless one was hit) and an outline
    /// edge from <paramref name="previous"/>. When <paramref name="handle"/> is given (the pointer was dragged), the
    /// new edge becomes a smooth cubic curve whose end tangent follows the drag. Returns the point name.
    /// </summary>
    public string? PenClick(Piece piece, string? previous, string? hitPoint, double x, double y, Vec2? handle)
    {
        string? result = null;
        Apply(p =>
        {
            (x, y) = StartHere(piece, x, y);
            var name = hitPoint;
            if (name == null)
            {
                name = NextPointName(piece);
                ProjectEditor.SetPoint(p, piece.Id, name, Fmt(x), Fmt(y));
            }
            if (previous != null && previous != name)
            {
                var seg = ProjectEditor.AddSegment(p, piece.Id, previous, name);
                if (handle is { } h && Evaluated.Piece(piece.Id)?.Points.TryGetValue(previous, out var a) == true)
                {
                    var b = new Vec2(x, y);
                    if (hitPoint != null && Evaluated.Piece(piece.Id)!.Points.TryGetValue(hitPoint, out var hb)) b = hb;
                    // first handle: continue the previous edge's direction if it was a curve, otherwise ⅓ towards b
                    var c1 = a + (b - a) / 3;
                    var prevSeg = piece.Outline.Count >= 2 ? piece.Outline[^2] : null;
                    if (prevSeg is { Kind: SegmentKind.Cubic, Control2: { } pc } && prevSeg.To == previous &&
                        Evaluated.Piece(piece.Id)!.Points.TryGetValue(pc, out var pcv))
                        c1 = a + (a - pcv).Normalized * (Vec2.Distance(a, b) / 3);
                    var c2 = b - h;
                    var n1 = ProjectEditor.NextPointName(piece, "h");
                    ProjectEditor.SetPoint(p, piece.Id, n1, Fmt(c1.X), Fmt(c1.Y), construction: true);
                    var n2 = ProjectEditor.NextPointName(piece, "h");
                    ProjectEditor.SetPoint(p, piece.Id, n2, Fmt(c2.X), Fmt(c2.Y), construction: true);
                    seg.Kind = SegmentKind.Cubic;
                    seg.Control1 = n1;
                    seg.Control2 = n2;
                }
            }
            result = name;
        });
        if (result != null) SelectedPointName = result;
        return result;
    }

    /// <summary>The first point of an empty piece becomes its origin: the piece is moved to the click and the point is 0; 0.</summary>
    private static (double X, double Y) StartHere(Piece piece, double x, double y)
    {
        if (piece.Points.Count > 0) return (x, y);
        piece.LayoutX = Math.Round(piece.LayoutX + x, 2);
        piece.LayoutY = Math.Round(piece.LayoutY + y, 2);
        return (0, 0);
    }

    private static string Fmt(double v) => Expression.FormatNumber(Math.Round(v, 2));

    /// <summary>Asks the canvas to zoom to fit (after inserting a block).</summary>
    public event EventHandler? FitRequested;
    private void RequestFit() => FitRequested?.Invoke(this, EventArgs.Empty);
}
