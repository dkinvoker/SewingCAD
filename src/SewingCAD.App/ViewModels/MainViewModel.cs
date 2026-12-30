using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

public abstract class ViewModelBase : ObservableObject;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly string? _settingsPath;

    public MainViewModel(IDialogs? dialogs = null, string? settingsPath = null)
    {
        _settingsPath = settingsPath;
        Dialogs = dialogs ?? new AvaloniaDialogs();
        Settings = AppSettings.Load(settingsPath);
        People = PeopleLibrary.Load(PeopleLibrary.PathFor(settingsPath));
        Recovery = new Recovery(Path.Combine(Path.GetDirectoryName(settingsPath ?? AppSettings.DefaultPath)!, "recovery"));
        History = new VersionHistory(VersionHistory.FolderFor(settingsPath));
        Loc.Instance.Language = string.IsNullOrEmpty(Settings.Language) ? Loc.DetectSystemLanguage() : Settings.Language;
        ApplyTheme(Settings.Theme);
        Start = new StartViewModel(this);
        Start.Refresh();
        if (People.DamagedCopy is { } copy) Start.Error = Loc.Instance.Format("PeopleDamaged", copy);
        else if (People.Unreadable is { } problem) Start.Error = Loc.Instance.Format("PeopleUnreadable", FileProblems.Reading(problem));
        _content = Start;
        Updates = new UpdateService();
        _recoveryTimer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(60), Avalonia.Threading.DispatcherPriority.Background,
            (_, _) => WriteRecovery());
        _recoveryTimer.Start();
    }

    private readonly Avalonia.Threading.DispatcherTimer _recoveryTimer;

    /// <summary>Crash-recovery copies of unsaved projects.</summary>
    public Recovery Recovery { get; }

    /// <summary>Earlier saved states of the projects.</summary>
    public VersionHistory History { get; }

    /// <summary>Writes a recovery copy of the open project when it has unsaved changes.</summary>
    /// <returns>False when there is nothing to keep or it could not be written.</returns>
    public bool WriteRecovery()
    {
        if (Editor is not { IsDirty: true } e) return false;
        var written = Recovery.Write(e.RecoveryId, e.Project, e.FilePath);
        // said once, not every minute
        if (!written && !_recoveryFailed) e.ShowError(Loc.T("RecoveryNotWritten"));
        _recoveryFailed = !written;
        return written;
    }

    private bool _recoveryFailed;

    private bool _showingError;

    /// <summary>
    /// An exception nobody expected: puts the unsaved work aside and tells the user, instead of closing the app.
    /// Errors that repeat while the message is shown (e.g. on every redraw) are not shown again.
    /// </summary>
    public async Task ReportUnexpectedErrorAsync(Exception error)
    {
        var kept = TryWriteRecovery();
        if (_showingError) return;
        _showingError = true;
        try
        {
            await Dialogs.ShowErrorAsync(Loc.T(kept ? "UnexpectedErrorKept" : "UnexpectedError"), error.ToString());
        }
        catch (Exception)
        {
            // the window itself may be what is broken
        }
        finally
        {
            _showingError = false;
        }
    }

    /// <summary>Writes the recovery copy even when the project is in a state that cannot be expected; false when there is none.</summary>
    public bool TryWriteRecovery()
    {
        try
        {
            return WriteRecovery();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The user closed the project on purpose: its recovery copy is no longer needed.</summary>
    public void DiscardRecovery()
    {
        if (Editor is not { } e) return;
        e.ForgetUnsavedProgress();
        Recovery.Delete(e.RecoveryId);
    }

    /// <summary>Asks to save unsaved changes before the open project is replaced; false = stay.</summary>
    public async Task<bool> ConfirmLeaveEditorAsync()
    {
        Editor?.CommitPendingEdits();
        if (Editor is not { IsDirty: true } editor) return true;
        var answer = await Dialogs.AskSaveChangesAsync(editor.DisplayName.TrimEnd(' ', '•'));
        if (answer == null) return false;
        if (answer == true) return await editor.Save();
        return true;
    }

    public IDialogs Dialogs { get; }
    internal string? SettingsPath => _settingsPath;

    /// <summary>The user's own people and their measurements.</summary>
    public PeopleLibrary People { get; }

    /// <summary>"My measurements" shown over the start page or the editor.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasOverlay))] private PeopleViewModel? _peoplePage;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasOverlay))] private bool _showShortcuts;
    /// <summary>"For whom?" asked before a new project.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasOverlay))] private NewProjectViewModel? _newProjectPage;
    public bool HasOverlay => PeoplePage != null || ShowShortcuts || NewProjectPage != null;

    partial void OnPeoplePageChanged(PeopleViewModel? oldValue, PeopleViewModel? newValue)
    {
        if (newValue != null) Editor?.CommitPendingEdits();
        else if (oldValue != null) Editor?.RefreshPeople();
    }

    [RelayCommand]
    public void ShowPeople()
    {
        ShowShortcuts = false;
        NewProjectPage = null;
        Editor?.CommitPendingEdits();
        var editor = Editor;
        PeoplePage = new PeopleViewModel(this, editor is { CanFitPeople: true } ? editor.ApplyPerson : null, editor?.Project);
    }

    /// <summary>"Sew for me" on a sample: straight away with one person, otherwise through the form.</summary>
    public void SewSample(string id, Person? person)
    {
        People.Refresh();
        if (person == null && People.People is [{ Values.Count: > 0 } only]) person = only;
        if (person is { Values.Count: > 0 }) OpenSampleFor(id, person);
        else PeoplePage = new PeopleViewModel(this, p => OpenSampleFor(id, p), SampleLibrary.Load(id, Loc.Instance.Language));
    }

    private void OpenSampleFor(string id, Person person)
    {
        OpenSample(id);
        Editor?.ApplyPerson(person);
    }

    [RelayCommand]
    public void ToggleShortcuts() => ShowShortcuts = !ShowShortcuts && PeoplePage == null && NewProjectPage == null;
    public AppSettings Settings { get; }
    public StartViewModel Start { get; }
    public UpdateService Updates { get; }
    public Loc L => Loc.Instance;

    [ObservableProperty] private ViewModelBase _content;
    [ObservableProperty] private string _statusMessage = "";

    public EditorViewModel? Editor => Content as EditorViewModel;

    partial void OnContentChanged(ViewModelBase? oldValue, ViewModelBase newValue)
    {
        if (oldValue is EditorViewModel old && !ReferenceEquals(old, newValue))
        {
            old.StopSewing();
            old.StopWatching();
            old.ForgetUnsavedProgress();
            Recovery.Delete(old.RecoveryId);
        }
        // e.g. a file dropped on the window while "My measurements" is shown
        PeoplePage?.Close();
        NewProjectPage = null;
        OnPropertyChanged(nameof(Editor));
        OnPropertyChanged(nameof(Title));
    }

    public string Title => Editor is { } e ? $"{e.DisplayName} — SewingCAD" : "SewingCAD";

    internal void RaiseTitle() => OnPropertyChanged(nameof(Title));

    public string Language
    {
        get => Loc.Instance.Language;
        set
        {
            Loc.Instance.Language = value;
            Settings.Language = value;
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsPolish));
            OnPropertyChanged(nameof(IsEnglish));
            (Content as EditorViewModel)?.OnLanguageChanged();
            Start.OnLanguageChanged();
        }
    }

    [RelayCommand]
    private void SetLanguage(string lang) => Language = lang;

    public bool IsPolish { get => Language == "pl"; set { if (value && Language != "pl") Language = "pl"; } }
    public bool IsEnglish { get => Language == "en"; set { if (value && Language != "en") Language = "en"; } }

    /// <summary>"System", "Light" or "Dark"; applied to the whole app and remembered in the settings.</summary>
    public string Theme
    {
        get => Settings.Theme is "Light" or "Dark" ? Settings.Theme : "System";
        set
        {
            if (value == Theme) return;
            Settings.Theme = value;
            ApplyTheme(value);
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsThemeSystem));
            OnPropertyChanged(nameof(IsThemeLight));
            OnPropertyChanged(nameof(IsThemeDark));
        }
    }

    public bool IsThemeSystem { get => Theme == "System"; set { if (value) Theme = "System"; } }
    public bool IsThemeLight { get => Theme == "Light"; set { if (value) Theme = "Light"; } }
    public bool IsThemeDark { get => Theme == "Dark"; set { if (value) Theme = "Dark"; } }

    [RelayCommand]
    private void SetTheme(string theme) => Theme = theme;

    /// <summary>Flips between light and dark, starting from what is shown now (also when following the system).</summary>
    [RelayCommand]
    private void ToggleTheme()
    {
        var dark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        Theme = dark ? "Light" : "Dark";
    }

    private static void ApplyTheme(string theme)
    {
        if (Avalonia.Application.Current is not { } app) return;
        app.RequestedThemeVariant = theme switch
        {
            "Light" => Avalonia.Styling.ThemeVariant.Light,
            "Dark" => Avalonia.Styling.ThemeVariant.Dark,
            _ => Avalonia.Styling.ThemeVariant.Default,
        };
    }

    public void SaveSettings()
    {
        try
        {
            Settings.Save(_settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // settings are best effort
        }
    }

    /// <summary>Asks for whom the new project is; the open one stays until the answer.</summary>
    [RelayCommand]
    public void AskNewProject()
    {
        if (HasOverlay) return;
        Editor?.CommitPendingEdits();
        People.Refresh();
        NewProjectPage = new NewProjectViewModel(this);
    }

    /// <summary>Opens a project made for somebody.</summary>
    internal async Task StartProject(Func<Project> make)
    {
        if (!await ConfirmLeaveEditorAsync()) return;
        NewProjectPage = null;
        Content = new EditorViewModel(this, make(), null);
    }

    public async Task NewProject()
    {
        if (!await ConfirmLeaveEditorAsync()) return;
        var p = ProjectTemplates.Blank(Loc.Instance.IsPolish);
        Content = new EditorViewModel(this, p, null);
    }

    [RelayCommand]
    private async Task OpenProject()
    {
        if (!await ConfirmLeaveEditorAsync()) return;
        var path = await Dialogs.OpenProjectAsync();
        if (path != null) OpenFile(path);
    }

    public bool OpenFile(string path)
    {
        try
        {
            var project = ProjectSerializer.Load(path);
            Content = new EditorViewModel(this, project, path);
            Settings.AddRecent(path, project.Name);
            SaveSettings();
            Start.Refresh();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // whatever is wrong with the file, the app stays usable
        {
            ReportProblem(FileProblems.Opening(path, ex));
            return false;
        }
    }

    /// <summary>Shows a problem where the user is looking: on the start page or in the status line of the editor.</summary>
    public void ReportProblem(string message)
    {
        StatusMessage = message;
        if (Editor is { } editor) editor.ShowError(message);
        else Start.Error = message;
    }

    /// <summary>A file dropped on the window.</summary>
    public async Task DropFile(string path)
    {
        if (!path.EndsWith(Project.FileExtension, StringComparison.OrdinalIgnoreCase)) ReportProblem(Loc.Instance.Format("DropNotProject", Path.GetFileName(path)));
        else if (await ConfirmLeaveEditorAsync()) OpenFile(path);
    }

    /// <summary>A sample straight in the step-by-step view ("Szyję to" on its card).</summary>
    public void SewAlong(string id)
    {
        OpenSample(id);
        Editor?.StartSewing();
    }

    public void OpenSample(string id)
    {
        // in the English UI with English texts and names ("waist"), the geometry being that of the Polish file
        var p = SampleLibrary.Load(id, Loc.Instance.Language);
        Content = new EditorViewModel(this, p, null) { IsDirty = false, SampleId = id };
    }

    [RelayCommand]
    public async Task GoHome()
    {
        if (!await ConfirmLeaveEditorAsync()) return;
        Start.Refresh();
        Content = Start;
    }

    /// <summary>Opens a recovered project; it keeps its original file name and is marked unsaved.</summary>
    public void RestoreRecovered(RecoveredProject item)
    {
        try
        {
            var project = ProjectSerializer.Load(item.File);
            Content = new EditorViewModel(this, project, item.OriginalPath != null && File.Exists(item.OriginalPath) ? item.OriginalPath : null)
            {
                // the same id: ticks made before the crash belong to it
                IsDirty = true, RecoveryId = Path.GetFileNameWithoutExtension(item.File),
            };
            Editor!.NeverSaved();
            Recovery.Delete(item);
            WriteRecovery();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReportProblem(Loc.Instance.Format("ErrorOpening", item.Name, FileProblems.Reading(ex)));
        }
    }

    public void DiscardRecovered(RecoveredProject item)
    {
        EditorViewModel.ForgetUnsavedProgress(EditorViewModel.ProgressFile(this), Path.GetFileNameWithoutExtension(item.File));
        Recovery.Delete(item);
        Start.Refresh();
    }

    public void RemoveRecent(string path)
    {
        Settings.RecentProjects.RemoveAll(r => r.Path == path);
        SaveSettings();
        Start.Refresh();
    }
}
