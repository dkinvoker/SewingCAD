using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>One size of the piece in the "tie to measurements" form. An empty formula leaves it as it is.</summary>
public sealed partial class LinkRow(MeasureLink link) : ObservableObject
{
    public string Id => link.Id;
    public string Label => link.Label;
    public string Drawn => Loc.Numbers($"{link.Drawn:0.0} cm");
    [ObservableProperty] private string _formula = link.Formula;
}

/// <summary>What a drawn piece needs to become a pattern: its place on the body, the grain, formulas and the back.</summary>
public partial class EditorViewModel
{
    // ---------------------------------------------------------------- what the piece is

    /// <summary>The piece as a whole is selected and closed: the row above the drawing says what it is.</summary>
    public bool HasPieceTools => IsPieceSelected && Tool is EditorTool.Select or EditorTool.Pen && !Project.IsObject
        && CurrentEvaluated is { IsValid: true, IsOpen: false };

    public string? PieceRegion
    {
        get => CurrentPiece?.Placement.Region;
        set
        {
            if (value == null || CurrentPiece is not { } piece || value == piece.Placement.Region) return;
            Apply(p => ProjectEditor.SetRegion(p, piece.Id, value));
        }
    }

    public bool PieceOnFold
    {
        get => CurrentPiece?.CutOnFold == true;
        set
        {
            if (CurrentPiece is { } piece && value != piece.CutOnFold) Apply(p => ProjectEditor.SetHalfOnFold(p, piece.Id, value));
        }
    }

    public bool CanPieceBeOnFold => HasPieceTools && ProjectEditor.CanBeOnFold(Project, CurrentEvaluated!);
    public bool CanMakeBack => HasPieceTools && PieceRegion is "front" or "leg-front";

    private void NotifyPieceTools()
    {
        OnPropertyChanged(nameof(HasPieceTools));
        OnPropertyChanged(nameof(PieceRegion));
        OnPropertyChanged(nameof(PieceOnFold));
        OnPropertyChanged(nameof(CanPieceBeOnFold));
        OnPropertyChanged(nameof(CanMakeBack));
    }

    [GeneratedRegex(@"^(Element|Piece) \d+$")]
    private static partial Regex DefaultPieceName();

    /// <summary>The outline has just been closed: the piece gets a region, a name to match, half of it the fold, and a grain line.</summary>
    private void FinishDrawnPiece(Project p, Piece piece)
    {
        ProjectEditor.FinishOutline(p, piece.Id);
        if (p.IsObject || !DefaultPieceName().IsMatch(piece.Name)) return;
        var name = L["Drawn_" + piece.Placement.Region.Split('-')[0]];
        if (piece.Placement.Region == "leg-back") name = L["Drawn_legback"];
        if (p.Pieces.Any(x => x != piece && x.Name == name)) name = UniqueName(name + " ", n => n.EndsWith(" 1") || p.Pieces.Any(x => x.Name == n));
        Renaming.RenamePiece(p, piece, name);
    }

    private void TellWhatWasDrawn()
    {
        if (CurrentPiece is not { } piece) return;
        IsPieceSelected = true;
        Status = Project.IsObject ? L["PenClosed"]
            : Loc.Instance.Format(piece.CutOnFold ? "PenClosedOnFold" : "PenClosedAs", L["Reg_" + piece.Placement.Region]);
    }

    /// <summary>A copy of a front in a project without a back is meant to be the back. Returns what it became.</summary>
    private static string? BackInstead(Project p, Piece copy)
    {
        if (p.IsObject || copy.Placement.Region is not ("front" or "leg-front") || copy.Outline.Count < 3) return null;
        var back = copy.Placement.Region == "front" ? "back" : "leg-back";
        if (p.Pieces.Any(x => x.Placement.Region == back)) return null;
        var top = copy.Placement.Top;
        ProjectEditor.SetRegion(p, copy.Id, back);
        copy.Placement.Top = top;
        return back;
    }

    /// <summary>A piece still marked as the front whose new name says something else follows the name.</summary>
    internal void RenamePiece(Piece piece, string name)
    {
        string? became = null;
        if (!Apply(p =>
            {
                Renaming.RenamePiece(p, piece, name);
                if (p.IsObject || piece.Placement.Region != "front" || piece.Outline.Count < 3 || ProjectEditor.RegionOfName(name) is not { } region || region == "front") return;
                ProjectEditor.SetRegion(p, piece.Id, became = region);
            }) || became == null) return;
        Status = Loc.Instance.Format("RegionFollowsName", L["Reg_" + became]);
    }

