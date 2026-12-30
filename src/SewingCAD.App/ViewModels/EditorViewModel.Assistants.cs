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

/// <summary>Standard sizes, and pieces drafted from an edge: waistband, slanted pocket, fly, zip.</summary>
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

    /// <summary>The piece of the selected edge, when one of these assistants can work on it.</summary>
    private EvaluatedPiece? Panel => HasSelectedEdge && !HasEdgeGroup && CurrentEvaluated is { IsValid: true } made && made.Edges.Count == CurrentPiece!.Outline.Count ? made : null;

    /// <summary>The selected edge is the waist of a panel.</summary>
    public bool SelectedEdgeIsWaist => HasSelectedEdge && CurrentEvaluated is { IsValid: true } made && WaistEdge.Is(made, SelectedEdgeIndex);

    public bool SelectedEdgeTakesPocket => PocketCornerOfEdge != null;

    private string? PocketCornerOfEdge => Panel is { } p && WaistEdge.IsPanel(p) && p.Source.Placement.Region.EndsWith("front", StringComparison.Ordinal)
        && ProjectEditor.PocketCorner(p, SelectedEdgeIndex) is { } corner && !ProjectEditor.HasPocketAt(Project, p.Source, corner) ? corner : null;

    /// <summary>The selected edge is the centre front of a pair, at the waist, and has no fly yet.</summary>
    public bool SelectedEdgeTakesFly => Panel is { } p && WaistEdge.IsPanel(p) && ProjectEditor.FlyProblem(Project, p, SelectedEdgeIndex) == null;

    /// <summary>The selected edge starts at the top of a front or a back: its side seam or the centre.</summary>
    public bool SelectedEdgeTakesZip => Panel is { } p && ProjectEditor.ZipProblem(Project, p, SelectedEdgeIndex) == null;

    private void NotifyAssistants()
    {
        OnPropertyChanged(nameof(SelectedEdgeIsWaist));
        OnPropertyChanged(nameof(SelectedEdgeTakesPocket));
        OnPropertyChanged(nameof(SelectedEdgeTakesFly));
        OnPropertyChanged(nameof(SelectedEdgeTakesZip));
        SuggestSizes();
    }

    private (string Pocket, string Fly, WaistbandOpening Opening)? _suggested;

    /// <summary>Sizes that suit the project (a child's fly is shorter) and the opening where the zip is, until somebody changes them.</summary>
    private void SuggestSizes()
    {
        if (!HasSelectedEdge) return;
        var pocket = SlantPocketSpec.For(Project);
        var fly = ProjectEditor.DefaultFlyLength(Project);
        var opening = SelectedEdgeIsWaist ? ProjectEditor.OpeningOf(Project, ProjectEditor.EdgesAround(Project, CurrentPiece!.Id, SelectedEdgeIndex)) ?? WaistbandOpening.Side : _suggested?.Opening ?? WaistbandOpening.Side;
        if (_suggested is not { } old || old.Pocket != pocket.Down) (PocketAcross, PocketDown, PocketBagWidth, PocketBagDepth) = (pocket.Across, pocket.Down, pocket.BagWidth, pocket.BagDepth);
        if (_suggested?.Fly != fly) FlyLength = fly;
        if (_suggested?.Opening != opening) WaistbandOpeningIndex = (int)opening;
        _suggested = (pocket.Down, fly, opening);
    }

    [ObservableProperty] private string _waistbandHeight = "4";
    [ObservableProperty] private string _waistbandOverlap = "3";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaistbandOpens))]
    private int _waistbandOpeningIndex = (int)WaistbandOpening.Side;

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
        string? warning = null;
        MadeFromEdge(p =>
        {
            var edges = ProjectEditor.EdgesAround(p, piece, edge);
            panels = edges.Count;
            warning = ProjectEditor.OpeningWarning(p, edges, (WaistbandOpening)WaistbandOpeningIndex);
            return ProjectEditor.AddWaistband(p, edges, spec);
        });
        // front and back not sewn at the side yet: the band only fits the selected piece
        if (panels == 1) Status += " " + L["WaistbandOnePanel"];
        else if (warning != null && !StatusIsError) Status += " " + warning + ".";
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

    /// <summary>Empty: down to the hips.</summary>
    [ObservableProperty] private string _zipLength = "";

    /// <summary>Puts a concealed zip into the seam of the selected edge.</summary>
    [RelayCommand]
    private void MakeZip()
    {
        if (!SelectedEdgeTakesZip) return;
        var (piece, edge) = (CurrentPiece!.Id, SelectedEdgeIndex);
        MadeFromEdge(p => ProjectEditor.AddZip(p, piece, edge, ZipLength).Piece, "ZipMade");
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
