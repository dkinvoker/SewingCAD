using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;

namespace SewingCAD.App.ViewModels;

/// <summary>A problem found by the pattern check, shown in the status bar list.</summary>
public sealed partial class IssueRow(EditorViewModel editor, PatternIssue issue)
{
    public PatternIssue Issue { get; } = issue;
    public string Message => Issue.Message;
    public bool IsError => Issue.IsError;
    public string Sizes => Issue.AllSizes ? Loc.Instance["AllSizes"] : Loc.Instance.Format("InSizes", string.Join(", ", Issue.Sizes));

    [RelayCommand]
    private void Go() => editor.ShowIssue(Issue);
}

/// <summary>Pattern check of every size, run in the background after edits.</summary>
public partial class EditorViewModel
{
    private DispatcherTimer? _checkTimer;
    private int _checkVersion;

    public ObservableCollection<IssueRow> Issues { get; } = [];
    [ObservableProperty] private bool _checkDone;

    public bool HasIssues => Issues.Count > 0;
    /// <summary>Checked, not empty and nothing found.</summary>
    public bool IsPatternOk => CheckDone && Issues.Count == 0 && Project.Pieces.Count > 0;
    public string IssueSummary => Loc.Instance.Format("IssuesCount", Issues.Count);

    private void ScheduleCheck()
    {
        _checkVersion++;
        if (_checkTimer == null)
        {
            _checkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _checkTimer.Tick += async (_, _) =>
            {
                _checkTimer.Stop();
                await CheckPatternAsync();
            };
        }
        _checkTimer.Stop();
        _checkTimer.Start();
    }

    /// <summary>Checks the pattern in all sizes and updates <see cref="Issues"/>.</summary>
    public async Task CheckPatternAsync()
    {
        var version = _checkVersion;
        var copy = ProjectSerializer.Clone(Project);
        List<PatternIssue> found;
        try
        {
            found = await Task.Run(() => PatternCheck.Run(copy));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return; // a half-finished drawing; the next edit checks again
        }
        if (version != _checkVersion) return;
        Issues.Clear();
        foreach (var i in found) Issues.Add(new IssueRow(this, i));
        CheckDone = true;
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IsPatternOk));
        OnPropertyChanged(nameof(IssueSummary));
    }

    /// <summary>Opens the place where the problem can be fixed, in a size in which it occurs.</summary>
    public void ShowIssue(PatternIssue issue)
    {
        SelectedTabIndex = 0;
        var isDefault = issue.Sizes.Contains(Core.Localization.CoreText.T("Default"));
        if (!isDefault && issue.Kind != IssueKind.SizeMeasurements && !issue.Sizes.Contains(Project.ActiveProfile) && issue.Sizes.Count > 0)
            ActiveProfile = issue.Sizes[0];
        if (issue.PieceId != null) SelectedPiece = Pieces.FirstOrDefault(p => p.Model.Id == issue.PieceId) ?? SelectedPiece;
        if (issue.SeamId != null)
        {
            SideTabIndex = 4;
            HighlightSeam(issue.SeamId);
            if (Seams.FirstOrDefault(s => s.IsHighlighted) is { } row) SeamShown?.Invoke(this, row);
        }
        else
        {
            // measurements and variables are on the second tab
            var measurement = issue.Kind is IssueKind.SizeMeasurements or IssueKind.MeasurementRange or IssueKind.MeasurementValue;
            SideTabIndex = measurement || issue.Kind == IssueKind.Formula && issue.PieceId == null ? 1 : 0;
        }
    }

    /// <summary>Asks the view to scroll a seam card into view.</summary>
    public event EventHandler<SeamRow>? SeamShown;
}
