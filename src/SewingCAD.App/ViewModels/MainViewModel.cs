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
        Loc.Instance.Language = string.IsNullOrEmpty(Settings.Language) ? Loc.DetectSystemLanguage() : Settings.Language;
        ApplyTheme(Settings.Theme);
        Start = new StartViewModel(this);
        Start.Refresh();
        _content = Start;
        Updates = new UpdateService();
    }

    public IDialogs Dialogs { get; }
    public AppSettings Settings { get; }
    public StartViewModel Start { get; }
    public UpdateService Updates { get; }
    public Loc L => Loc.Instance;

    [ObservableProperty] private ViewModelBase _content;
    [ObservableProperty] private string _statusMessage = "";

    public EditorViewModel? Editor => Content as EditorViewModel;

    partial void OnContentChanged(ViewModelBase? oldValue, ViewModelBase newValue)
    {
        if (oldValue is EditorViewModel old && !ReferenceEquals(old, newValue)) old.StopWatching();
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
    public void NewProject()
    {
        var p = ProjectTemplates.Blank(Loc.Instance.IsPolish);
        Content = new EditorViewModel(this, p, null);
    }

    [RelayCommand]
    private async Task OpenProject()
    {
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
    public void GoHome()
    {
        Start.Refresh();
        Content = Start;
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

        [RelayCommand]
        private void Open() => owner.Main.OpenSample(Info.Id);
    }
}
