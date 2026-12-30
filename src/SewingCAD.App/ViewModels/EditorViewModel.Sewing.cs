using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>Following the instructions: the reading view, "Szyję to" one step at a time, ticks and the shopping list.</summary>
public partial class EditorViewModel
{
    /// <summary>The sample the project was opened from, while it has no file of its own.</summary>
    public string? SampleId { get; init; }

    // ------------------------------------------------------------------ reading / editing

    /// <summary>The instruction tab shows the author's editor instead of the reading view.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowStepEditor), nameof(ShowReading), nameof(ReadingSteps))]
    private bool _editInstructions;

    public bool HasSteps => Project.Instructions.Count > 0;
    /// <summary>With nothing to read yet the editor is the only thing that makes sense.</summary>
    public bool ShowStepEditor => EditInstructions || !HasSteps;
    public bool ShowReading => !ShowStepEditor;
    /// <summary>Filled only while the reading view is shown: it draws every figure of every step.</summary>
    public IEnumerable<StepRow>? ReadingSteps => ShowReading ? Steps : null;

    /// <summary>The instruction tab has its own button; one is enough.</summary>
    public bool ShowToolbarSew => HasSteps && SelectedTabIndex != (int)EditorTab.Instructions;

    private void RaiseStepViews()
    {
        OnPropertyChanged(nameof(ShowToolbarSew));
        OnPropertyChanged(nameof(HasSteps));
        OnPropertyChanged(nameof(ShowStepEditor));
        OnPropertyChanged(nameof(ShowReading));
        OnPropertyChanged(nameof(ReadingSteps));
        RaiseProgress();
    }

    // ------------------------------------------------------------------ progress

    private ProjectProgress? _progress;

    private string ProgressPath => Path.Combine(
        Path.GetDirectoryName(Path.GetFullPath(Main.SettingsPath ?? AppSettings.DefaultPath))!, "sewing-progress.json");

    private string ProgressKey => FilePath != null ? "file:" + Path.GetFullPath(FilePath)
        : SampleId != null ? "sample:" + SampleId : "name:" + Project.Name;

    private ProjectProgress Progress => _progress ??= SewingProgress.Load(ProgressPath, ProgressKey) ?? new ProjectProgress();

    private void SaveProgress()
    {
        try
        {
            SewingProgress.Save(ProgressPath, ProgressKey, Progress);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(FileProblem(ProgressPath, ex));
        }
    }

    /// <summary>The project got a file (or another one): the ticks go with it.</summary>
    private void MoveProgress()
    {
        if (_progress is { } p && (p.Done.Count > 0 || p.Minutes > 0) && SewingProgress.Load(ProgressPath, ProgressKey) == null) SaveProgress();
        else _progress = null;
        RaiseProgress();
    }

    private string StepKey(InstructionStep step)
    {
        var same = 0;
        foreach (var s in Project.Instructions)
        {
            if (s.Title == step.Title) same++;
            if (ReferenceEquals(s, step)) break;
        }
        return same > 1 ? $"{step.Title}#{same}" : step.Title;
    }

    public bool IsStepDone(InstructionStep step) => Progress.Done.Contains(StepKey(step));

    public void SetStepDone(InstructionStep step, bool done)
    {
        var key = StepKey(step);
        if (done == Progress.Done.Contains(key)) return;
        if (done) Progress.Done.Add(key);
        else Progress.Done.Remove(key);
        CountTime();
        SaveProgress();
        RaiseProgress();
    }

    public int DoneCount => Project.Instructions.Count(IsStepDone);
    public bool HasProgress => DoneCount > 0 || Progress.Minutes >= 1;
    public bool IsCurrentStepDone
    {
        get => SelectedStep != null && IsStepDone(SelectedStep.Model);
        set { if (SelectedStep != null) SetStepDone(SelectedStep.Model, value); }
    }
    public string ProgressText => Loc.Instance.Format("StepsDone", DoneCount, Project.Instructions.Count);
    public string SewStepText => SelectedStep == null ? "" : Loc.Instance.Format("StepOf", Steps.IndexOf(SelectedStep) + 1, Steps.Count);
    public bool AllDone => HasSteps && DoneCount == Project.Instructions.Count;

    /// <summary>Time sewn so far and, once two steps are behind, what is left at the same pace.</summary>
    public string TimeText
    {
        get
        {
            var minutes = Progress.Minutes;
            if (minutes < 1) return "";
            var text = Loc.Instance.Format("TimeSpent", Duration(minutes));
            var done = DoneCount;
            var left = Project.Instructions.Count - done;
            if (done >= 2 && left > 0 && minutes >= 5) text += " · " + Loc.Instance.Format("TimeLeft", Duration(minutes / done * left));
            return text;
        }
    }

    private static string Duration(double minutes)
    {
        var m = (int)Math.Round(minutes);
        return m < 60 ? $"{m} min" : $"{m / 60} h {m % 60} min";
    }

