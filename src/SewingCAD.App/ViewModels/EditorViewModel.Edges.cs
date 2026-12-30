using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>Dragging points and edges, the length of the selected edge and what the selected point is calculated from.</summary>
public partial class EditorViewModel
{
    /// <summary>Moves points with their curve handles and says how the formula of the first one changed.</summary>
    public bool DragPoints(Piece piece, IReadOnlyCollection<string> names, double dx, double dy, bool breakHandles = false) =>
        ApplyAndExplain(piece, names, p => ProjectEditor.DragPoints(p, piece.Id, names, dx, dy, breakHandles));

    private bool ApplyAndExplain(Piece piece, IEnumerable<string> names, Action<Project> edit)
    {
        var before = names.Select(piece.FindPoint).OfType<PatternPoint>().Select(p => (Point: p, p.X, p.Y)).ToList();
        if (!Apply(edit)) return false;
        foreach (var (point, x, y) in before)
        {
            // a number that became another number says nothing the canvas does not show
            var changes = new List<string>();
            if (point.X != x && !FormulaMath.IsNumber(x)) changes.Add($"{point.Name}.x: {x} → {point.X}");
            if (point.Y != y && !FormulaMath.IsNumber(y)) changes.Add($"{point.Name}.y: {y} → {point.Y}");
            if (changes.Count == 0) continue;
            Status = Loc.Instance.Format("FormulaChanged", string.Join("  ·  ", changes));
            break;
        }
        return true;
    }

    private Segment? SelectedEdge => HasSelectedEdge ? CurrentPiece!.Outline[SelectedEdgeIndex] : null;

    /// <summary>Length of the selected edge; a straight one takes a number or a formula.</summary>
    public string SelectedEdgeLength
    {
        get => CurrentEvaluated?.Edges.FirstOrDefault(e => e.Source == SelectedEdge) is { } edge ? Loc.Numbers($"{edge.Length:0.0#}") : "";
        set
        {
            if (!SelectedEdgeIsLine || string.IsNullOrWhiteSpace(value) || value.Trim() == SelectedEdgeLength) return;
            var (piece, edge) = (CurrentPiece!, SelectedEdgeIndex);
            var ends = new[] { SelectedEdge!.To, SelectedEdge.From };
            if (ApplyAndExplain(piece, ends, p => ProjectEditor.SetEdgeLength(p, piece.Id, edge, value.Trim()))) HintFormula(value);
        }
    }

    /// <summary>The ends of the selected edges, first those of the one clicked last.</summary>
    public IReadOnlyList<string> EdgePoints =>
        SelectedEdge is not { } first ? [] : [.. new[] { first }.Concat(SelectedEdgeIndexes.Select(i => CurrentPiece!.Outline[i])).SelectMany(s => new[] { s.From, s.To }).Distinct()];

    /// <summary>Arrow keys: like a drag, an end of the fold stays on its line.</summary>
    private void Nudge(IReadOnlyCollection<string> names, double dx, double dy)
    {
        var piece = CurrentPiece!;
        if (ProjectEditor.FoldSlide(piece, CurrentEvaluated!.Points, names) is { } along)
        {
            var way = dx * along.X + dy * along.Y;
            (dx, dy) = (way * along.X, way * along.Y);
            if (Math.Abs(way) < 1e-9)
            {
                Status = L["StaysOnFold"];
                return;
            }
        }
        DragPoints(piece, names, dx, dy);
    }

    public void MoveSelectedEdge(double dx, double dy)
    {
        if (SelectedEdge != null) Nudge(EdgePoints, dx, dy);
    }

    /// <summary>Takes the selected edge out; its neighbours meet in one point.</summary>
    public void RemoveSelectedEdge()
    {
        if (!HasSelectedEdge) return;
        var (piece, edges) = (CurrentPiece!, SelectedEdgeIndexes.Select(i => CurrentPiece!.Outline[i]).ToList());
        if (!Apply(p =>
            {
                foreach (var edge in edges)
                    if (piece.Outline.IndexOf(edge) is >= 0 and var i) ProjectEditor.RemoveEdge(p, piece.Id, i);
            })) return;
        SelectedEdgeIndex = -1;
        Status = L["EdgeRemoved"];
    }

    private void EdgeSelectionChanged()
    {
        if (HasSelectedEdge) (SelectedNotion, SelectedLine, IsPieceSelected) = (null, null, false);
        SyncEdgeGroup();
        if (SelectedNotion is { } notion && !Project.Accessories.Contains(notion)) SelectedNotion = null;
        if (SelectedLine is { } line && CurrentPiece?.InternalLines.Contains(line) != true) SelectedLine = null;
        OnPropertyChanged(nameof(HasEdgeGroup));
        OnPropertyChanged(nameof(HasSingleEdge));
        OnPropertyChanged(nameof(EdgeGroupText));
        OnPropertyChanged(nameof(HasSelectedEdge));
        OnPropertyChanged(nameof(SelectedEdgeIsCurve));
        OnPropertyChanged(nameof(SelectedEdgeIsLine));
        OnPropertyChanged(nameof(SelectedEdgeLength));
        OnPropertyChanged(nameof(ToolHint));
        NotifyAssistants();
        foreach (var e in Edges) e.SelectionChanged();
    }

    // ---- where the selected point comes from

    /// <summary>The points used in the formulas of the selected point.</summary>
    public IReadOnlyList<(string PieceId, string Point)> ReferencedPoints { get; private set; } = [];

    private void FindReferencedPoints()
    {
        ReferencedPoints = CurrentPiece is { } piece && SelectedPointName is { } name && !HasPointGroup ? ProjectEditor.ReferencedPoints(Project, piece, name) : [];
        foreach (var row in Points) row.IsReferenced = ReferencedPoints.Contains((row.Piece.Id, row.Name));
    }
}
