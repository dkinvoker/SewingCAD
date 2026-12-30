using System.Collections.ObjectModel;
using System.Globalization;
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

/// <summary>A line of the fit table.</summary>
public sealed class FitRowItem(FitRow row)
{
    public string Place => row.Place;
    public string Body => Number(row.Body);
    /// <summary>For openings the girth with the fabric stretched and the zip open.</summary>
    public string Garment => Number(row.IsOpening ? row.Opened : row.Garment);
    public string Ease => row.Ease is { } e ? (Math.Round(e) > 0 ? "+" : "") + Number(e) : "";
    public string Label => row.Label;
    public string Note => row.Note;
    public bool HasNote => row.Note.Length > 0;
    public bool IsProblem => row.IsProblem;
    private static string Number(double? v) => v is { } x ? (Math.Round(x) + 0.0).ToString("0", CultureInfo.InvariantCulture) : "–"; // + 0.0: never "-0"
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

    /// <summary>The garment against the body in the size shown.</summary>
    public ObservableCollection<FitRowItem> FitRows { get; } = [];
    [ObservableProperty] private string _fitSize = "";
    [ObservableProperty] private string _fitNote = "";
    /// <summary>What does not fit in the other sizes.</summary>
    [ObservableProperty] private string _fitOtherSizes = "";
    [ObservableProperty] private bool _hasFitReport;
    [ObservableProperty] private bool _hasFitProblem;
    public string FitSummary => (HasFitProblem ? "⚠ " : "") + Loc.Instance["FitReport"];

    private void ShowFit(SizeFit shown, List<SizeFit> all)
    {
        FitRows.Clear();
        foreach (var r in shown.Rows) FitRows.Add(new FitRowItem(r));
        FitSize = Loc.Instance.Format("FitInSize", shown.Size);
        FitNote = shown.Note;
        FitOtherSizes = string.Join("\n", all.Where(s => s.Size != shown.Size && s.Rows.Any(r => r.IsProblem))
            .Select(s => $"{s.Size}: {string.Join(", ", s.Rows.Where(r => r.IsProblem).Select(r => $"{r.Place} – {r.Label}"))}"));
        HasFitReport = shown.Rows.Count > 0 || shown.Note.Length > 0 && !Project.IsObject && Project.Pieces.Count > 0;
        HasFitProblem = shown.Rows.Any(r => r.IsProblem) || FitOtherSizes.Length > 0;
        OnPropertyChanged(nameof(FitSummary));
    }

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
        (SizeFit Shown, List<SizeFit> All) fit;
        var language = Loc.Instance.Language;
        try
        {
            (found, fit) = await Task.Run(() =>
            {
                var profile = copy.FindProfile(copy.ActiveProfile);
                var all = FitReport.Run(copy, language);
                var shown = all.FirstOrDefault(s => s.Size == profile?.Name)
                    ?? FitReport.Measure(PatternCheck.EvaluateSize(copy, null), Core.Localization.CoreText.T("Default"), language);
                return (PatternCheck.Run(copy), (shown, all));
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return; // a half-finished drawing; the next edit checks again
        }
        if (version != _checkVersion) return;
        Issues.Clear();
        // a piece that is still being drawn is not wrong, it is not ready
        found.RemoveAll(i => i.PieceId != null && i.PieceId == DrawnPieceId);
        foreach (var i in found) Issues.Add(new IssueRow(this, i));
        ShowFit(fit.Shown, fit.All);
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
