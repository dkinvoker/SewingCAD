using System.Collections.ObjectModel;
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
        Loc.Instance.Language = string.IsNullOrEmpty(Settings.Language) ? Loc.DetectSystemLanguage() : Settings.Language;
        ApplyTheme(Settings.Theme);
        Start = new StartViewModel(this);
        Start.Refresh();
        _content = Start;
        Updates = new UpdateService();
        _recoveryTimer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(60), Avalonia.Threading.DispatcherPriority.Background,
            (_, _) => WriteRecovery());
        _recoveryTimer.Start();
    }

    private readonly Avalonia.Threading.DispatcherTimer _recoveryTimer;

    /// <summary>Crash-recovery copies of unsaved projects.</summary>
    public Recovery Recovery { get; }

    /// <summary>Writes a recovery copy of the open project when it has unsaved changes.</summary>
    public void WriteRecovery()
    {
        if (Editor is { IsDirty: true } e) Recovery.Write(e.RecoveryId, e.Project, e.FilePath);
    }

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
            WriteRecovery();
            return Editor is { IsDirty: true };
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The user closed the project on purpose: its recovery copy is no longer needed.</summary>
    public void DiscardRecovery()
    {
        if (Editor is { } e) Recovery.Delete(e.RecoveryId);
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
    public bool HasOverlay => PeoplePage != null || ShowShortcuts;

    partial void OnPeoplePageChanged(PeopleViewModel? oldValue, PeopleViewModel? newValue)
    {
        if (newValue != null) Editor?.CommitPendingEdits();
        else if (oldValue != null) Editor?.RefreshPeople();
    }

    [RelayCommand]
    public void ShowPeople()
    {
        ShowShortcuts = false;
        Editor?.CommitPendingEdits();
        var editor = Editor;
        PeoplePage = new PeopleViewModel(this, editor is { CanFitPeople: true } ? editor.ApplyPerson : null);
    }

    /// <summary>"Sew for me" on a sample: straight away with one person, otherwise through the form.</summary>
    public void SewSample(string id, Person? person)
    {
        if (person == null && People.People is [{ Values.Count: > 0 } only]) person = only;
        if (person is { Values.Count: > 0 }) OpenSampleFor(id, person);
        else PeoplePage = new PeopleViewModel(this, p => OpenSampleFor(id, p));
    }

    private void OpenSampleFor(string id, Person person)
    {
        OpenSample(id);
        Editor?.ApplyPerson(person);
    }

    [RelayCommand]
    public void ToggleShortcuts() => ShowShortcuts = !ShowShortcuts && PeoplePage == null;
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
            old.StopWatching();
            Recovery.Delete(old.RecoveryId);
        }
        // e.g. a file dropped on the window while "My measurements" is shown
        PeoplePage?.Close();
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
        catch (IOException)
        {
            // settings are best effort
        }
    }

    [RelayCommand]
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
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            StatusMessage = Loc.Instance.Format("ErrorOpening", Path.GetFileName(path), ex.Message);
            Start.Error = StatusMessage;
            return false;
        }
    }

    public void OpenSample(string id)
    {
        var p = SampleLibrary.Load(id);
        // samples use Polish measurement names; show English ones ("waist") in the English UI
        Core.Editing.NameLocalizer.Localize(p, Loc.Instance.Language);
        Content = new EditorViewModel(this, p, null) { IsDirty = false };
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
            Content = new EditorViewModel(this, project, item.OriginalPath != null && File.Exists(item.OriginalPath) ? item.OriginalPath : null) { IsDirty = true };
            Recovery.Delete(item);
            WriteRecovery();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Start.Error = Loc.Instance.Format("ErrorOpening", item.Name, ex.Message);
        }
    }

    public void DiscardRecovered(RecoveredProject item)
    {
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

public sealed partial class StartViewModel(MainViewModel main) : ViewModelBase
{
    public MainViewModel Main { get; } = main;
    public ObservableCollection<RecentItem> Recent { get; } = [];
    public ObservableCollection<SampleItem> Samples { get; } = [];
    public ObservableCollection<RecoveredItem> Recovered { get; } = [];
    public bool HasRecovered => Recovered.Count > 0;

    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _associationStatus = "";

    public string Version => "SewingCAD " + UpdateService.CurrentVersion;

    /// <summary>Snippet for configuring SewingCAD as an MCP server in Claude / other agents.</summary>
    public string McpCommand =>
        "{ \"mcpServers\": { \"sewingcad\": { \"command\": " +
        System.Text.Json.JsonSerializer.Serialize(FileAssociation.LauncherPath, Core.IO.SewingJsonContext.Default.String) +
        ", \"args\": [\"--mcp\"] } } }";

    [RelayCommand]
    private void RegisterFileType()
    {
        AssociationStatus = FileAssociation.Register() ? Loc.T("FileTypeRegistered") : Loc.T("FileTypeWindowsOnly");
        Main.Settings.FileAssociationRegistered = true;
        Main.SaveSettings();
    }

    public bool HasRecent => Recent.Count > 0;

    public void Refresh()
    {
        Recent.Clear();
        foreach (var r in Main.Settings.RecentProjects)
            Recent.Add(new RecentItem(this, r.Path, r.Name, r.OpenedAt.ToLocalTime(), File.Exists(r.Path)));
        if (Samples.Count == 0)
            foreach (var s in SampleLibrary.List())
                Samples.Add(new SampleItem(this, s));
        OnPropertyChanged(nameof(HasRecent));
        Recovered.Clear();
        foreach (var r in Main.Recovery.List())
            Recovered.Add(new RecoveredItem(this, r));
        OnPropertyChanged(nameof(HasRecovered));
    }

    public sealed partial class RecoveredItem(StartViewModel owner, RecoveredProject item)
    {
        public RecoveredProject Item { get; } = item;
        public string Name => Item.Name;
        public string Details => (Item.OriginalPath ?? Loc.T("NotSavedYet")) + " · " + Item.SavedAt.ToString("g");

        [RelayCommand]
        private void Restore() => owner.Main.RestoreRecovered(Item);

        [RelayCommand]
        private void Discard() => owner.Main.DiscardRecovered(Item);
    }

    public sealed partial class RecentItem(StartViewModel owner, string path, string name, DateTime openedAt, bool exists)
    {
        public string Path { get; } = path;
        public string Name { get; } = name;
        public string Folder { get; } = System.IO.Path.GetDirectoryName(path) ?? "";
        public string OpenedAt { get; } = openedAt.ToString("g");
        public bool Exists { get; } = exists;

        [RelayCommand]
        private void Open() => owner.Main.OpenFile(Path);

        [RelayCommand]
        private void Remove() => owner.Main.RemoveRecent(Path);
    }

    public sealed partial class SampleItem(StartViewModel owner, SampleLibrary.SampleInfo info)
    {
        public SampleLibrary.SampleInfo Info { get; } = info;
        public string Name => Info.Name;
        public string Summary => Info.Summary;
        public string Category => Info.Category;
        public string Stars => new string('●', Info.Difficulty) + new string('○', Math.Max(0, 5 - Info.Difficulty));
        public string Audience => Info.Audience;
        /// <summary>Has body measurements, so "Sew for me" makes sense.</summary>
        public bool Fits => Info.Fits;

        [RelayCommand]
        private void SewForMe() => owner.Main.SewSample(Info.Id, null);

        [RelayCommand]
        private void Open() => owner.Main.OpenSample(Info.Id);
    }
}
