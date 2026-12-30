using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>What else can be picked on the canvas: several edges, notions, inner lines and whole pieces.</summary>
public partial class EditorViewModel
{
    // ---------------------------------------------------------------- several edges

    private readonly List<Segment> _selectedEdges = [];
    private bool _keepEdgeGroup;

    /// <summary>More than one edge is selected; <see cref="SelectedEdgeIndex"/> is the one clicked last.</summary>
    public bool HasEdgeGroup => _selectedEdges.Count > 1;
    public bool HasSingleEdge => HasSelectedEdge && !HasEdgeGroup;
    public bool IsEdgeSelected(Segment edge) => _selectedEdges.Contains(edge);

    /// <summary>The selected edges in the order of the outline.</summary>
    public IReadOnlyList<int> SelectedEdgeIndexes =>
        CurrentPiece is not { } piece || !HasSelectedEdge ? [] : Enumerable.Range(0, piece.Outline.Count).Where(i => i == SelectedEdgeIndex || _selectedEdges.Contains(piece.Outline[i])).ToList();

    public string EdgeGroupText => Loc.Instance.Format("EdgesSelected", _selectedEdges.Count,
        Loc.Numbers($"{CurrentEvaluated?.Edges.Where(e => _selectedEdges.Contains(e.Source)).Sum(e => e.Length) ?? 0:0.0}"));

    /// <summary>Adds an edge to the selection, or takes it out.</summary>
    public void ToggleEdge(int index)
    {
        if (CurrentPiece is not { } piece || index < 0 || index >= piece.Outline.Count) return;
        SelectedPointName = null;
        var edge = piece.Outline[index];
        if (!_selectedEdges.Remove(edge)) _selectedEdges.Add(edge);
        SetPrimaryEdge(_selectedEdges.Count == 0 ? -1 : piece.Outline.IndexOf(_selectedEdges[^1]));
    }

    /// <summary>A plain click on one edge of a group keeps the group, so that it can be dragged.</summary>
    public void SetPrimaryEdge(int index)
    {
        _keepEdgeGroup = true;
        SelectedEdgeIndex = index;
        _keepEdgeGroup = false;
        EdgeSelectionChanged();
        RequestRedraw();
    }

    public void SelectOnlyEdge(int index)
    {
        _selectedEdges.Clear();
        SetPrimaryEdge(index);
    }

    /// <summary>After an edit some edges may be gone.</summary>
    private void SyncEdgeGroup()
    {
        if (!HasSelectedEdge)
        {
            _selectedEdges.Clear();
            return;
        }
        var outline = CurrentPiece!.Outline;
        _selectedEdges.RemoveAll(e => !outline.Contains(e));
        if (_selectedEdges.Contains(outline[SelectedEdgeIndex])) return;
        _selectedEdges.Clear();
        _selectedEdges.Add(outline[SelectedEdgeIndex]);
    }

    // ---------------------------------------------------------------- notions and inner lines

    /// <summary>The notion picked on the canvas.</summary>
    [ObservableProperty] private Accessory? _selectedNotion;
    /// <summary>The inner line (slit, pocket place, fold line) picked on the canvas.</summary>
    [ObservableProperty] private Segment? _selectedLine;
    /// <summary>The piece itself was clicked, not one of its parts: arrows and Delete are meant for it.</summary>
    [ObservableProperty] private bool _isPieceSelected;

    partial void OnSelectedNotionChanged(Accessory? value)
    {
        if (value != null) ClearSelection(except: nameof(SelectedNotion));
        foreach (var a in Accessories) a.SelectionChanged();
        RequestRedraw();
    }

    partial void OnSelectedLineChanged(Segment? value)
    {
        if (value != null) ClearSelection(except: nameof(SelectedLine));
        foreach (var l in InternalLines) l.SelectionChanged();
        RequestRedraw();
    }

    partial void OnIsPieceSelectedChanged(bool value)
    {
        if (value) ClearSelection(except: nameof(IsPieceSelected));
        NotifyPieceTools();
    }

    /// <summary>Nothing on the canvas is selected any more; the piece whose properties are shown stays.</summary>
    public void ClearSelection() => ClearSelection("");

    private void ClearSelection(string except)
    {
        SelectedPointName = null;
        SelectedEdgeIndex = -1;
        if (except != nameof(SelectedNotion)) SelectedNotion = null;
        if (except != nameof(SelectedLine)) SelectedLine = null;
        if (except != nameof(IsPieceSelected)) IsPieceSelected = false;
    }

    /// <summary>Notions are on the fourth tab; the view scrolls to the card.</summary>
    public void ShowNotionCard()
    {
        if (SelectedNotion == null) return;
        SideTabIndex = 3;
        OnPropertyChanged(nameof(SelectedNotion));
    }

