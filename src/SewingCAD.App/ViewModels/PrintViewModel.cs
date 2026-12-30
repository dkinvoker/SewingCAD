using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>A size or a pattern piece that can be ticked in the print dialog.</summary>
public sealed partial class PrintChoice(string id, string name, string note, bool chosen, Action changed) : ObservableObject
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Note { get; } = note;
    public bool HasNote => Note.Length > 0;
    [ObservableProperty] private bool _isChosen = chosen;
    partial void OnIsChosenChanged(bool value) => changed();
}

/// <summary>The print dialog: paper, sizes and pieces, with the number of sheets and their map worked out as they are chosen.</summary>
public sealed partial class PrintViewModel : ViewModelBase
{
    private readonly EditorViewModel _editor;
    /// <summary>The pattern as it was when the dialog opened; the background work must not touch the open project.</summary>
    private readonly Project _project;
    private readonly Dictionary<string, EvaluatedProject> _sizes = [];
    private bool _filling = true;

    public PrintViewModel(EditorViewModel editor)
    {
        _editor = editor;
        _project = ProjectSerializer.Clone(editor.Project);
        _paperIndex = Papers.IndexOf(editor.Paper);
        var nested = editor.NestSizes && editor.CanNestSizes;
        Sizes = [.. new[] { "" }.Concat(_project.Profiles.Select(p => p.Name))
            .Select(n => new PrintChoice(n, n.Length == 0 ? Loc.T("DefaultMeasurements") : n, "", nested ? n.Length > 0 : n == _project.ActiveProfile, Changed))];
        var pattern = Evaluate(_project.ActiveProfile);
        Pieces = [.. pattern.Pieces.Where(p => p.SeamLine.Count >= 3)
            .Select(p => new PrintChoice(p.Source.Id, p.Source.Name, PatternRenderer.CutText(p.Source, Loc.Instance.IsPolish), true, Changed))];
        _filling = false;
        Changed();
    }

    // ---------------------------------------------------------------- choices

