using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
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
    public bool SelectedEdgeIsCurve => HasSelectedEdge && !HasEdgeGroup && CurrentPiece!.Outline[SelectedEdgeIndex].Kind != SegmentKind.Line;
    public bool SelectedEdgeIsLine => HasSelectedEdge && !HasEdgeGroup && CurrentPiece!.Outline[SelectedEdgeIndex].Kind == SegmentKind.Line;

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
        EditorTool.Walk => L["HintWalk"],
        EditorTool.Underlay => L[_markA != null && _markB == null ? "HintUnderlaySecond" : _markB != null ? "HintUnderlayMarked" : "HintUnderlay"],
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
        EditorTool.Underlay => _markA != null && _markB == null ? "ShortUnderlaySecond" : _markB != null ? "ShortUnderlayMarked" : "ShortUnderlay",
        EditorTool.Select when HasSelectedEdge => "ShortEdge",
        _ => "Short" + Tool,
    }];

    partial void OnToolChanged(EditorTool value)
    {
        ClearSeamDraft();
        ClearConstruction();
        PrepareShapeTool();
        ForgetWalk();
        NotifyPieceTools();
        OnPropertyChanged(nameof(ToolHint));
        OnPropertyChanged(nameof(ShowFirstSteps));
    }

    /// <summary>True when the project has no pieces yet.</summary>
    public bool IsEmptyProject => Project.Pieces.Count == 0;

    /// <summary>The canvas of an empty project shows a "first steps" card until a tool to draw with is picked.</summary>
    public bool ShowFirstSteps => IsEmptyProject && !HasUnderlay && Tool == EditorTool.Select;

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
        var (piece, edges) = (CurrentPiece!.Id, SelectedEdgeIndexes);
        Piece? facing = null;
        if (!Apply(p => facing = ProjectEditor.WithNewPiecesPlaced(p, () => ProjectEditor.FacingFromEdges(p, piece, edges, FacingWidth)))) return;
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
            var fold = !seg.IsFold;
            foreach (var i in SelectedEdgeIndexes) piece.Outline[i].IsFold = fold;
            piece.CutOnFold = piece.Outline.Any(s => s.IsFold);
        });
    }

    // ---------------------------------------------------------------- pen

    /// <summary>
    /// Pen click at (x, y) in piece space, or on an existing point. Adds a point (unless one was hit) and an outline
    /// edge from <paramref name="previous"/>. With <paramref name="outgoing"/> (the handle pulled out of the previous point) or
    /// <paramref name="incoming"/> (the one on the near side of the new point) the edge is a curve, see
    /// <see cref="PenDraft.Curve"/>. Returns the point name.
    /// </summary>
    /// <param name="closes">The edge closes the outline: the piece gets what it still needs, see <see cref="ProjectEditor.FinishOutline"/>.</param>
    public string? PenClick(Piece piece, string? previous, string? hitPoint, double x, double y, Vec2? outgoing, Vec2? incoming, bool closes = false)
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
                var at = ProjectEvaluator.EvaluatePoints(p, piece);
                ProjectEditor.AddPenEdge(p, piece.Id, previous, name, PenDraft.Curve(at[previous], outgoing, at[name], incoming));
            }
            if (closes) FinishDrawnPiece(p, piece);
            result = name;
        });
        if (result != null) SelectedPointName = result;
        if (result != null && closes) TellWhatWasDrawn();
        return result;
    }

    /// <summary>Backspace with the pen: takes back the last edge or point drawn. Returns the point the line ends at now.</summary>
    public string? PenStepBack(Piece piece, string last, bool removePoint)
    {
        string? now = null;
        Apply(p => now = ProjectEditor.StepBack(p, piece.Id, last, removePoint));
        SelectedPointName = now;
        return now;
    }

    /// <summary>The piece whose outline is being drawn and so may still be open; set by the canvas.</summary>
    public string? DrawnPieceId
    {
        get => _drawnPieceId;
        set
        {
            if (_drawnPieceId == value) return;
            _drawnPieceId = value;
            ListErrors();
            ScheduleCheck();
            foreach (var row in Pieces) row.Refresh();
        }
    }

    /// <summary>The piece has an error; an outline that is still being drawn may be open.</summary>
    internal bool IsBroken(EvaluatedPiece? piece) =>
        piece is not { IsValid: true } && !(piece != null && piece.Source.Id == DrawnPieceId && piece.Errors.All(e => e.IsOpenOutline));

    private string? _drawnPieceId;

    private void ListErrors() =>
        SyncStrings(Errors, Evaluated.Errors.Concat(Evaluated.Pieces.SelectMany(p => p.Errors.Where(e => !e.IsOpenOutline || p.Source.Id != DrawnPieceId))).Select(e => e.ToString()).ToList());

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