    public void MoveNotion(Accessory notion, double dx, double dy, NotionPart part = NotionPart.Whole)
    {
        var (x, y) = part == NotionPart.End ? (notion.X2 ?? "", notion.Y2 ?? "") : (notion.X, notion.Y);
        if (!Apply(p => ProjectEditor.MoveAccessory(p, notion.Id, dx, dy, part))) return;
        var (nowX, nowY) = part == NotionPart.End ? (notion.X2, notion.Y2) : (notion.X, notion.Y);
        var changes = new List<string>();
        if (nowX != x && !FormulaMath.IsNumber(x)) changes.Add($"x: {x} → {nowX}");
        if (nowY != y && !FormulaMath.IsNumber(y)) changes.Add($"y: {y} → {nowY}");
        if (changes.Count > 0) Status = Loc.Instance.Format("FormulaChanged", string.Join("  ·  ", changes));
    }

    /// <summary>The points of an inner line that can be moved without changing the outline.</summary>
    public static IReadOnlyList<string> FreeEnds(Piece piece, Segment line) =>
        new[] { line.From, line.To }.Distinct().Where(n => !piece.Outline.Any(s => s.From == n || s.To == n || s.Control1 == n || s.Control2 == n)).ToList();

    public void RemoveSelectedLine()
    {
        if (CurrentPiece is not { } piece || SelectedLine is not { } line) return;
        SelectedLine = null;
        Apply(p => ProjectEditor.RemoveInternalLine(p, piece, line));
    }

    /// <summary>Delete: whatever is selected.</summary>
    public bool RemoveSelection()
    {
        if (CurrentPiece == null) return false;
        if (SelectedPointName != null) RemoveSelectedPoints();
        else if (HasSelectedEdge) RemoveSelectedEdge();
        else if (SelectedNotion is { } notion)
        {
            SelectedNotion = null;
            Apply(p => p.Accessories.Remove(notion));
        }
        else if (SelectedLine != null) RemoveSelectedLine();
        else if (IsPieceSelected)
        {
            var name = CurrentPiece.Name;
            RemovePiece();
            Status = Loc.Instance.Format("PieceRemoved", name);
        }
        else return false;
        return true;
    }

    /// <summary>An arrow key; a whole piece only changes its place on the table and takes bigger steps.</summary>
    public bool MoveSelection(double dx, double dy)
    {
        if (CurrentPiece is not { } piece) return false;
        if (SelectedPointName != null) MoveSelectedPoints(dx, dy);
        else if (HasSelectedEdge) MoveSelectedEdge(dx, dy);
        else if (SelectedNotion is { } notion) MoveNotion(notion, dx, dy);
        else if (SelectedLine is { } line)
        {
            if (FreeEnds(piece, line) is { Count: > 0 } ends) Nudge(ends, dx, dy);
            else Status = L["LineOnOutline"];
        }
        else if (IsPieceSelected)
            Apply(_ => (piece.LayoutX, piece.LayoutY) = (Math.Round(piece.LayoutX + 10 * dx, 2), Math.Round(piece.LayoutY + 10 * dy, 2)), "nudge:" + piece.Id, coalesce: true);
        else return false;
        return true;
    }

    // ---------------------------------------------------------------- whole pieces

    /// <summary>The copied piece; it can be pasted into the next project opened as well.</summary>
    private static PieceClip? _clip;
    public bool CanPastePiece => _clip != null;

    [RelayCommand]
    private void CopyPiece()
    {
        if (CurrentPiece is not { } piece) return;
        _clip = ProjectEditor.CopyPiece(Project, piece.Id);
        Status = Loc.Instance.Format("PieceCopied", piece.Name);
    }

    [RelayCommand]
    private void PastePiece()
    {
        if (_clip is not { } clip) return;
        Piece? made = null;
        if (!Apply(p => made = ProjectEditor.PastePiece(p, clip))) return;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == made!.Id);
        IsPieceSelected = true;
        Status = Loc.Instance.Format("PiecePasted", made!.Name);
    }

    [RelayCommand]
    private void TurnPiece(PieceTurn turn)
    {
        if (CurrentPiece is not { } piece || !Apply(p => ProjectEditor.TurnPiece(p, piece.Id, turn))) return;
        if (turn != PieceTurn.FlipHorizontal && !Project.IsObject && piece.Placement.Region != "flat") Status = L["TurnedIn3D"];
    }

    public bool IsNotch(string point) => CurrentPiece?.Notches.Contains(point) == true;

    /// <summary>Makes a notch at the selected point, or takes it away.</summary>
    [RelayCommand]
    private void ToggleNotch()
    {
        if (CurrentPiece is not { } piece || SelectedPointName is not { } point) return;
        Apply(_ =>
        {
            if (!piece.Notches.Remove(point)) piece.Notches.Add(point);
        });
    }
}