    // ---------------------------------------------------------------- grain

    [RelayCommand]
    private void GrainAlongEdge()
    {
        if (CurrentPiece is not { } piece || !HasSelectedEdge) return;
        var edge = SelectedEdgeIndex;
        if (Apply(p => ProjectEditor.SetGrain(p, piece.Id, edge))) Status = L["GrainSet"];
    }

    [RelayCommand]
    private void GrainUpright()
    {
        if (CurrentPiece is { } piece && Apply(p => ProjectEditor.SetGrain(p, piece.Id))) Status = L["GrainSet"];
    }

    // ---------------------------------------------------------------- formulas from measurements

    public ObservableCollection<LinkRow> LinkRows { get; } = [];
    public ObservableCollection<string> EdgeLinks { get; } = [];
    [ObservableProperty] private string _edgeLinkFormula = "";
    [ObservableProperty] private string? _edgeLinkChoice;
    public bool HasEdgeLinks => EdgeLinks.Count > 0;

    partial void OnEdgeLinkChoiceChanged(string? value)
    {
        if (value != null) EdgeLinkFormula = value;
    }

    private static readonly AddPart PieceLinkForm = new("LinkPiece", "LinkPiece", () => true, ""), EdgeLinkForm = new("LinkEdge", "LinkEdge", () => true, "");

    /// <summary>Suggests a formula for every size of the piece and opens the form.</summary>
    [RelayCommand]
    private void StartLinkPiece()
    {
        CommitPendingEdits();
        if (CurrentPiece is not { } piece) return;
        LinkRows.Clear();
        foreach (var link in ProjectEditor.SuggestLinks(Project, piece.Id)) LinkRows.Add(new LinkRow(link));
        if (LinkRows.Count == 0) Status = L["NothingToLink"];
        else AddPartReady?.Invoke(this, PieceLinkForm);
    }

    [RelayCommand]
    private void LinkPiece()
    {
        if (CurrentPiece is not { } piece) return;
        var formulas = LinkRows.ToDictionary(r => r.Id, r => r.Formula);
        var made = 0;
        if (Apply(p => made = ProjectEditor.LinkPiece(p, piece.Id, formulas).Count)) Status = Loc.Instance.Format("PieceLinked", made);
        IsPieceSelected = true;
    }

    [RelayCommand]
    private void StartLinkEdge()
    {
        CommitPendingEdits();
        if (CurrentPiece is not { } piece || !SelectedEdgeIsLine) return;
        EdgeLinks.Clear();
        foreach (var formula in ProjectEditor.SuggestEdgeLinks(Project, piece.Id, SelectedEdgeIndex)) EdgeLinks.Add(formula);
        OnPropertyChanged(nameof(HasEdgeLinks));
        EdgeLinkChoice = null;
        EdgeLinkFormula = "";
        EdgeLinkChoice = EdgeLinks.FirstOrDefault();
        AddPartReady?.Invoke(this, EdgeLinkForm);
    }

    [RelayCommand]
    private void LinkEdge()
    {
        if (CurrentPiece is not { } piece || !SelectedEdgeIsLine) return;
        var (edge, formula, used) = (SelectedEdgeIndex, EdgeLinkFormula, "");
        if (string.IsNullOrWhiteSpace(formula)) ShowError(L["LinkNeedsFormula"]);
        else if (Apply(p => used = ProjectEditor.LinkEdge(p, piece.Id, edge, formula))) Status = Loc.Instance.Format("EdgeLinked", used);
    }

    // ---------------------------------------------------------------- the back

    [RelayCommand]
    private void MakeBack()
    {
        if (CurrentPiece is not { } front) return;
        BackMade? made = null;
        if (!Apply(p => made = ProjectEditor.MakeBack(p, front.Id))) return;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == made!.Piece.Id);
        IsPieceSelected = true;
        RequestFit();
        Status = Loc.Instance.Format(made!.NeckRaised ? "BackMadeNeck" : "BackMade", made.Piece.Name, made.Seams.Count) + (made.Note is { } note ? " " + note + "." : "");
    }
}
