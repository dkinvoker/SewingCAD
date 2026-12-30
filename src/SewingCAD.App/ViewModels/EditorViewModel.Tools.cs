using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>Canvas tools: choosing seams by clicking edges, the tape measure and groups of selected points.</summary>
public partial class EditorViewModel
{
    // ------------------------------------------------------------------ point selection

    private readonly HashSet<string> _selectedPoints = [];
    private bool _keepPointGroup;

    /// <summary>All selected points; <see cref="SelectedPointName"/> is the one selected last.</summary>
    public IReadOnlyCollection<string> SelectedPoints => _selectedPoints;
    public bool HasPointGroup => _selectedPoints.Count > 1;
    public string PointGroupText => Loc.Instance.Format("PointsSelected", _selectedPoints.Count);

    public bool IsPointSelected(string name) => _selectedPoints.Contains(name);

    public void SelectPoints(IEnumerable<string> names, bool add = false)
    {
        if (!add) _selectedPoints.Clear();
        foreach (var n in names.Where(n => CurrentPiece?.FindPoint(n) != null)) _selectedPoints.Add(n);
        var primary = SelectedPointName != null && _selectedPoints.Contains(SelectedPointName) ? SelectedPointName : _selectedPoints.LastOrDefault();
        SetPrimaryPoint(primary);
    }

    /// <summary>Adds a point to the selection, or takes it out.</summary>
    public void TogglePoint(string name)
    {
        if (_selectedPoints.Remove(name)) SetPrimaryPoint(SelectedPointName == name ? _selectedPoints.LastOrDefault() : SelectedPointName);
        else
        {
            _selectedPoints.Add(name);
            SetPrimaryPoint(name);
        }
    }

    /// <summary>Changes the point selected last without giving up the group.</summary>
    public void SetPrimaryPoint(string? name)
    {
        _keepPointGroup = true;
        SelectedPointName = name;
        _keepPointGroup = false;
        PointSelectionChanged();
    }

    private void PointSelectionChanged()
    {
        foreach (var p in Points) p.IsSelected = _selectedPoints.Contains(p.Name);
        FindReferencedPoints();
        OnPropertyChanged(nameof(HasPointGroup));
        OnPropertyChanged(nameof(PointGroupText));
        RequestRedraw();
    }

    private void PrunePointSelection()
    {
        if (_selectedPoints.RemoveWhere(n => CurrentPiece?.FindPoint(n) == null) == 0) return;
        OnPropertyChanged(nameof(HasPointGroup));
        OnPropertyChanged(nameof(PointGroupText));
    }

    public void MoveSelectedPoints(double dx, double dy)
    {
        if (CurrentPiece is not { } piece || _selectedPoints.Count == 0) return;
        var names = _selectedPoints.ToList();
        if (SelectedPointName is { } primary && names.Remove(primary)) names.Insert(0, primary);
        DragPoints(piece, names, dx, dy);
    }

    public void RemoveSelectedPoints()
    {
        if (CurrentPiece is not { } piece || _selectedPoints.Count == 0) return;
        var names = _selectedPoints.ToList();
        Apply(p =>
        {
            foreach (var n in names) ProjectEditor.RemovePoint(p, piece.Id, n);
        });
        SelectedPointName = null;
    }

    [RelayCommand]
    private void AlignPointsVertically() => AlignPoints(true);

    [RelayCommand]
    private void AlignPointsHorizontally() => AlignPoints(false);

    private void AlignPoints(bool vertical)
    {
        if (CurrentPiece is not { } piece || SelectedPointName is not { } reference || !HasPointGroup) return;
        var names = _selectedPoints.ToList();
        Apply(p => ProjectEditor.AlignPoints(p, piece.Id, names, reference, vertical));
    }

    // ------------------------------------------------------------------ seams by clicking

    private readonly List<(string Piece, int Edge)> _seamDraft = [];
    private string? _seamToRedo;
    private string? _lastPickedSeam;

    /// <summary>Edges clicked so far for the first side of a seam.</summary>
    public IReadOnlyList<(string Piece, int Edge)> SeamDraft => _seamDraft;

