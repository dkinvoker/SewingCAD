using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;

namespace SewingCAD.App.ViewModels;

/// <summary>The start page: recovered and recent projects, the gallery of samples and the settings drawer.</summary>
public sealed partial class StartViewModel : ViewModelBase
{
    private const int RecentShown = 4;

    /// <summary>Chips over the gallery: which samples (audience, category as written in the sample) each one keeps.</summary>
    private static readonly (string Key, Func<string, string, bool> Keeps)[] Chips =
    [
        ("All", (_, _) => true),
        ("Tops", (_, c) => c is "Koszulki" or "Koszule" or "Bluzy" or "Bluzki"),
        ("Outerwear", (_, c) => c is "Kurtki" or "Kamizelki"),
        ("Trousers", (_, c) => c is "Spodnie" or "Bielizna nocna"),
        ("Skirts", (_, c) => c is "Spódnice" or "Sukienki"),
        ("Kids", (a, _) => a == "kids"),
        ("Costumes", (_, c) => c is "Kostiumy" or "Święta"),
        ("Accessories", (_, c) => c == "Akcesoria"),
    ];

    public StartViewModel(MainViewModel main)
    {
        Main = main;
        BuildChoices();
    }

    public MainViewModel Main { get; }
    public ObservableCollection<RecentItem> Recent { get; } = [];
    public ObservableCollection<RecentItem> VisibleRecent { get; } = [];
    public ObservableCollection<SampleItem> Samples { get; } = [];
    public ObservableCollection<SampleItem> VisibleSamples { get; } = [];
    public ObservableCollection<CategoryChip> Categories { get; } = [];
    public ObservableCollection<RecoveredItem> Recovered { get; } = [];
    public bool HasRecovered => Recovered.Count > 0;

    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _associationStatus = "";
    [ObservableProperty] private bool _showSettings;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private IReadOnlyList<string> _difficulties = [];
    [ObservableProperty] private int _difficultyIndex;
    [ObservableProperty] private bool _showAllRecent;

    private string _category = "All";

    public string Version => "SewingCAD " + UpdateService.CurrentVersion;

    /// <summary>Snippet for configuring SewingCAD as an MCP server in Claude / other agents.</summary>
    public string McpCommand =>
        "{ \"mcpServers\": { \"sewingcad\": { \"command\": " +
        System.Text.Json.JsonSerializer.Serialize(FileAssociation.LauncherPath, Core.IO.SewingJsonContext.Default.String) +
        ", \"args\": [\"--mcp\"] } } }";

    [ObservableProperty] private string _skillStatus = "";

    /// <summary>The MCP configuration and the agent skill in one text, to paste to an AI agent.</summary>
    public string SkillAndConfig
    {
        get
        {
            using var stream = typeof(StartViewModel).Assembly.GetManifestResourceStream("agent-skill.md")!;
            using var reader = new StreamReader(stream);
            return $"MCP:\n```json\n{McpCommand}\n```\n\n{reader.ReadToEnd()}";
        }
    }

    [RelayCommand]
    private async Task CopySkill() =>
        SkillStatus = await Main.Dialogs.CopyTextAsync(SkillAndConfig) ? Loc.T("SkillCopied") : "";

    [RelayCommand]
    private void RegisterFileType()
    {
        AssociationStatus = FileAssociation.Register() ? Loc.T("FileTypeRegistered") : Loc.T("FileTypeWindowsOnly");
        Main.Settings.FileAssociationRegistered = true;
        Main.SaveSettings();
    }

    [RelayCommand]
    private void ToggleSettings() => ShowSettings = !ShowSettings;

    public bool HasRecent => Recent.Count > 0;
    public bool HasMoreRecent => Recent.Count > RecentShown;
    public string MoreRecentText => ShowAllRecent ? Loc.T("ShowFewer") : Loc.Instance.Format("ShowAllRecent", Recent.Count);
    public bool NoMatches => VisibleSamples.Count == 0;

    [RelayCommand]
    private void ToggleRecent() => ShowAllRecent = !ShowAllRecent;

    [RelayCommand]
    private void ClearFilters()
    {
        Search = "";
        DifficultyIndex = 0;
        SelectCategory("All");
    }

