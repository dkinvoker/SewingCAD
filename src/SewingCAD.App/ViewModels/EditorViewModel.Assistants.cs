using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>A size of a standard table that can be ticked.</summary>
public sealed partial class SizeChoice(string name, bool present) : ObservableObject
{
    public string Name { get; } = name;
    /// <summary>For screen readers: a chip that says "S" explains nothing.</summary>
    public string Label => Loc.Instance.Format("SizeNamed", Name);
    /// <summary>The project already has it; its values stay as they are.</summary>
    public bool IsPresent { get; } = present;
    [ObservableProperty] private bool _isChosen = present;
}

/// <summary>Standard sizes, and pieces drafted from an edge: waistband, slanted pocket, fly.</summary>
public sealed partial class EditorViewModel
{
    // ---------------------------------------------------------------- sizes

    private int? _sizeTable;
    private List<SizeChoice> _sizeChoices = [];

    public IReadOnlyList<string> SizeTableNames => SizeTables.All.Select(t => L["SizeTable_" + t]).ToList();

    /// <summary>The table shown in the Measurements tab; at first the one for the audience of the project.</summary>
    public int SizeTableIndex
    {
        get => _sizeTable ?? Array.IndexOf(SizeTables.All, SizeTables.For(Project));
        set
        {
            if (value < 0 || value == SizeTableIndex) return;
            _sizeTable = value;
            NotifySizes();
        }
    }

    /// <summary>Sizes of the table. Those of the project are ticked and stay.</summary>
    public IReadOnlyList<SizeChoice> SizeChoices
    {
        get
        {
            var names = SizeTables.SizesOf(SizeTables.All[SizeTableIndex]);
            // the ticks survive as long as the table and the sizes of the project are the same
            if (!_sizeChoices.Select(c => (c.Name, c.IsPresent)).SequenceEqual(names.Select(n => (n, Project.FindProfile(n) != null))))
                _sizeChoices = names.Select(n => new SizeChoice(n, Project.FindProfile(n) != null)).ToList();
            return _sizeChoices;
        }
    }

    private void NotifySizes()
    {
        OnPropertyChanged(nameof(SizeTableIndex));
        OnPropertyChanged(nameof(SizeChoices));
    }

    /// <summary>Adds the ticked sizes; with none ticked the whole table.</summary>
    [RelayCommand]
    private void AddSizes()
    {
        var chosen = SizeChoices.Where(c => c.IsChosen && !c.IsPresent).Select(c => c.Name).ToList();
        var table = SizeTables.All[SizeTableIndex];
        SizesAdded? done = null;
        if (!Apply(p => done = SizeTables.Add(p, table, chosen.Count == 0 ? null : chosen))) return;
        NotifySizes();
        Status = done!.Added.Count == 0 ? L["SizesNothingNew"]
            : Loc.Instance.Format("SizesAdded", string.Join(", ", done.Added))
              + (done.Unmatched.Count == 0 ? "" : " " + Loc.Instance.Format("SizesUnmatched", string.Join(", ", done.Unmatched)));
    }

    // ---------------------------------------------------------------- pieces from an edge

    /// <summary>A panel that hangs from the waist: only there do these pieces make sense.</summary>
    private EvaluatedPiece? WaistPanel => HasSelectedEdge && !CurrentPiece!.Outline[SelectedEdgeIndex].IsFold && CurrentPiece.Outline.Count >= 4
        && CurrentPiece.Placement is { Top: > 15, Region: "front" or "back" or "leg-front" or "leg-back" } && CurrentEvaluated is { IsValid: true } made && made.Edges.Count == CurrentPiece.Outline.Count ? made : null;

    /// <summary>The selected edge is the waist of a panel.</summary>
    public bool SelectedEdgeIsWaist => WaistPanel is { } p && p.Edges[SelectedEdgeIndex].Points is var q
        && Math.Abs(q[^1].X - q[0].X) > Math.Abs(q[^1].Y - q[0].Y) && q.Average(x => x.Y) < p.SeamLine.Min(x => x.Y) + 5;

    public bool SelectedEdgeTakesPocket => !HasEdgeGroup && PocketCornerOfEdge != null;