    /// <summary>The seam whose card is highlighted; the canvas shows both of its sides.</summary>
    public Seam? HighlightedSeam => Seams.FirstOrDefault(s => s.IsHighlighted)?.Model;
    public bool ShowsSeams => Tool == EditorTool.Seam || SideTabIndex == 4;

    partial void OnSideTabIndexChanged(int value) => RequestRedraw();

    public void HighlightSeam(string? seamId)
    {
        foreach (var s in Seams) s.IsHighlighted = s.Model.Id == seamId;
        RequestRedraw();
    }

    /// <summary>Chooses the edges of an existing seam again by clicking them.</summary>
    public void PickSeamEdges(string seamId)
    {
        SelectedTabIndex = 0;
        Tool = EditorTool.Seam;
        ClearSeamDraft();
        _seamToRedo = seamId;
        HighlightSeam(seamId);
        OnPropertyChanged(nameof(ToolHint));
    }

    /// <summary>Forgets the edges clicked so far. Returns false when there was nothing to forget.</summary>
    public bool ClearSeamDraft()
    {
        var any = _seamDraft.Count > 0 || _seamToRedo != null;
        _seamDraft.Clear();
        _seamToRedo = _lastPickedSeam = null;
        OnPropertyChanged(nameof(ToolHint));
        RequestRedraw();
        return any;
    }

    /// <summary>
    /// A click on an outline edge with the seam tool. The first click is one side, the second the other side and creates
    /// the seam. With <paramref name="extend"/> (Shift) the edge continues the side clicked last, or is taken out of it.
    /// </summary>
    public void SeamClick(string pieceId, int edge, bool extend)
    {
        var piece = Project.FindPiece(pieceId);
        if (piece == null || edge < 0 || edge >= piece.Outline.Count) return;
        if (piece.Outline[edge].IsFold)
        {
            Status = L["SeamOnFold"];
            return;
        }
        var clicked = (pieceId, edge);
        if (extend && _seamDraft.Count == 0 && _lastPickedSeam is { } last && Project.Seams.FirstOrDefault(s => s.Id == last) is { } seam)
        {
            var side = seam.SideB().ToList();
            if (seam.SideA().Contains(clicked)) Status = L["SeamEdgeOtherSide"];
            else if (!side.Contains(clicked)) Apply(p => ProjectEditor.AddSeamEdge(p, last, false, pieceId, edge));
            else if (side.Count > 1) Apply(_ => seam.SetEdges(seam.SideA().ToList(), side.Where(e => e != clicked).ToList()));
            ShowPickedSeam(last);
            return;
        }
        if (_seamDraft.Count == 0 || extend)
        {
            if (!_seamDraft.Remove(clicked)) _seamDraft.Add(clicked);
            if (_seamToRedo == null) HighlightSeam(null);
            _lastPickedSeam = null;
            Status = "";
            OnPropertyChanged(nameof(ToolHint));
            RequestRedraw();
            return;
        }
        if (_seamDraft.Contains(clicked) && _seamDraft.Count > 1)
        {
            Status = L["SeamEdgeOtherSide"];
            return;
        }

        var sideA = _seamDraft.ToList();
        var redo = _seamToRedo;
        string? id = null;
        var same = Project.Seams.FirstOrDefault(s => s.Id != redo && SameEdges(s, sideA, clicked));
        if (same != null) id = same.Id;
        else
            Apply(p =>
            {
                var target = redo == null ? null : p.Seams.FirstOrDefault(s => s.Id == redo);
                target ??= ProjectEditor.AddSeam(p, sideA[0].Piece, sideA[0].Edge, pieceId, edge);
                target.SetEdges(sideA, [clicked]);
                id = target.Id;
            });
        ClearSeamDraft();
        _lastPickedSeam = id;
        if (id != null) ShowPickedSeam(id);
    }

    private static bool SameEdges(Seam s, List<(string, int)> a, (string, int) b)
    {
        bool Is(IEnumerable<(string, int)> x, IEnumerable<(string, int)> y) => x.ToHashSet().SetEquals(y);
        return Is(s.SideA(), a) && Is(s.SideB(), [b]) || Is(s.SideB(), a) && Is(s.SideA(), [b]);
    }

