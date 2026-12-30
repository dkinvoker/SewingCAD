using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;

namespace SewingCAD.App.ViewModels;

/// <summary>A part the "Add…" menu makes from an edge of the piece.</summary>
/// <param name="Id">Names the form in the view: the flyout "Add{Id}Form".</param>
/// <param name="TitleKey">Text of the menu item; TitleKey + "Tip" explains it.</param>
/// <param name="Fits">The part can be made from the edge that is selected now.</param>
/// <param name="WhereKey">What to select when the piece has no such edge.</param>
public sealed record AddPart(string Id, string TitleKey, Func<bool> Fits, string WhereKey)
{
    public string Title => Loc.T(TitleKey);
    public string Tip => Loc.T(TitleKey + "Tip");
}

/// <summary>"Add…": pocket, waistband, fly, zip, facing. The menu is always there; it finds the edge itself when it can.</summary>
public sealed partial class EditorViewModel
{
    private IReadOnlyList<AddPart>? _addParts;

    /// <summary>The menu in its order. A new assistant needs a line here and its form in EditorView.axaml.</summary>
    public IReadOnlyList<AddPart> AddParts => _addParts ??=
    [
        new("Pocket", "PocketFromEdge", () => SelectedEdgeTakesPocket, "NoEdgeForPocket"),
        new("Waistband", "WaistbandFromEdge", () => SelectedEdgeIsWaist, "NoEdgeForWaistband"),
        new("Fly", "FlyFromEdge", () => SelectedEdgeTakesFly, "NoEdgeForFly"),
        new("Zip", "ZipFromEdge", () => SelectedEdgeTakesZip, "NoEdgeForZip"),
        new("Facing", "FacingFromEdge", () => HasSelectedEdge && !CurrentPiece!.Outline[SelectedEdgeIndex].IsFold, "NoEdgeForFacing"),
    ];

    /// <summary>The edge is selected; the view opens the form of the part.</summary>
    public event EventHandler<AddPart>? AddPartReady;

    [RelayCommand]
    private void StartAddPart(AddPart part)
    {
        CommitPendingEdits();
        if (CurrentPiece == null) ShowError(L["NoPieceForPart"]);
        else if (part.Fits() || FindEdgeFor(part)) AddPartReady?.Invoke(this, part);
        else ShowError(L[part.WhereKey]);
    }

    /// <summary>Selects the only edge of the piece the part can start from (or the first of several). A facing can start anywhere: that has to be chosen.</summary>
    private bool FindEdgeFor(AddPart part)
    {
        if (part.Id == "Facing") return false;
        var (edge, group) = (SelectedEdgeIndex, _selectedEdges.ToList());
        var found = -1;
        _selectedEdges.Clear();
        // tried out quietly: selecting each edge would open its card
#pragma warning disable MVVMTK0034
        for (var i = 0; i < CurrentPiece!.Outline.Count && found < 0; i++)
        {
            _selectedEdgeIndex = i;
            if (part.Fits()) found = i;
        }
        _selectedEdgeIndex = edge;
#pragma warning restore MVVMTK0034
        _selectedEdges.AddRange(group);
        if (found < 0) return false;
        SelectOnlyEdge(found);
        return true;
    }
}