    partial void OnShowAllRecentChanged(bool value) => RefreshVisibleRecent();
    partial void OnSearchChanged(string value) => Filter();
    partial void OnDifficultyIndexChanged(int value) => Filter();

    private void SelectCategory(string key)
    {
        _category = key;
        foreach (var chip in Categories) chip.IsSelected = chip.Key == key;
        Filter();
    }

    private void BuildChoices()
    {
        Categories.Clear();
        foreach (var (key, _) in Chips)
            Categories.Add(new CategoryChip(this, key) { IsSelected = key == _category });
        var index = DifficultyIndex;
        Difficulties = [Loc.T("AnyDifficulty"), Loc.T("DifficultyEasy"), Loc.T("DifficultyMedium"), Loc.T("DifficultyHard")];
        // the box drops its selection when the list is replaced
        DifficultyIndex = -1;
        DifficultyIndex = Math.Max(0, index);
    }

    public void OnLanguageChanged()
    {
        BuildChoices();
        // names and summaries of the samples come in the language of the program
        if (Samples.Count > 0) LoadSamples();
        foreach (var r in Recent) r.OnLanguageChanged();
        foreach (var r in Recovered) r.OnLanguageChanged();
        OnPropertyChanged(nameof(MoreRecentText));
        Filter();
    }