    private void ShowPickedSeam(string id)
    {
        SideTabIndex = 4;
        HighlightSeam(id);
        OnPropertyChanged(nameof(ToolHint));
        if (Seams.FirstOrDefault(s => s.IsHighlighted) is not { } row) return;
        SeamShown?.Invoke(this, row);
        if (Status == "") Status = $"{row.Name}: {row.LengthDetails}";
    }

    /// <summary>Length comparison shown at the pointer before the second side is clicked.</summary>
    public string? SeamPreview(string pieceId, int edge)
    {
        if (Project.FindPiece(pieceId) is not { } piece || edge < 0 || edge >= piece.Outline.Count) return null;
        if (piece.Outline[edge].IsFold) return L["SeamOnFold"];
        var seam = new Seam();
        if (!seam.SetEdges(_seamDraft.Count > 0 ? _seamDraft : [(pieceId, edge)], [(pieceId, edge)])) return null;
        var m = SeamCheck.Measure(Evaluated, seam);
        if (m.Error != null) return m.Error;
        if (_seamDraft.Count == 0) return Loc.Numbers($"{m.A:0.0} cm");
        return Loc.Numbers($"{m.A:0.0} : {m.B:0.0} cm  ") + (m.Ok ? "✓" : Loc.Numbers($"⚠ {m.Excess:+0.0;-0.0} cm"));
    }

    // ------------------------------------------------------------------ darts, slash and spread

    /// <summary>Size of the next dart and how far the next cut opens (formulas).</summary>
    [ObservableProperty] private string _dartWidth = "3";
    [ObservableProperty] private string _dartDepth = "10";
    [ObservableProperty] private string _slashAmount = "5";
    [ObservableProperty] private bool _slashParallel;

    /// <summary>Tip of the dart to be transferred by the next click on an edge.</summary>
    public string? PickedDart { get; private set; }
    public OutlineSpot? SlashStart { get; private set; }

    /// <summary>Forgets the picked dart or the start of the cut. Returns false when there was nothing to forget.</summary>
    public bool ClearConstruction()
    {
        var any = PickedDart != null || SlashStart != null;
        PickedDart = null;
        SlashStart = null;
        OnPropertyChanged(nameof(ToolHint));
        RequestRedraw();
        return any;
    }

    public void PickDart(string tip)
    {
        PickedDart = PickedDart == tip ? null : tip;
        OnPropertyChanged(nameof(ToolHint));
        RequestRedraw();
    }

    /// <summary>A click on an edge with the dart tool: moves the picked dart there, or draws a new one.</summary>
    public void DartClick(OutlineSpot at)
    {
        if (CurrentPiece is not { } piece) return;
        var picked = PickedDart;
        ClearConstruction();
        if (picked != null)
        {
            if (Apply(p => ProjectEditor.TransferDart(p, piece.Id, picked, at))) Status = L["DartMoved"];
        }
        else Apply(p => ProjectEditor.AddDart(p, piece.Id, at, DartWidth, DartDepth));
    }

    public void RemovePickedDart()
    {
        if (CurrentPiece is not { } piece || PickedDart is not { } tip) return;
        ClearConstruction();
        Apply(p => ProjectEditor.RemoveDart(p, piece.Id, tip));
    }

    /// <summary>A click on an edge with the cutting tool: the first one is where the cut opens, the second where it ends.</summary>
    public void SlashClick(OutlineSpot at)
    {
        if (CurrentPiece is not { } piece) return;
        if (SlashStart is not { } start)
        {
            SlashStart = at;
            OnPropertyChanged(nameof(ToolHint));
            RequestRedraw();
            return;
        }
        string? variable = null;
        ClearConstruction();
        if (Apply(p => variable = ProjectEditor.SlashAndSpread(p, piece.Id, start, at, SlashAmount, SlashParallel)))
            Status = Loc.Instance.Format("SlashDone", variable!);
    }
}