    private string? PocketCornerOfEdge
    {
        get
        {
            if (WaistPanel is not { } p || !p.Source.Placement.Region.EndsWith("front", StringComparison.Ordinal)) return null;
            var corner = ProjectEditor.PocketCorner(p, SelectedEdgeIndex);
            // there is a pocket at this corner already: its opening is sewn to the bag
            bool Opening((string Piece, int Edge) e) => e.Piece == p.Source.Id && e.Edge < p.Source.Outline.Count && (p.Source.Outline[e.Edge].From == corner || p.Source.Outline[e.Edge].To == corner);
            return Project.Seams.Any(s => s.AllEdges().Any(Opening) && !s.IsSelfSeam() && s.AllEdges().Any(e => e.Piece != p.Source.Id) && s.AllEdges().Where(e => e.Piece != p.Source.Id).All(e => Project.FindPiece(e.Piece)?.Placement.Region == "flat")) ? null : corner;
        }
    }

    /// <summary>The selected edge is the centre front of a pair, at the waist.</summary>
    public bool SelectedEdgeTakesFly
    {
        get
        {
            if (HasEdgeGroup || WaistPanel is not { } p || !p.Source.MirroredPair || !p.Source.Placement.Region.EndsWith("front", StringComparison.Ordinal)) return false;
            var q = p.Edges[SelectedEdgeIndex].Points;
            var upper = q[0].Y < q[^1].Y ? q[0] : q[^1];
            return Math.Abs(q[^1].Y - q[0].Y) > Math.Abs(q[^1].X - q[0].X) && upper.Y < p.SeamLine.Min(x => x.Y) + 5
                && Math.Abs(upper.X) < p.SeamLine.Max(x => Math.Abs(x.X)) * 0.4;
        }
    }

    private void NotifyAssistants()
    {
        OnPropertyChanged(nameof(SelectedEdgeIsWaist));
        OnPropertyChanged(nameof(SelectedEdgeTakesPocket));
        OnPropertyChanged(nameof(SelectedEdgeTakesFly));
    }

    [ObservableProperty] private string _waistbandHeight = "4";
    [ObservableProperty] private string _waistbandOverlap = "3";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaistbandOpens))]
    private int _waistbandOpeningIndex;

    public bool WaistbandOpens => WaistbandOpeningIndex != (int)WaistbandOpening.None;
    public IReadOnlyList<string> WaistbandOpenings => Enum.GetNames<WaistbandOpening>().Select(n => L["WaistbandOpening_" + n]).ToList();

    /// <summary>Drafts a waistband for the whole waist, starting from the selected edge.</summary>
    [RelayCommand]
    private void MakeWaistband()
    {
        if (!SelectedEdgeIsWaist) return;
        var (piece, edge) = (CurrentPiece!.Id, SelectedEdgeIndex);
        var spec = new WaistbandSpec(WaistbandHeight, WaistbandOverlap) { Opening = (WaistbandOpening)WaistbandOpeningIndex };
        var panels = 0;
        MadeFromEdge(p =>
        {
            var edges = ProjectEditor.EdgesAround(p, piece, edge);
            panels = edges.Count;
            return ProjectEditor.AddWaistband(p, edges, spec);
        });
        // front and back not sewn at the side yet: the band only fits the selected piece
        if (panels == 1) Status += " " + L["WaistbandOnePanel"];
    }

    [ObservableProperty] private string _pocketAcross = "3.5";
    [ObservableProperty] private string _pocketDown = "17";
    [ObservableProperty] private string _pocketBagWidth = "16";
    [ObservableProperty] private string _pocketBagDepth = "29";

    [RelayCommand]
    private void MakeSlantPocket()
    {
        if (PocketCornerOfEdge is not { } corner) return;
        var piece = CurrentPiece!.Id;
        MadeFromEdge(p => ProjectEditor.AddSlantPocket(p, piece, corner, new SlantPocketSpec(PocketAcross, PocketDown, PocketBagWidth, PocketBagDepth)).Facing, "PocketMade");
    }

    [ObservableProperty] private string _flyLength = "16";
    [ObservableProperty] private string _flyWidth = "4";

    [RelayCommand]
    private void MakeFly()
    {
        if (!SelectedEdgeTakesFly) return;
        var (piece, edge) = (CurrentPiece!.Id, SelectedEdgeIndex);
        MadeFromEdge(p => ProjectEditor.AddZipFly(p, piece, edge, FlyLength, FlyWidth).Facing, "FlyMade");
    }

    /// <summary>Runs an assistant, then selects the piece it made and shows the whole pattern.</summary>
    private void MadeFromEdge(Func<Project, Piece> make, string? status = null)
    {
        Piece? made = null;
        if (!Apply(p => made = ProjectEditor.WithNewPiecesPlaced(p, () => make(p)))) return;
        SelectedEdgeIndex = -1;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == made!.Id);
        RequestFit();
        Status = status == null ? Loc.Instance.Format("FacingMade", made!.Name) : L[status];
    }
}