    private void RaiseProgress()
    {
        OnPropertyChanged(nameof(DoneCount));
        OnPropertyChanged(nameof(HasProgress));
        OnPropertyChanged(nameof(IsCurrentStepDone));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SewStepText));
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(AllDone));
        foreach (var s in Steps) s.RefreshDone();
    }

    [RelayCommand]
    private void ResetProgress()
    {
        Progress.Done.Clear();
        Progress.Minutes = 0;
        SaveProgress();
        RaiseProgress();
    }

    // ------------------------------------------------------------------ "Szyję to"

    [ObservableProperty] private bool _isSewing;
    [ObservableProperty] private bool _showSewOverview;
    private DateTime? _lastSewAction;

    /// <summary>A pause longer than this was not spent sewing.</summary>
    private const double MaxGapMinutes = 20;

    private void CountTime()
    {
        if (_lastSewAction is not { } last) return;
        var now = DateTime.UtcNow;
        Progress.Minutes += Math.Clamp((now - last).TotalMinutes, 0, MaxGapMinutes);
        _lastSewAction = now;
    }

    /// <summary>Opens the step-by-step view at the first step that is not ticked.</summary>
    [RelayCommand]
    public void StartSewing()
    {
        if (!HasSteps) return;
        CommitPendingEdits();
        EditInstructions = false;
        SelectedTabIndex = (int)EditorTab.Instructions;
        SelectedStep = Steps.FirstOrDefault(s => !IsStepDone(s.Model)) ?? Steps[0];
        ShowSewOverview = false;
        _lastSewAction = DateTime.UtcNow;
        IsSewing = true;
        RaiseProgress();
    }

    [RelayCommand]
    public void StopSewing()
    {
        if (!IsSewing) return;
        CountTime();
        _lastSewAction = null;
        if (Progress.Minutes >= 1 || Progress.Done.Count > 0) SaveProgress();
        IsSewing = false;
        RaiseProgress();
    }

    [RelayCommand]
    public void SewPrevious() => SewGo(-1);

    [RelayCommand]
    public void SewNext() => SewGo(1);

    private void SewGo(int delta)
    {
        if (SelectedStep == null) return;
        CountTime();
        SelectedStep = Steps[Math.Clamp(Steps.IndexOf(SelectedStep) + delta, 0, Steps.Count - 1)];
        SaveProgress();
        RaiseProgress();
    }

    /// <summary>Ticks the step on screen and turns to the next one.</summary>
    [RelayCommand]
    public void DoneAndNext()
    {
        if (SelectedStep == null) return;
        SetStepDone(SelectedStep.Model, true);
        SewGo(1);
    }

    [RelayCommand]
    private void GoToStep(StepRow step)
    {
        SelectedStep = step;
        ShowSewOverview = false;
        RaiseProgress();
    }

    [RelayCommand]
    private void ToggleSewOverview() => ShowSewOverview = !ShowSewOverview;

    // ------------------------------------------------------------------ shopping list

    /// <summary>The shopping list as plain text, for a message or a note on the phone.</summary>
    public string ShoppingListText()
    {
        var bom = BillOfMaterials.Compute(Evaluated);
        var text = new StringBuilder();
        var size = string.IsNullOrEmpty(Project.ActiveProfile) ? "" : $" ({Project.ActiveProfile})";
        text.AppendLine($"{Loc.T("ShoppingList")}: {Project.Name}{size}");
        foreach (var (material, _, length) in bom.Fabrics)
        {
            var fabric = Loc.T("Fab_" + material.Fabric).ToLowerInvariant();
            var line = Loc.Numbers($"- {material.Name} ({fabric}): {length / 100:0.0#} m × {material.Width:0} cm");
            if (material.Shrinkage > 0) line += ", " + Loc.Instance.Format("IncludesShrinkage", Loc.Numbers($"{material.Shrinkage:0.#}"));
            text.AppendLine(line);
        }
        foreach (var n in bom.Notions)
        {
            var name = string.IsNullOrWhiteSpace(n.Name) ? Loc.T("Acc_" + n.Type) : n.Name;
            text.AppendLine(Loc.Numbers($"- {name}: {n.Quantity} × {n.Size:0.##} cm, {Loc.T("Fin_" + n.Finish).ToLowerInvariant()}"));
        }
        if (bom.ThreadColors.Count > 0) text.AppendLine($"- {Loc.T("Threads")}: {string.Join(", ", bom.ThreadColors)}");
        return text.ToString();
    }

    [RelayCommand]
    private async Task CopyShoppingList()
    {
        CommitPendingEdits();
        if (await Main.Dialogs.CopyTextAsync(ShoppingListText())) Status = L["ShoppingCopied"];
        else ShowError(L["ShoppingNotCopied"]);
    }
}
