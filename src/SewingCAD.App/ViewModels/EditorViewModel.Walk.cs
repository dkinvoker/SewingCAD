using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>Walking a seam: one edge slides along the other, notches are placed where they touch.</summary>
public partial class EditorViewModel
{
    private string? _walkSeam;
    private bool _walkFromEnd, _walkTurned;

    /// <summary>The seam being walked in the present size, null when there is none.</summary>
    public SeamWalk? Walk { get; private set; }

    /// <summary>Where the edges touch, cm from the start.</summary>
    [ObservableProperty] private double _walkAt;
    public double WalkLength => Walk?.LengthA ?? 1;
    public string WalkText => Walk is not { } walk ? "" : Loc.Numbers($"{WalkAt:0.0} / {walk.LengthA:0.0} cm");

    partial void OnWalkAtChanged(double value)
    {
        OnPropertyChanged(nameof(WalkText));
        RequestRedraw();
    }

    /// <summary>The seam that can be walked from an edge of the current piece.</summary>
    public Seam? SeamOfEdge(int edge) =>
        CurrentPiece is { } piece ? Project.Seams.FirstOrDefault(s => !s.IsSelfSeam() && s.AllEdges().Contains((piece.Id, edge))) : null;

    public void StartWalk(string seamId)
    {
        if (Project.Seams.FirstOrDefault(s => s.Id == seamId) is not { } seam) return;
        (_walkFromEnd, _walkTurned) = (false, false);
        if (SeamWalk.Of(Evaluated, seam) is (null, var problem))
        {
            ShowError(problem!);
            return;
        }
        SelectedTabIndex = 0;
        Tool = EditorTool.Walk;
        _walkSeam = seamId;
        RefreshWalk();
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == Walk!.A.Source.Id);
        HighlightSeam(null);
        WalkAt = 0;
        RequestFit();
    }

    /// <summary>After an edit or undo the seam is measured anew; without it the tool ends.</summary>
    private void RefreshWalk()
    {
        if (Tool != EditorTool.Walk) return;
        Walk = _walkSeam != null && Project.Seams.FirstOrDefault(s => s.Id == _walkSeam) is { } seam ? SeamWalk.Of(Evaluated, seam, _walkFromEnd, _walkTurned).Walk : null;
        if (Walk == null)
        {
            Tool = EditorTool.Select;
            return;
        }
        OnPropertyChanged(nameof(WalkLength));
        WalkAt = Math.Clamp(WalkAt, 0, WalkLength);
        OnPropertyChanged(nameof(WalkText));
        RequestRedraw();
    }

    private void ForgetWalk()
    {
        if (Tool != EditorTool.Walk) (Walk, _walkSeam) = (null, null);
    }

    public void StepWalk(double by) => WalkAt = Math.Clamp(Math.Round(WalkAt + by, 1), 0, WalkLength);

    [RelayCommand]
    private void WalkNotches()
    {
        if (Walk is not { } walk) return;
        var (seam, at, second) = (walk.Seam.Id, WalkAt, walk.TouchingB(WalkAt).Source.Name);
        if (Apply(p => ProjectEditor.AddSeamNotches(p, seam, at, _walkFromEnd, _walkTurned))) Status = Loc.Instance.Format("WalkNotched", walk.A.Source.Name, second);
    }

    /// <summary>Start from the other end; the edges go on touching at the same place of the first one.</summary>
    [RelayCommand]
    private void WalkOtherEnd()
    {
        _walkFromEnd = !_walkFromEnd;
        var at = WalkLength - WalkAt;
        RefreshWalk();
        WalkAt = at;
    }

    [RelayCommand]
    private void WalkTurn()
    {
        _walkTurned = !_walkTurned;
        RefreshWalk();
    }

    [RelayCommand]
    private void WalkDone() => Tool = EditorTool.Select;
}