    private static readonly List<PaperSize> Papers = [.. Enum.GetValues<PaperSize>()];
    public IReadOnlyList<string> PaperNames { get; } = [.. Papers.Select(p => Loc.T("Paper_" + p))];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsTiled))] private int _paperIndex;
    partial void OnPaperIndexChanged(int value) => Changed();
    private PaperSize Paper => Papers[Math.Max(0, PaperIndex)];
    /// <summary>A plotter prints one long page: there are no sheets to count and join.</summary>
    public bool IsTiled => Paper != PaperSize.Plotter;

    /// <summary>The way of the paper picked by hand; null: whichever needs fewer sheets.</summary>
    private bool? _landscape;
    private bool _fewerLandscape;
    public bool IsLandscape { get => _landscape ?? _fewerLandscape; set { if (value) Turn(true); } }
    public bool IsPortrait { get => !IsLandscape; set { if (value) Turn(false); } }
    [ObservableProperty] private string _portraitText = Loc.T("Portrait");
    [ObservableProperty] private string _landscapeText = Loc.T("Landscape");

    private void Turn(bool landscape)
    {
        if (landscape == IsLandscape) return;
        _landscape = landscape;
        ShowLayout();
    }

    public IReadOnlyList<PrintChoice> Sizes { get; }
    public bool HasSizes => Sizes.Count > 1;
    public IReadOnlyList<PrintChoice> Pieces { get; }
    [ObservableProperty] private bool _withCover = true;

    [RelayCommand]
    private void AllPieces() => Tick(true);

    [RelayCommand]
    private void NoPieces() => Tick(false);

    private void Tick(bool all)
    {
        _filling = true;
        foreach (var p in Pieces) p.IsChosen = all;
        _filling = false;
        Changed();
    }

    // ---------------------------------------------------------------- the result

    private (PrintLayout Portrait, PrintLayout Landscape)? _layouts;
    /// <summary>The sheets with the pieces on them, for the map.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMap))] private PrintLayout? _layout;
    public bool HasMap => Layout != null && IsTiled;
    [ObservableProperty] private string _summary = "";
    /// <summary>Why nothing can be printed yet.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem), nameof(CanPrint))] private string? _problem;
    public bool HasProblem => Problem != null;
    public bool CanPrint => Problem == null;

    /// <summary>Done when the sheets of the last choice are counted.</summary>
    public Task Counting { get; private set; } = Task.CompletedTask;
    private int _version;

    private EvaluatedProject Evaluate(string size)
    {
        if (_sizes.TryGetValue(size, out var known)) return known;
        var project = ProjectSerializer.Clone(_project);
        project.ActiveProfile = size;
        return _sizes[size] = ProjectEvaluator.Evaluate(project);
    }

    private (EvaluatedProject Pattern, PrintOptions Options) Build(bool landscape)
    {
        var sizes = Sizes.Where(s => s.IsChosen).ToList();
        var pieces = Pieces.Where(p => p.IsChosen).Select(p => p.Id).ToHashSet();
        return (Evaluate(sizes[0].Id), new PrintOptions
        {
            Paper = Paper,
            Landscape = landscape,
            Language = Loc.Instance.Language,
            IncludeCoverPage = WithCover,
            ProfileName = string.Join(", ", sizes.Select(s => s.Name)),
            NestedSizes = sizes.Count > 1 ? [.. sizes.Select(s => new SizeVariant(s.Name, Evaluate(s.Id)))] : null,
            Render = new RenderOptions { PieceIds = pieces.Count == Pieces.Count ? null : pieces },
        });
    }

    private void Changed()
    {
        if (_filling) return;
        _version++;
        Problem = Pieces.Count == 0 ? Loc.T("PrintNoPieces") : !Pieces.Any(p => p.IsChosen) ? Loc.T("PrintChoosePiece") : !Sizes.Any(s => s.IsChosen) ? Loc.T("PrintChooseSize") : null;
        if (HasProblem || !IsTiled)
        {
            _layouts = null;
            Layout = null;
            Summary = HasProblem ? "" : Loc.T("PrintOnePage");
            return;
        }
        // one count at a time; choices made meanwhile are looked at when it is done
        if (Counting.IsCompleted) Counting = CountAsync();
    }

    private async Task CountAsync()
    {
        while (!HasProblem && IsTiled)
        {
            var version = _version;
            Summary = Loc.T("PrintCounting");
            var ((pattern, upright), (_, sideways)) = (Build(false), Build(true));
            var layouts = await Task.Run(() =>
            {
                var other = Task.Run(() => PrintExporter.Layout(pattern, sideways));
                return (PrintExporter.Layout(pattern, upright), other.GetAwaiter().GetResult());
            });
            if (version != _version) continue;
            _layouts = layouts;
            ShowLayout();
            return;
        }
    }

    private void ShowLayout()
    {
        if (_layouts is not var (portrait, landscape)) return;
        _fewerLandscape = landscape.Tiles.Count < portrait.Tiles.Count;
        PortraitText = $"{Loc.T("Portrait")} ({portrait.Tiles.Count})";
        LandscapeText = $"{Loc.T("Landscape")} ({landscape.Tiles.Count})";
        Layout = IsLandscape ? landscape : portrait;
        Summary = Loc.Instance.Format("PrintSheets", Layout.Tiles.Count, Layout.Rows, Layout.Columns);
        OnPropertyChanged(nameof(IsLandscape));
        OnPropertyChanged(nameof(IsPortrait));
    }

    // ---------------------------------------------------------------- commands

    /// <summary>The way of the paper may still depend on a count that is running.</summary>
    private async Task<(EvaluatedProject Pattern, PrintOptions Options)?> Chosen()
    {
        if (!CanPrint) return null;
        if (_landscape == null) await Counting;
        if (!CanPrint) return null;
        // the next print starts from the same paper
        _editor.Paper = Paper;
        return Build(IsLandscape);
    }

    [RelayCommand]
    private async Task Print()
    {
        if (await Chosen() is var (pattern, options) && _editor.OpenPrint(pattern, options)) Close();
    }

    [RelayCommand]
    private async Task SavePdf()
    {
        if (await Chosen() is var (pattern, options) && await _editor.SavePrint(pattern, options)) Close();
    }

    [RelayCommand]
    public void Close() => _editor.PrintPage = null;
}