    /// <summary>Lower case without Polish (and other) diacritics, so that "spodnica" finds "Spódnica".</summary>
    internal static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (c == 'ł') result.Append('l');
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) result.Append(c);
        return result.ToString();
    }

    private bool Matches(SampleItem item)
    {
        var keeps = Chips.First(c => c.Key == _category).Keeps;
        if (!keeps(item.Audience, item.Info.Category)) return false;
        var level = item.Info.Difficulty;
        if (DifficultyIndex > 0 && DifficultyIndex != (level <= 2 ? 1 : level == 3 ? 2 : 3)) return false;
        if (string.IsNullOrWhiteSpace(Search)) return true;
        var text = Fold($"{item.Name} {item.Summary} {item.Info.Category} {item.Category} {item.Info.Id}");
        return Fold(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(text.Contains);
    }

    private void Filter()
    {
        if (DifficultyIndex < 0) return;
        var wanted = Samples.Where(Matches).ToList();
        if (!wanted.SequenceEqual(VisibleSamples))
        {
            VisibleSamples.Clear();
            foreach (var s in wanted) VisibleSamples.Add(s);
        }
        OnPropertyChanged(nameof(NoMatches));
    }

    private void RefreshVisibleRecent()
    {
        VisibleRecent.Clear();
        foreach (var r in ShowAllRecent ? Recent : Recent.Take(RecentShown)) VisibleRecent.Add(r);
        OnPropertyChanged(nameof(MoreRecentText));
    }

    private void LoadSamples()
    {
        Samples.Clear();
        foreach (var s in SampleLibrary.List(Loc.Instance.Language))
            Samples.Add(new SampleItem(this, s));
    }

    public void Refresh()
    {
        ShowSettings = false;
        Recent.Clear();
        foreach (var r in Main.Settings.RecentProjects)
            Recent.Add(new RecentItem(this, r.Path, r.Name, r.OpenedAt.ToLocalTime(), File.Exists(r.Path)));
        RefreshVisibleRecent();
        if (Samples.Count == 0) LoadSamples();
        Filter();
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(HasMoreRecent));
        Recovered.Clear();
        foreach (var r in Main.Recovery.List())
            Recovered.Add(new RecoveredItem(this, r));
        OnPropertyChanged(nameof(HasRecovered));
    }

    public sealed partial class CategoryChip(StartViewModel owner, string key) : ObservableObject
    {
        public string Key { get; } = key;
        public string Label => Loc.T("Chip_" + Key);
        [ObservableProperty] private bool _isSelected;

        [RelayCommand]
        private void Select()
        {
            owner.SelectCategory(Key);
            // clicking the chosen chip again must not leave it looking unchosen
            OnPropertyChanged(nameof(IsSelected));
        }
    }

    public sealed partial class RecoveredItem(StartViewModel owner, RecoveredProject item) : ObservableObject
    {
        internal void OnLanguageChanged() => OnPropertyChanged(nameof(Details));

        public RecoveredProject Item { get; } = item;
        public string Name => Item.Name;
        public string Details => (Item.OriginalPath ?? Loc.T("NotSavedYet")) + " · " + Item.SavedAt.ToString("g", Loc.Instance.Dates);

        [RelayCommand]
        private void Restore() => owner.Main.RestoreRecovered(Item);

        [RelayCommand]
        private void Discard() => owner.Main.DiscardRecovered(Item);
    }

    /// <summary>The cutting lines of the pieces as laid out on the canvas.</summary>
    internal static IReadOnlyList<IReadOnlyList<Vec2>> OutlinesOf(EvaluatedProject pattern) =>
        [.. pattern.Pieces.Where(p => p.CutLine.Count > 2)
            .Select(p => (IReadOnlyList<Vec2>)p.CutLine.Select(v => v + new Vec2(p.Source.LayoutX, p.Source.LayoutY)).ToList())];

    public sealed partial class RecentItem(StartViewModel owner, string path, string name, DateTime openedAt, bool exists) : ObservableObject
    {
        public string Path { get; } = path;
        public string Name { get; } = name;
        public string Folder { get; } = System.IO.Path.GetDirectoryName(path) ?? "";
        public string OpenedAt => openedAt.ToString("g", Loc.Instance.Dates);
        internal void OnLanguageChanged() => OnPropertyChanged(nameof(OpenedAt));
        public bool Exists { get; } = exists;

        private IReadOnlyList<IReadOnlyList<Vec2>>? _outlines;
        private bool _asked;

        /// <summary>The cutting lines of the pieces as laid out on the canvas, drawn small; read when first shown.</summary>
        public IReadOnlyList<IReadOnlyList<Vec2>>? Outlines
        {
            get
            {
                if (!_asked && Exists)
                {
                    _asked = true;
                    Dispatcher.UIThread.Post(LoadOutlines, DispatcherPriority.Background);
                }
                return _outlines;
            }
        }

        private void LoadOutlines()
        {
            try
            {
                _outlines = OutlinesOf(ProjectEvaluator.Evaluate(ProjectSerializer.Load(Path)));
                OnPropertyChanged(nameof(Outlines));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // only a picture: a file that cannot be read says why when it is opened
            }
        }

        [RelayCommand]
        private void Open() => owner.Main.OpenFile(Path);

        [RelayCommand]
        private void Remove() => owner.Main.RemoveRecent(Path);
    }

    public sealed partial class SampleItem(StartViewModel owner, SampleLibrary.SampleInfo info) : ObservableObject
    {
        private static readonly Dictionary<string, Bitmap?> Pictures = [];

        public SampleLibrary.SampleInfo Info { get; } = info;
        public string Name => Info.Name;
        public string Summary => Info.Summary;
        public string Category => Loc.T("Cat_" + Info.Category) is var t && t != "Cat_" + Info.Category ? t : Info.CategoryName;
        /// <summary>English UI, but this sample has Polish texts only.</summary>
        public bool InPolish => !Info.Translated;
        public string Stars => new string('●', Info.Difficulty) + new string('○', Math.Max(0, 5 - Info.Difficulty));
        public string DifficultyText => Loc.Instance.Format("DifficultyOf", Info.Difficulty);
        public string Audience => Info.Audience;
        /// <summary>Has body measurements, so "Sew for me" makes sense.</summary>
        public bool Fits => Info.Fits;

        /// <summary>The 3D picture made by tools/Thumbnails.</summary>
        public Bitmap? Thumbnail
        {
            get
            {
                if (Pictures.TryGetValue(Info.Id, out var picture)) return picture;
                var uri = ThumbnailUri(Info.Id);
                if (AssetLoader.Exists(uri))
                {
                    using var stream = AssetLoader.Open(uri);
                    picture = new Bitmap(stream);
                }
                return Pictures[Info.Id] = picture;
            }
        }

        public static Uri ThumbnailUri(string id) => new($"avares://SewingCAD/Assets/Thumbs/{id}.webp");

        [RelayCommand]
        private void SewAlong() => owner.Main.SewAlong(Info.Id);

        [RelayCommand]
        private void SewForMe() => owner.Main.SewSample(Info.Id, null);

        [RelayCommand]
        private void Open() => owner.Main.OpenSample(Info.Id);
    }
}
