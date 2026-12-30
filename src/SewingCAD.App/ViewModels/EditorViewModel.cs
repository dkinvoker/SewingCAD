using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

public enum EditorTool { Select, Pen, Point, Line, Curve, Embroidery, Seam, Measure, Dart, Slash, Shape, Walk, Underlay }

public enum EditorTab { Pattern, Preview3D, Instructions, Description }

/// <summary>State and commands of an open project.</summary>
public sealed partial class EditorViewModel : ViewModelBase
{
    private readonly SnapshotStack _undo = new();
    private readonly SnapshotStack _redo = new();
    /// <summary>What the file (or the sample, or the new project) holds; null when that is not known.</summary>
    private ProjectSnapshot? _saved;
    private bool _isRebuilding;

    public EditorViewModel(MainViewModel main, Project project, string? filePath)
    {
        Main = main;
        Project = project;
        _projectId = project.Id;
        FilePath = filePath;
        _evaluated = ProjectEvaluator.Evaluate(project);
        _saved = ProjectSnapshot.Take(project);
        RebuildAll();
        SelectedPiece = Pieces.FirstOrDefault();
        SelectedStep = Steps.FirstOrDefault();
    }

    public MainViewModel Main { get; }
    public Project Project { get; private set; }
    public Loc L => Loc.Instance;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DisplayName))] private string? _filePath;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DisplayName))] private bool _isDirty;
    [ObservableProperty] private EvaluatedProject _evaluated;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private EditorTool _tool = EditorTool.Select;
    [ObservableProperty] private int _selectedTabIndex;
    /// <summary>Pointer position on the canvas in the coordinates of the selected piece (as used in point formulas).</summary>
    [ObservableProperty] private string _cursorPosition = "";

    // the boxes of the old tab disappear together with what is typed in them
    partial void OnSelectedTabIndexChanging(int value) => CommitPendingEdits();
    partial void OnSelectedTabIndexChanged(int value) => OnPropertyChanged(nameof(ShowToolbarSew));
    partial void OnSideTabIndexChanging(int value) => CommitPendingEdits();

    [RelayCommand]
    private void SelectTab(string index)
    {
        if (PrintPage == null && int.TryParse(index, out var i)) SelectedTabIndex = i;
    }
    [ObservableProperty] private int _sideTabIndex;
    /// <summary>The piece properties on the right can be folded away to give the drawing room.</summary>
    [ObservableProperty] private bool _showPieceProperties = true;

    public bool ShowCanvasHint => Main.Settings.ShowCanvasHint;

    [RelayCommand]
    private void ToggleCanvasHint()
    {
        Main.Settings.ShowCanvasHint = !Main.Settings.ShowCanvasHint;
        Main.SaveSettings();
        OnPropertyChanged(nameof(ShowCanvasHint));
    }
    [ObservableProperty] private string? _selectedPointName;
    [ObservableProperty] private int _selectedEdgeIndex = -1;
    [ObservableProperty] private bool _showPointNames = true;
    [ObservableProperty] private bool _showSeamAllowance = true;
    [ObservableProperty] private bool _showConstruction = true;
    [ObservableProperty] private bool _showAccessories = true;
    [ObservableProperty] private string _embroideryColor = "#C0392B";
    [ObservableProperty] private string _embroideryStitch = "satin";
    [ObservableProperty] private double _embroideryWidth = 2;

    public string DisplayName => (FilePath != null ? Path.GetFileNameWithoutExtension(FilePath) : Project.Name) + (IsDirty ? " •" : "");

    /// <summary>Name of this editor's crash-recovery copy.</summary>
    public string RecoveryId { get; init; } = Guid.NewGuid().ToString("N");

    partial void OnIsDirtyChanged(bool value)
    {
        Main.RaiseTitle();
        if (!value) Main.Recovery.Delete(RecoveryId);
    }
    partial void OnFilePathChanged(string? value)
    {
        Main.RaiseTitle();
        Watch(value);
        MoveProgress();
    }

    // ------------------------------------------------------------------ live reload (e.g. edits made by an AI agent through MCP)

    private FileSystemWatcher? _watcher;
    private string? _lastDiskText;
    private bool _reloadQueued;

    private void Watch(string? path)
    {
        StopWatching();
        if (path == null || !File.Exists(path)) return;
        try
        {
            _lastDiskText = File.ReadAllText(path);
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            };
            _watcher.Changed += (_, _) => QueueReload();
            _watcher.Renamed += (_, _) => QueueReload();
            _watcher.Created += (_, _) => QueueReload();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _watcher = null;
        }
    }

    public void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void QueueReload()
    {
        if (_reloadQueued) return;
        _reloadQueued = true;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            _reloadQueued = false;
            ReloadFromDisk();
        }, TimeSpan.FromMilliseconds(350));
    }

    /// <summary>Reloads the file if another program (typically the MCP server) changed it.</summary>
    public void ReloadFromDisk()
    {
        if (FilePath == null || !File.Exists(FilePath)) return;
        string text;
        try { text = File.ReadAllText(FilePath); }
        catch (UnauthorizedAccessException ex) { ShowError(Services.FileProblems.Opening(FilePath, ex)); return; }
        catch (IOException) { QueueReload(); return; }
        if (text == _lastDiskText)
        {
            HasDiskConflict = false;
            return;
        }
        if (IsDirty)
        {
            HasDiskConflict = true;
            return;
        }
        try
        {
            var project = ProjectSerializer.Deserialize(text);
            _lastDiskText = text;
            _projectId = project.Id ?? _projectId;
            ReplaceProject(project, markDirty: false);
            HasDiskConflict = false;
            Status = L["ReloadedFromDisk"];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // half-written file; the watcher tells when the rest is there
            ShowError(Services.FileProblems.Opening(FilePath, ex));
        }
    }

    /// <summary>The open file changed on disk while there are unsaved edits here: the user says which version stays.</summary>
    [ObservableProperty] private bool _hasDiskConflict;

    [RelayCommand]
    private void LoadFromDisk()
    {
        CommitPendingEdits();
        if (FilePath == null) return;
        try
        {
            var text = File.ReadAllText(FilePath);
            var project = ProjectSerializer.Deserialize(text);
            _lastDiskText = text;
            _projectId = project.Id ?? _projectId;
            ReplaceProject(project, markDirty: false);
            HasDiskConflict = false;
            Status = L["ReloadedFromDisk"];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError(Services.FileProblems.Opening(FilePath, ex));
        }
    }

    [RelayCommand]
    private void KeepMine()
    {
        if (FilePath == null) return;
        try
        {
            // this version of the file has been seen: saving may now overwrite it
            _lastDiskText = File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
            HasDiskConflict = false;
            Status = "";
            // the file holds the other version, whatever is undone here
            _saved = null;
            IsDirty = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(Services.FileProblems.Opening(FilePath, ex));
        }
    }

    /// <summary>The file holds something this editor has neither written nor read.</summary>
    private bool ChangedOnDisk(string path)
    {
        if (_lastDiskText == null || FilePath == null || Path.GetFullPath(path) != Path.GetFullPath(FilePath) || !File.Exists(path)) return false;
        return File.ReadAllText(path) != _lastDiskText;
    }

    // ------------------------------------------------------------------ collections

    public ObservableCollection<MeasurementRow> Measurements { get; } = [];
    public ObservableCollection<VariableRow> Variables { get; } = [];
    public ObservableCollection<string> ProfileNames { get; } = [];
    public ObservableCollection<PieceRow> Pieces { get; } = [];
    public ObservableCollection<PointRow> Points { get; } = [];
    public ObservableCollection<SegmentRow> Edges { get; } = [];
    public ObservableCollection<SegmentRow> InternalLines { get; } = [];
    public ObservableCollection<MaterialRow> Materials { get; } = [];
    public ObservableCollection<AccessoryRow> Accessories { get; } = [];
    public ObservableCollection<SeamRow> Seams { get; } = [];
    public ObservableCollection<StepRow> Steps { get; } = [];
    public ObservableCollection<string> Errors { get; } = [];

    public static IReadOnlyList<string> FabricTypeList => FabricTypes.All;
    public static IReadOnlyList<string> AccessoryTypeList => AccessoryTypes.All;
    public static IReadOnlyList<string> PatternList { get; } = ["none", "stripes", "checks", "dots", "herringbone"];
    public static IReadOnlyList<string> FinishList { get; } = ["plastic", "metal", "wood", "horn", "pearl", "fabric", "leather"];
    public static IReadOnlyList<string> StitchList { get; } = ["running", "backstitch", "satin", "chain", "stem", "cross", "french-knot", "fill"];
    public static IReadOnlyList<string> RegionList => Core.Rendering.GarmentRenderer.Regions;
    public static IReadOnlyList<string> MannequinList { get; } = ["male", "female"];

    // ------------------------------------------------------------------ 3D preview state

    /// <summary>Incremented after every change of the project; the 3D views re-render when it changes.</summary>
    [ObservableProperty] private int _revision;
    [ObservableProperty] private double _previewAngle = 20;
    [ObservableProperty] private double _previewElevation = 6;
    [ObservableProperty] private double _previewZoom = 1;
    [ObservableProperty] private bool _previewShowMannequin = true;
    [ObservableProperty] private bool _previewShowSeams = true;
    [ObservableProperty] private bool _previewShowAccessories = true;
    [ObservableProperty] private bool _previewShowEmbroidery = true;
    [ObservableProperty] private double _stepAngle = 20;
    [ObservableProperty] private double _stepZoom = 1;
    /// <summary>Show the 3D view of the selected instruction step under the page preview.</summary>
    [ObservableProperty] private bool _showStep3D;

    public int? SelectedStepIndex => SelectedStep == null ? null : Steps.IndexOf(SelectedStep);

    [RelayCommand]
    private void ResetPreview()
    {
        PreviewAngle = 20;
        PreviewElevation = 6;
        PreviewZoom = 1;
    }

    [RelayCommand]
    private void ViewFront() => PreviewAngle = 0;

    [RelayCommand]
    private void ViewSide() => PreviewAngle = 90;

    [RelayCommand]
    private void ViewBack() => PreviewAngle = 180;

    [RelayCommand]
    private async Task SavePreviewImage()
    {
        var path = await AskExportPath("SaveImage", "-3d", ".png", "PNG");
        if (path == null) return;
        var project = ProjectSerializer.Clone(Project);
        var options = new Core.Rendering.GarmentRenderOptions
        {
            Width = 1600, Height = 2000, Angle = PreviewAngle, Elevation = PreviewElevation, Zoom = PreviewZoom,
            ShowMannequin = PreviewShowMannequin, ShowSeams = PreviewShowSeams,
            ShowAccessories = PreviewShowAccessories, ShowEmbroidery = PreviewShowEmbroidery,
        };
        await TryExportAsync(path, file => File.WriteAllBytes(file, Core.Rendering.GarmentRenderer.Render(project, options).ToPng()));
    }
    public static IReadOnlyList<string> AudienceList { get; } = ["men", "women", "unisex", "kids"];

    [ObservableProperty] private PieceRow? _selectedPiece;
    [ObservableProperty] private StepRow? _selectedStep;
    [ObservableProperty] private MaterialRow? _selectedMaterial;

    public Piece? CurrentPiece => SelectedPiece?.Model;
    public EvaluatedPiece? CurrentEvaluated => CurrentPiece == null ? null : Evaluated.Piece(CurrentPiece.Id);

    // the boxes of the piece go on with another one: what is typed in them belongs to this one
    partial void OnSelectedPieceChanging(PieceRow? value)
    {
        if (!_isRebuilding && value != SelectedPiece) CommitPendingEdits();
    }

    partial void OnSelectedPieceChanged(PieceRow? value)
    {
        ForgetPicked();
        RebuildPieceDetails();
        OnPropertyChanged(nameof(CurrentPiece));
        OnPropertyChanged(nameof(CurrentEvaluated));
        NotifyPieceTools();
        RequestRedraw();
    }

    private void ForgetPicked()
    {
        IsPieceSelected = false;
        SelectedNotion = null;
        SelectedLine = null;
        SelectedPointName = null;
        SelectedEdgeIndex = -1;
        ClearConstruction();
    }

    partial void OnSelectedPointNameChanged(string? value)
    {
        if (value != null) (SelectedNotion, SelectedLine, IsPieceSelected) = (null, null, false);
        if (_keepPointGroup) return;
        _selectedPoints.Clear();
        if (value != null) _selectedPoints.Add(value);
        PointSelectionChanged();
    }

    partial void OnSelectedEdgeIndexChanged(int value)
    {
        if (_keepEdgeGroup) return;
        _selectedEdges.Clear();
        EdgeSelectionChanged();
        RequestRedraw();
    }
    partial void OnShowPointNamesChanged(bool value) => RequestRedraw();
    partial void OnShowSeamAllowanceChanged(bool value) => RequestRedraw();
    partial void OnShowConstructionChanged(bool value) => RequestRedraw();
    partial void OnShowAccessoriesChanged(bool value) => RequestRedraw();

    /// <summary>Raised when the canvas / 3D view must redraw.</summary>
    public event EventHandler? RedrawRequested;

    public void RequestRedraw() => RedrawRequested?.Invoke(this, EventArgs.Empty);

    // ------------------------------------------------------------------ project-level properties

    public string ProjectName
    {
        get => Project.Name;
        set => Apply(p => p.Name = value, nameof(ProjectName));
    }

    public string ProjectSummary
    {
        get => Project.Summary;
        set => Apply(p => p.Summary = value, nameof(ProjectSummary));
    }

    public string ProjectCategory
    {
        get => Project.Category;
        set => Apply(p => p.Category = value, nameof(ProjectCategory));
    }

    public static IReadOnlyList<string> ProjectKindList { get; } = Core.Model.ProjectKinds.All;

    public string ProjectKind
    {
        get => Project.Kind;
        set
        {
            Apply(p => p.Kind = value, nameof(ProjectKind));
            OnPropertyChanged(nameof(IsObjectProject));
            OnPropertyChanged(nameof(HasHood));
        }
    }

    public bool IsObjectProject => Project.IsObject;

    public string ProjectAudience
    {
        get => Project.Audience;
        set => Apply(p => p.Audience = value, nameof(ProjectAudience));
    }

    public int ProjectDifficulty
    {
        get => Project.Difficulty;
        set => Apply(p => p.Difficulty = Math.Clamp(value, 1, 5), nameof(ProjectDifficulty));
    }

    public string Description
    {
        get => Project.Description;
        set => Apply(p => p.Description = value, nameof(Description), coalesce: true);
    }

    public string ThreadColor
    {
        get => Project.ThreadColor;
        set
        {
            if (ColorUtil.IsValid(value)) Apply(p => p.ThreadColor = ColorUtil.Normalize(value), nameof(ThreadColor));
        }
    }

    public string Mannequin
    {
        get => Project.Preview.Mannequin;
        set => Apply(p => p.Preview.Mannequin = value, nameof(Mannequin));
    }

    /// <summary>The mannequins by name; a children's pattern is worn by a child, not by "Male".</summary>
    public IReadOnlyList<string> MannequinChoices =>
        [.. MannequinList.Select(m => L[(Project.Audience == "kids" ? "ManKid_" : "Man_") + m])];

    public int MannequinIndex
    {
        get => Project.Preview.Mannequin == "female" ? 1 : 0;
        set
        {
            if (value >= 0 && value < MannequinList.Count && value != MannequinIndex) Mannequin = MannequinList[value];
        }
    }

    public bool HoodDown
    {
        get => Project.Preview.HoodDown;
        set => Apply(p => p.Preview.HoodDown = value, nameof(HoodDown));
    }

    /// <summary>The garment has a hood (the 3D preview can show it up or down).</summary>
    public bool HasHood => !Project.IsObject && Project.Pieces.Any(p => p.Placement.Region == "hood" && !p.Placement.Hidden);

    public string ActiveProfile
    {
        get => string.IsNullOrEmpty(Project.ActiveProfile) ? L["DefaultMeasurements"] : Project.ActiveProfile;
        set
        {
            if (value == null) return;
            var name = value == L["DefaultMeasurements"] ? "" : value;
            if (name == Project.ActiveProfile) return;
            Apply(p => ProjectEditor.SetActiveProfile(p, name), nameof(ActiveProfile));
        }
    }

    private IReadOnlyList<string> _profileChoices = [];
    /// <summary>The same list as long as the names are the same: a box given a new list forgets what is selected.</summary>
    public IReadOnlyList<string> ProfileChoices => Keep(ref _profileChoices, [L["DefaultMeasurements"], .. ProfileNames]);

    /// <summary>The old list when the new one says the same.</summary>
    private static IReadOnlyList<string> Keep(ref IReadOnlyList<string> kept, List<string> now) => kept.SequenceEqual(now) ? kept : kept = now;

    // ------------------------------------------------------------------ editing core

    private string? _lastCoalesceKey;

    /// <summary>Applies an edit with undo support, re-evaluates and refreshes the UI.</summary>
    public bool Apply(Action<Project> edit, string? changedProperty = null, bool coalesce = false)
    {
        if (_isRebuilding) return false;
        var snapshot = ProjectSnapshot.Take(Project);
        var ticks = Ticks();
        try
        {
            edit(Project);
        }
        catch (Exception ex) when (ex is EditException or ExpressionException or ArgumentException or ArithmeticException or InvalidOperationException)
        {
            if (!ProjectSnapshot.Take(Project).Equals(snapshot))
            {
                // restore the model (the edit was partially applied) and keep the selection
                var (piece, point, edge, step) = (CurrentPiece?.Id, SelectedPointName, SelectedEdgeIndex, SelectedStepModelIndex);
                Project = snapshot.Restore();
                RefreshAfterEdit();
                if (Pieces.FirstOrDefault(p => p.Model.Id == piece) is { } row) SelectedPiece = row;
                OnPropertyChanged(nameof(SelectedPiece));
                (SelectedPointName, SelectedEdgeIndex) = (point, edge);
                if (step >= 0 && step < Steps.Count) SelectedStep = Steps[step];
            }
            else RebuildAll(); // the controls show the old value again
            ShowError(ex.Message);
            return false;
        }

        var now = ProjectSnapshot.Take(Project);
        if (now.Equals(snapshot))
        {
            // no-op (e.g. a binding echoing the current value): keep undo/redo history intact
            return true;
        }

        if (!(coalesce && _lastCoalesceKey == changedProperty))
            _undo.Push(snapshot);
        _lastCoalesceKey = coalesce ? changedProperty : null;
        _redo.Clear();
        IsDirty = !now.Equals(_saved);
        Status = "";
        if (changedProperty != null) OnPropertyChanged(changedProperty);
        CarryTicks(ticks);
        RefreshAfterEdit();
        return true;
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Set by the canvas: undo in the middle of a drag only calls off the drag. False when nothing is being dragged.</summary>
    public Func<bool>? CancelDrag { get; set; }

    [RelayCommand]
    public void Undo()
    {
        // the print dialog shows the pattern as it was when it opened
        if (PrintPage != null) return;
        if (CancelDrag?.Invoke() == true) return;
        if (_undo.Count == 0) return;
        Step(_undo, _redo);
    }

    [RelayCommand]
    public void Redo()
    {
        // the print dialog shows the pattern as it was when it opened
        if (PrintPage != null) return;
        if (CancelDrag?.Invoke() == true) return;
        if (_redo.Count == 0) return;
        Step(_redo, _undo);
    }

    private void Step(SnapshotStack from, SnapshotStack to)
    {
        to.Push(ProjectSnapshot.Take(Project));
        var state = from.Pop();
        SwapProject(state.Restore());
        _lastCoalesceKey = null;
        IsDirty = !state.Equals(_saved);
        RefreshAll();
    }

    /// <summary>Replaces the whole project (used by MCP live sync and reload).</summary>
    public void ReplaceProject(Project project, bool markDirty)
    {
        _undo.Push(ProjectSnapshot.Take(Project));
        ProjectSnapshot.SharePictures(Project, project);
        // what was undone belongs to the replaced project; the next edit starts its own undo step
        _redo.Clear();
        _lastCoalesceKey = null;
        SwapProject(project);
        var now = ProjectSnapshot.Take(Project);
        if (!markDirty) _saved = now;
        IsDirty = !now.Equals(_saved);
        RefreshAll();
    }

    /// <summary>Another state of the same project; the ticked steps stay ticked.</summary>
    private void SwapProject(Project project)
    {
        var ticks = Ticks();
        Project = project;
        CarryTicks(ticks);
    }

    private void RefreshAll()
    {
        var (selectedPiece, model) = (SelectedPiece?.Model.Id, SelectedPiece?.Model);
        var stepIndex = SelectedStep == null ? -1 : Steps.IndexOf(SelectedStep);
        Evaluated = ProjectEvaluator.Evaluate(Project);
        // what is selected may not exist in the new state; the rows are built only once then
        _selectedPoints.Clear();
        SelectedPointName = null;
        SelectedEdgeIndex = -1;
        RebuildAll();
        RefreshWalk();
        var row = Pieces.FirstOrDefault(p => p.Model.Id == selectedPiece) ?? Pieces.FirstOrDefault();
        if (row != SelectedPiece) SelectedPiece = row;
        else if (row != null && row.Model != model)
        {
            // the row stayed, the piece behind it is a new object
            ForgetPicked();
            OnPropertyChanged(nameof(SelectedPiece));
        }
        SelectedStep = stepIndex >= 0 && stepIndex < Steps.Count ? Steps[stepIndex] : Steps.FirstOrDefault();
        OnPropertyChanged(string.Empty);
        Revision++;
        RequestRedraw();
    }

    private void RefreshAfterEdit()
    {
        Evaluated = ProjectEvaluator.Evaluate(Project);
        RebuildAll();
        RefreshWalk();
        OnPropertyChanged(nameof(CurrentEvaluated));
        NotifyPieceTools();
        OnPropertyChanged(nameof(IsEmptyProject));
        OnPropertyChanged(nameof(ShowFirstSteps));
        EdgeSelectionChanged();
        OnPropertyChanged(nameof(CurrentPiece));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(FabricUsage));
        OnPropertyChanged(nameof(CanLocalizeNames));
        Revision++;
        RequestRedraw();
    }

    private void RebuildAll()
    {
        _isRebuilding = true;
        try
        {
            FindUsedMeasurements();
            Sync(Measurements, Project.Measurements, m => new MeasurementRow(this, m), r => r.Model);
            Sync(Variables, Project.Variables, v => new VariableRow(this, v), r => r.Model);
            SyncStrings(ProfileNames, Project.Profiles.Select(p => p.Name).ToList());
            OnPropertyChanged(nameof(CanNestSizes));
            OnPropertyChanged(nameof(ProjectKind));
            OnPropertyChanged(nameof(IsObjectProject));
            OnPropertyChanged(nameof(HasHood));
            Sync(Pieces, Project.Pieces, p => new PieceRow(this, p), r => r.Model, bind: (r, p) =>
            {
                if (r.Model.Id != p.Id) return false;
                r.Bind(p);
                return true;
            });
            Sync(Materials, Project.Materials, m => new MaterialRow(this, m), r => r.Model);
            Sync(Accessories, Project.Accessories, a => new AccessoryRow(this, a), r => r.Model);
            Sync(Seams, Project.Seams, s => new SeamRow(this, s), r => r.Model);
            Sync(Steps, Project.Instructions, s => new StepRow(this, s), r => r.Model);
            if (SelectedPiece != null && !Pieces.Contains(SelectedPiece)) SelectedPiece = Pieces.FirstOrDefault();
            RebuildPieceDetails();
            RebuildStyle();
            ListErrors();
            ScheduleCheck();
            OnPropertyChanged(nameof(ProfileChoices));
            NotifySizes();
            OnPropertyChanged(nameof(MannequinChoices));
            OnPropertyChanged(nameof(MannequinIndex));
            OnPropertyChanged(nameof(ActiveProfile));
            OnPropertyChanged(nameof(CanFitPeople));
            RefreshPeople();
            foreach (var r in Measurements) r.Refresh();
            foreach (var r in Variables) r.Refresh();
            foreach (var r in Pieces) r.Refresh();
            foreach (var r in Materials) r.Refresh();
            foreach (var r in Accessories) r.Refresh();
            foreach (var r in Seams) r.Refresh();
            foreach (var r in Steps) r.Refresh();
            NotifyMeasurements();
            RaiseStepViews();
        }
        finally
        {
            _isRebuilding = false;
        }
    }

    private void RebuildPieceDetails()
    {
        PrunePointSelection();
        var piece = CurrentPiece;
        var wasRebuilding = _isRebuilding;
        _isRebuilding = true;
        try
        {
            if (piece == null)
            {
                Points.Clear();
                ShownPoints.Clear();
                Edges.Clear();
                InternalLines.Clear();
                return;
            }
            Keep(ref _pointNames, [.. piece.Points.Select(p => p.Name)]);
            Sync(Points, piece.Points, p => new PointRow(this, piece, p), r => r.Model, r => r.Piece == piece, (r, p) => { r.Bind(piece, p); return true; });
            Sync(Edges, piece.Outline, s => new SegmentRow(this, piece, s, false), r => r.Model, r => r.Piece == piece, (r, s) => { r.Bind(piece, s); return true; });
            Sync(InternalLines, piece.InternalLines, s => new SegmentRow(this, piece, s, true), r => r.Model, r => r.Piece == piece, (r, s) => { r.Bind(piece, s); return true; });
            ListShownPoints();
            for (var i = 0; i < Edges.Count; i++) Edges[i].Index = i;
            for (var i = 0; i < InternalLines.Count; i++) InternalLines[i].Index = i;
            foreach (var p in Points)
            {
                p.Refresh();
                p.IsSelected = IsPointSelected(p.Name);
            }
            FindReferencedPoints();
            foreach (var e in Edges) e.Refresh();
            foreach (var e in InternalLines) e.Refresh();
        }
        finally
        {
            _isRebuilding = wasRebuilding;
        }
    }

    private IReadOnlyList<string> _pointNames = [];
    /// <summary>The points an edge of the shown piece can run between.</summary>
    internal IReadOnlyList<string> CurrentPointNames => _pointNames;

    /// <summary>The points in the list: helper points of the tools only on request, or when one of them is wrong.</summary>
    public ObservableCollection<PointRow> ShownPoints { get; } = [];
    [ObservableProperty] private bool _showHiddenPoints;
    partial void OnShowHiddenPointsChanged(bool value) => ListShownPoints();
    public bool HasHiddenPoints => CurrentPiece?.Points.Any(p => p.IsHidden) == true;
    public string HiddenPointsText => Loc.Instance.Format("HiddenPoints", CurrentPiece?.Points.Count(p => p.IsHidden) ?? 0);

    private void ListShownPoints()
    {
        Sync(ShownPoints, Points.Where(r => ShowHiddenPoints || !r.Model.IsHidden || r.HasXError || r.HasYError).ToList(), r => r, r => r);
        OnPropertyChanged(nameof(HasHiddenPoints));
        OnPropertyChanged(nameof(HiddenPointsText));
    }

    /// <summary>
    /// Keeps row view models stable (so focused text boxes survive refreshes). With <paramref name="bind"/> a row whose model is
    /// gone may show another one: the controls of a row take much longer to build than to fill.
    /// </summary>
    private static void Sync<TRow, TModel>(ObservableCollection<TRow> rows, IList<TModel> models, Func<TModel, TRow> create,
        Func<TRow, TModel> modelOf, Func<TRow, bool>? stillValid = null, Func<TRow, TModel, bool>? bind = null) where TModel : class
    {
        for (var i = 0; i < models.Count; i++)
        {
            var m = models[i];
            if (i < rows.Count && ReferenceEquals(modelOf(rows[i]), m) && (stillValid?.Invoke(rows[i]) ?? true)) continue;
            var existing = -1;
            for (var j = i + 1; j < rows.Count; j++)
                if (ReferenceEquals(modelOf(rows[j]), m) && (stillValid?.Invoke(rows[j]) ?? true)) { existing = j; break; }
            if (existing >= 0) rows.Move(existing, i);
            else if (bind != null && i < rows.Count && !((stillValid?.Invoke(rows[i]) ?? true) && models.Contains(modelOf(rows[i]))) && bind(rows[i], m)) continue;
            else rows.Insert(i, create(m));
        }
        while (rows.Count > models.Count) rows.RemoveAt(rows.Count - 1);
    }

    private static void SyncStrings(ObservableCollection<string> target, IList<string> values)
    {
        if (target.SequenceEqual(values)) return;
        target.Clear();
        foreach (var v in values) target.Add(v);
    }

    // ------------------------------------------------------------------ file commands

    [RelayCommand]
    public async Task<bool> Save()
    {
        CommitPendingEdits();
        if (FilePath == null) return await SaveAs();
        return SaveTo(FilePath);
    }

    [RelayCommand]
    public async Task<bool> SaveAs()
    {
        CommitPendingEdits();
        var path = await Main.Dialogs.SaveFileAsync(L["SaveProject"], SafeFileName(Project.Name) + Project.FileExtension, Project.FileExtension, "SewingCAD");
        // choosing the file in the dialog (and confirming to replace it) settles a conflict
        return path != null && SaveTo(path, overwrite: true);
    }

    public bool SaveTo(string path, bool overwrite = false)
    {
        try
        {
            if (!overwrite && ChangedOnDisk(path))
            {
                // the watcher may not have told yet (or not at all, on a network drive)
                HasDiskConflict = true;
                ShowError(L["NotSavedConflict"]);
                return false;
            }
            var id = Main.History.Claim(path, _projectId, FilePath);
            var kept = KeepReplacedVersion(path, id);
            Project.Id = id;
            ProjectSerializer.Save(Project, path);
            _projectId = id;
            kept &= Main.History.Add(path, Project, id: id);
            HasDiskConflict = false;
            _lastDiskText = _lastKeptText = File.ReadAllText(path);
            FilePath = path;
            _saved = ProjectSnapshot.Take(Project);
            IsDirty = false;
            Main.Settings.AddRecent(path, Project.Name);
            Main.SaveSettings();
            Status = Loc.Instance.Format("SavedTo", path) + (kept ? "" : " " + L["HistoryNotKept"]);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(FileProblem(path, SafeFile.IsLocked(path, replacing: true) ? new SafeFile.LockedException(path) : ex));
            return false;
        }
    }

    private static string SafeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "project" : name;
    }

    // ------------------------------------------------------------------ export / print

    [ObservableProperty] private PaperSize _paper = PaperSize.A4;
    [ObservableProperty] private bool _landscape;
    /// <summary>Print and SVG export with every size (measurement profile) nested on one pattern.</summary>
    [ObservableProperty] private bool _nestSizes;
    /// <summary>Projector file with light lines on black.</summary>
    [ObservableProperty] private bool _projectorDark;
    public bool CanNestSizes => Project.Profiles.Count >= 2;
    public static IReadOnlyList<PaperSize> PaperSizes { get; } = Enum.GetValues<PaperSize>();

    private PrintOptions BuildPrintOptions() => new()
    {
        Paper = Paper,
        Landscape = Landscape,
        Language = Loc.Instance.Language,
        ProfileName = NestSizes && CanNestSizes ? string.Join(", ", Project.Profiles.Select(p => p.Name))
            : string.IsNullOrEmpty(Project.ActiveProfile) ? L["DefaultMeasurements"] : Project.ActiveProfile,
        NestedSizes = NestSizes && CanNestSizes ? NestedSizes.Evaluate(Project) : null,
        Render = new RenderOptions(),
    };

    [RelayCommand]
    private async Task ExportPdf()
    {
        var path = await AskExportPath("ExportPdf", "", ".pdf", "PDF");
        if (path == null) return;
        ExportPdfTo(path);
    }

    public bool ExportPdfTo(string path)
    {
        PrintOptions? options = null;
        if (!TryExport(path, file => PrintExporter.Save(Evaluated, file, options = BuildPrintOptions()))) return false;
        _paperHint = PaperHint(options!);
        Status += _paperHint;
        return true;
    }

    // ---- the print dialog

    /// <summary>What to print, on which paper and in which sizes; null while the dialog is closed.</summary>
    [ObservableProperty] private PrintViewModel? _printPage;

    /// <summary>Opens the print dialog.</summary>
    [RelayCommand]
    public void ShowPrint()
    {
        CommitPendingEdits();
        PrintPage ??= new PrintViewModel(this);
    }

    /// <summary>Asks for a file and writes the PDF chosen in the print dialog.</summary>
    internal async Task<bool> SavePrint(EvaluatedProject pattern, PrintOptions options)
    {
        var path = await AskExportPath("ExportPdf", "", ".pdf", "PDF");
        return path != null && TryExport(path, file => PrintExporter.Save(pattern, file, options));
    }

    /// <summary>Opens the pattern chosen in the print dialog in the PDF program.</summary>
    internal bool OpenPrint(EvaluatedProject pattern, PrintOptions options) => PrintThrough(path => TryExport(path, file => PrintExporter.Save(pattern, file, options)));

    private string _paperHint = "";

    /// <summary>Says so when turning the paper would save sheets.</summary>
    private string PaperHint(PrintOptions options)
    {
        var (portrait, landscape) = PrintExporter.SheetCounts(Evaluated, options);
        var (now, other) = options.Landscape ? (landscape, portrait) : (portrait, landscape);
        return other >= now ? "" : " " + Loc.Instance.Format(options.Landscape ? "PortraitFewerSheets" : "LandscapeFewerSheets", other, now);
    }

    [RelayCommand]
    private async Task ExportSvg()
    {
        var path = await AskExportPath("ExportSvg", "", ".svg", "SVG");
        if (path == null) return;
        var render = new RenderOptions { Title = Project.Name };
        TryExport(path, file => SvgExporter.Save(NestSizes && CanNestSizes
            ? NestedSizes.Render(NestedSizes.Evaluate(Project), render)
            : PatternRenderer.Render(Evaluated, render), file));
    }

    [RelayCommand]
    private async Task ExportProjector()
    {
        var path = await AskExportPath("ExportProjector", "-projektor", ".pdf", "PDF");
        if (path == null) return;
        ExportProjectorTo(path);
    }

    public bool ExportProjectorTo(string path) => TryExport(path, file => ProjectorExporter.Save(Evaluated, file, new ProjectorOptions
    {
        Dark = ProjectorDark,
        Language = Loc.Instance.Language,
        ProfileName = string.IsNullOrEmpty(Project.ActiveProfile) ? null : Project.ActiveProfile,
    }));

    [RelayCommand]
    private async Task ExportDxf()
    {
        var path = await AskExportPath("ExportDxf", "", ".dxf", "DXF");
        if (path == null) return;
        ExportDxfTo(path);
    }

    public bool ExportDxfTo(string path) => TryExport(path, file =>
        DxfExporter.Save(NestSizes && CanNestSizes ? NestedSizes.Evaluate(Project) : [new SizeVariant(Project.ActiveProfile, Evaluated)], file));

    [RelayCommand]
    private async Task ExportBooklet()
    {
        var path = await AskExportPath("ExportBooklet", "-instrukcja", ".pdf", "PDF");
        if (path == null) return;
        var project = ProjectSerializer.Clone(Project);
        var options = new BookletOptions
        {
            Language = Loc.Instance.Language,
            ProfileName = string.IsNullOrEmpty(Project.ActiveProfile) ? null : Project.ActiveProfile,
        };
        await TryExportAsync(path, file => BookletExporter.Save(ProjectEvaluator.Evaluate(project), file, options));
    }

    [RelayCommand]
    private async Task ExportPracticeSheet()
    {
        var path = await AskExportPath("ExportPractice", Loc.Instance.IsPolish ? "-cwiczenia" : "-practice", ".pdf", "PDF");
        if (path == null) return;
        ExportPracticeSheetTo(path);
    }

    public bool ExportPracticeSheetTo(string path) => TryExport(path, file => HelpSheets.PracticeSheet(Loc.Instance.Language).Save(file));

    /// <summary>Generates a temporary PDF with the last settings and opens it in the system viewer for printing.</summary>
    [RelayCommand]
    private void Print()
    {
        CommitPendingEdits();
        PrintThrough(ExportPdfTo);
    }

    private bool PrintThrough(Func<string, bool> export)
    {
        _paperHint = "";
        string path;
        try
        {
            path = SafeFile.NewPrintPath(SafeFileName(Project.Name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(FileProblem(Path.GetTempPath(), ex));
            return false;
        }
        if (!export(path)) return false;
        if (Main.Dialogs.OpenExternally(path)) ShowExported(L["PrintOpened"] + _paperHint, path);
        else
        {
            ShowExported(Loc.Instance.Format("NoPdfViewer", path), path);
            StatusIsError = true;
        }
        return true;
    }

    public string FabricUsage
    {
        get
        {
            var parts = new List<string>();
            // length from the nested cutting layout of all piece copies on the fabric width
            var areas = Evaluated.FabricAreaByMaterial();
            foreach (var layout in CuttingLayout.Compute(Evaluated))
                parts.Add(Loc.Numbers($"{layout.Material.Name}: {areas.GetValueOrDefault(layout.Material.Id) / 10000:0.00} m² → {layout.BuyLength / 100:0.0#} m × {layout.FabricWidth:0} cm") +
                          $" ({Loc.Instance.Format("FabricEfficiency", Math.Round(layout.Efficiency * 100))}" +
                          (layout.Material.Shrinkage > 0 ? ", " + Loc.Instance.Format("IncludesShrinkage", Loc.Numbers($"{layout.Material.Shrinkage:0.#}")) : "") + ")");
            return string.Join("\n", parts);
        }
    }

    // ------------------------------------------------------------------ measurements & variables

    [RelayCommand]
    private void AddMeasurement()
    {
        var name = UniqueName("m", n => Project.Measurements.Any(m => m.Name == n) || Project.Variables.Any(v => v.Name == n));
        Apply(p => ProjectEditor.SetMeasurement(p, name, 10));
    }

    [RelayCommand]
    private void AddStandardMeasurements()
    {
        Apply(p => ProjectTemplates.AddStandardMeasurements(p, Loc.Instance.IsPolish, p.Audience == "women"));
        // no formula uses the new ones yet
        ShowAllMeasurements = true;
    }

    /// <summary>True when the project uses standard names from the other language (e.g. "waist" in the Polish UI).</summary>
    public bool CanLocalizeNames
    {
        get
        {
            var lang = Loc.Instance.Language;
            return Project.Measurements.Select(m => m.Name).Concat(Project.Variables.Select(v => v.Name))
                .Any(n => NameLocalizer.Translate(n, lang) != n);
        }
    }

    /// <summary>Renames standard measurements / variables to the UI language, rewriting all formulas.</summary>
    [RelayCommand]
    private void LocalizeNames()
    {
        var lang = Loc.Instance.Language;
        var count = 0;
        if (Apply(p => count = NameLocalizer.Localize(p, lang)))
            Status = Loc.Instance.Format("NamesLocalized", count);
    }

    /// <summary>Re-evaluates (error messages are localised) and refreshes all rows after a language switch.</summary>
    public void OnLanguageChanged()
    {
        RefreshAll();
        OnPropertyChanged(nameof(Blocks));
        OnPropertyChanged(nameof(ToolHint));
    }

    [RelayCommand]
    private void AddVariable()
    {
        var name = UniqueName("v", n => Project.Measurements.Any(m => m.Name == n) || Project.Variables.Any(v => v.Name == n));
        Apply(p => ProjectEditor.SetVariable(p, name, "0"));
    }

    [ObservableProperty] private string _newProfileName = "";

    [RelayCommand]
    private void AddProfile()
    {
        var name = string.IsNullOrWhiteSpace(NewProfileName) ? UniqueName(L["Person"], n => Project.FindProfile(n) != null) : NewProfileName.Trim();
        var values = Project.Measurements.ToDictionary(m => m.Name, m => Evaluated.Values.GetValueOrDefault(m.Name, m.Value));
        if (Apply(p => ProjectEditor.SetProfile(p, name, values, activate: true)))
            NewProfileName = "";
    }

    [RelayCommand]
    private void RemoveActiveProfile()
    {
        if (string.IsNullOrEmpty(Project.ActiveProfile)) return;
        Apply(p =>
        {
            p.Profiles.RemoveAll(x => x.Name == p.ActiveProfile);
            p.ActiveProfile = "";
        });
    }

    /// <summary>Sets a measurement value: in the active profile if one is selected, otherwise the default.</summary>
    public void SetMeasurementValue(Measurement m, double value)
    {
        Apply(p =>
        {
            var profile = string.IsNullOrEmpty(p.ActiveProfile) ? null : p.FindProfile(p.ActiveProfile);
            if (profile != null) profile.Values[m.Name] = value;
            else m.Value = value;
        });
    }

    private static string UniqueName(string prefix, Func<string, bool> taken)
    {
        for (var i = 1; ; i++)
        {
            var n = $"{prefix}{i}";
            if (!taken(n)) return n;
        }
    }

    // ------------------------------------------------------------------ pieces

    [RelayCommand]
    private void AddPiece()
    {
        var name = UniqueName(L["PieceDefaultName"] + " ", n => Project.Pieces.Any(p => p.Name == n));
        string? id = null;
        Apply(p => id = ProjectTemplates.AddRectangle(p, name, "30", "40").Id);
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == id);
    }

    [RelayCommand]
    private void DuplicatePiece()
    {
        if (CurrentPiece is not { } piece) return;
        string? id = null, back = null;
        if (!Apply(p =>
            {
                var copy = ProjectEditor.PastePiece(p, ProjectEditor.CopyPiece(p, piece.Id));
                (id, back) = (copy.Id, BackInstead(p, copy));
            })) return;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == id);
        IsPieceSelected = true;
        if (back != null) Status = Loc.Instance.Format("CopyIsBack", L["Reg_" + back]);
    }

    [RelayCommand]
    private void RemovePiece()
    {
        if (CurrentPiece is not { } piece) return;
        Apply(p => ProjectEditor.RemovePiece(p, piece.Id));
        SelectedPiece = Pieces.FirstOrDefault();
    }

    [RelayCommand]
    private void AddPoint()
    {
        if (CurrentPiece is not { } piece) return;
        var name = NextPointName(piece);
        Apply(p => ProjectEditor.SetPoint(p, piece.Id, name, "0", "0"));
        SelectedPointName = name;
    }

    public string NextPointName(Piece piece)
    {
        for (var i = 0; i < 26 * 10; i++)
        {
            var letter = (char)('A' + i % 26);
            var n = i < 26 ? letter.ToString() : $"{letter}{i / 26}";
            if (piece.FindPoint(n) == null) return n;
        }
        return UniqueName("P", x => piece.FindPoint(x) != null);
    }

    public void RemovePointRow(PointRow row) => Apply(p => ProjectEditor.RemovePoint(p, row.Piece.Id, row.Model.Name));

    [RelayCommand]
    private void AddEdge()
    {
        if (CurrentPiece is not { } piece || piece.Points.Count < 2) return;
        var from = piece.Outline.Count > 0 ? piece.Outline[^1].To : piece.Points[0].Name;
        var to = piece.Points.FirstOrDefault(x => x.Name != from)?.Name ?? from;
        Apply(p => ProjectEditor.AddSegment(p, piece.Id, from, to));
    }

    [RelayCommand]
    private void AddInternalLine()
    {
        if (CurrentPiece is not { } piece || piece.Points.Count < 2) return;
        Apply(p => ProjectEditor.AddSegment(p, piece.Id, piece.Points[0].Name, piece.Points[1].Name, isInternal: true));
    }

    public void RemoveSegmentRow(SegmentRow row) =>
        Apply(p =>
        {
            if (row.IsInternal) row.Piece.InternalLines.Remove(row.Model);
            else
                ProjectEditor.EditOutline(p, row.Piece, () =>
                {
                    row.Piece.Outline.Remove(row.Model);
                    return null;
                });
        });

    public void MoveSegmentRow(SegmentRow row, int delta)
    {
        var list = row.IsInternal ? row.Piece.InternalLines : row.Piece.Outline;
        var i = list.IndexOf(row.Model);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        Apply(p =>
        {
            if (row.IsInternal) (list[i], list[j]) = (list[j], list[i]);
            else
                ProjectEditor.EditOutline(p, row.Piece, () =>
                {
                    (list[i], list[j]) = (list[j], list[i]);
                    return null;
                });
        });
    }

    // ---- canvas interaction helpers (coordinates in piece space, cm)

    public void SelectPiece(Piece piece) => SelectedPiece = Pieces.FirstOrDefault(r => r.Model == piece);

    public string? AddPointAt(Piece piece, double x, double y)
    {
        var name = NextPointName(piece);
        return Apply(p =>
        {
            (x, y) = StartHere(piece, x, y);
            ProjectEditor.SetPoint(p, piece.Id, name, Fmt(x), Fmt(y));
        }) ? name : null;
    }

    public void AddSegmentBetween(Piece piece, string from, string to, bool curve)
    {
        if (from == to) return;
        Apply(p =>
        {
            if (curve)
            {
                var a = Evaluated.Piece(piece.Id)!.Points[from];
                var b = Evaluated.Piece(piece.Id)!.Points[to];
                var mid = (a + b) / 2 + (b - a).Perp.Normalized * (Core.Geometry.Vec2.Distance(a, b) * 0.2);
                var c = NextPointName(piece);
                ProjectEditor.SetPoint(p, piece.Id, c, Expression.FormatNumber(mid.X), Expression.FormatNumber(mid.Y), construction: true);
                ProjectEditor.AddSegment(p, piece.Id, from, to, SegmentKind.Quadratic, c);
            }
            else ProjectEditor.AddSegment(p, piece.Id, from, to);
        });
    }

    public void MovePiece(Piece piece, double dx, double dy) =>
        Apply(_ =>
        {
            piece.LayoutX = Math.Round(piece.LayoutX + dx, 2);
            piece.LayoutY = Math.Round(piece.LayoutY + dy, 2);
        });

    public void AddEmbroideryStroke(Piece piece, IReadOnlyList<double> points) =>
        Apply(p => ProjectEditor.AddEmbroideryStroke(p, piece.Id, points, EmbroideryColor, EmbroideryStitch, EmbroideryWidth));

    [RelayCommand]
    private void ClearEmbroidery()
    {
        if (CurrentPiece is not { } piece) return;
        Apply(p => p.Embroideries.RemoveAll(e => e.PieceId == piece.Id));
    }

    [RelayCommand]
    private void UndoLastEmbroideryStroke()
    {
        if (CurrentPiece is not { } piece) return;
        var emb = Project.Embroideries.LastOrDefault(e => e.PieceId == piece.Id && e.Strokes.Count > 0);
        if (emb == null) return;
        Apply(_ => emb.Strokes.RemoveAt(emb.Strokes.Count - 1));
    }

    [RelayCommand]
    private void SetTool(EditorTool tool) => Tool = tool;

    // ------------------------------------------------------------------ materials, accessories, seams

    [RelayCommand]
    private void AddMaterial()
    {
        var name = UniqueName(L["Fabric"] + " ", n => Project.Materials.Any(m => m.Name == n));
        Apply(p => ProjectEditor.AddMaterial(p, name, FabricTypes.Cotton, "#DDE3EA", 140));
    }

    public void RemoveMaterialRow(MaterialRow row) => Apply(p => ProjectEditor.RemoveMaterial(p, row.Model.Id));

    [RelayCommand]
    private void AddAccessory(string? type)
    {
        if (CurrentPiece is not { } piece) return;
        var b = CurrentEvaluated?.Bounds ?? new Core.Geometry.Rect(0, 0, 10, 10);
        var cx = Expression.FormatNumber(b.Center.X);
        var cy = Expression.FormatNumber(b.Center.Y);
        type ??= AccessoryTypes.Button;
        var linear = type is AccessoryTypes.Zipper or AccessoryTypes.Ribbon or AccessoryTypes.Fringe or AccessoryTypes.Lace or AccessoryTypes.Drawstring;
        Apply(p => ProjectEditor.AddAccessory(p, type, piece.Id, cx, cy,
            linear ? cx : null, linear ? Expression.FormatNumber(b.Center.Y + 15) : null,
            color: type == AccessoryTypes.Zipper ? "#2B2B2B" : "#F2F2F2",
            size: type switch { AccessoryTypes.Patch => 6, AccessoryTypes.Ribbon => 1.5, AccessoryTypes.Fringe => 4, _ => 1.2 }));
    }

    public void RemoveAccessoryRow(AccessoryRow row) => Apply(p => p.Accessories.Remove(row.Model));

    [RelayCommand]
    private void AddSeam()
    {
        if (Project.Pieces.Count == 0) return;
        var a = CurrentPiece ?? Project.Pieces[0];
        var b = Project.Pieces.FirstOrDefault(x => x != a) ?? a;
        if (a.Outline.Count == 0 || b.Outline.Count == 0) return;
        Apply(p => ProjectEditor.AddSeam(p, a.Id, 0, b.Id, 0));
    }

    public void RemoveSeamRow(SeamRow row) => Apply(p => ProjectEditor.RemoveSeam(p, row.Model));

    // ------------------------------------------------------------------ instructions

    /// <summary>Writes the steps from the pieces and seams, for a project that has none.</summary>
    [RelayCommand]
    private void DraftSteps()
    {
        CommitPendingEdits();
        if (Project.Pieces.Count == 0)
        {
            ShowError(L["DraftNeedsPiece"]);
            return;
        }
        if (!Apply(p => InstructionDraft.Apply(p, Loc.Instance.IsPolish))) return;
        SelectedStep = Steps.FirstOrDefault();
        EditInstructions = true;
        Status = Loc.Instance.Format("DraftMade", Steps.Count);
    }

    /// <summary>Adds steps for the pieces, seams and notions the instructions leave out; what is written stays.</summary>
    [RelayCommand]
    private void CompleteSteps()
    {
        CommitPendingEdits();
        if (Project.Pieces.Count == 0)
        {
            ShowError(L["DraftNeedsPiece"]);
            return;
        }
        if (InstructionDraft.IsComplete(Project, Loc.Instance.IsPolish))
        {
            Status = L["StepsComplete"];
            return;
        }
        InstructionChanges? changes = null;
        if (!Apply(p => changes = InstructionDraft.Track(p, () => InstructionDraft.Complete(p, Loc.Instance.IsPolish)))) return;
        SelectedStep = Steps.FirstOrDefault(s => changes!.Added.Contains(s.Model)) ?? SelectedStep ?? Steps.FirstOrDefault();
        string Titles(IEnumerable<InstructionStep> steps) => string.Join(", ", steps.Select(s => s.Title));
        var said = new List<string>();
        if (changes!.Added.Count > 0) said.Add(Loc.Instance.Format("StepsCompleted", changes.Added.Count));
        if (changes.Updated.Count > 0) said.Add(Loc.Instance.Format("StepsUpdated", Titles(changes.Updated)));
        if (changes.Removed.Count > 0) said.Add(Loc.Instance.Format("StepsRemoved", Titles(changes.Removed)));
        Status = string.Join(" ", said);
    }

    [RelayCommand]
    private void AddStep()
    {
        var index = SelectedStep == null ? Project.Instructions.Count : Steps.IndexOf(SelectedStep) + 1;
        Apply(p => ProjectEditor.AddInstruction(p, Loc.Instance.Format("StepN", p.Instructions.Count + 1), "", index: index));
        SelectedStep = Steps[Math.Min(index, Steps.Count - 1)];
        // the first step of an empty project must not throw the author into the reading view
        EditInstructions = true;
    }

    [RelayCommand]
    private void RemoveStep()
    {
        if (SelectedStep is not { } step) return;
        var i = Steps.IndexOf(step);
        Apply(p => p.Instructions.Remove(step.Model));
        SelectedStep = Steps.Count == 0 ? null : Steps[Math.Clamp(i, 0, Steps.Count - 1)];
    }

    [RelayCommand]
    private void MoveStepUp() => MoveStep(-1);

    [RelayCommand]
    private void MoveStepDown() => MoveStep(1);

    private void MoveStep(int delta)
    {
        if (SelectedStep is not { } step) return;
        var i = Project.Instructions.IndexOf(step.Model);
        var j = i + delta;
        if (j < 0 || j >= Project.Instructions.Count) return;
        Apply(p => (p.Instructions[i], p.Instructions[j]) = (p.Instructions[j], p.Instructions[i]));
        SelectedStep = Steps[j];
    }

    // ---- step figures

    private int SelectedStepModelIndex => SelectedStep == null ? -1 : Project.Instructions.IndexOf(SelectedStep.Model);

    private void AddFigures(Func<Project, InstructionStep, IEnumerable<StepFigure>> make)
    {
        var i = SelectedStepModelIndex;
        if (i < 0) return;
        Apply(p =>
        {
            foreach (var f in make(p, p.Instructions[i]).ToList()) ProjectEditor.AddFigure(p, i, f);
        });
    }

    /// <summary>Drawings generated from the step's pieces and seams (right sides together, stitching line, pins).</summary>
    [RelayCommand]
    private void AddAutoFigures() => AddFigures((p, step) =>
    {
        var figs = FigureFactory.ForStep(p, step);
        if (figs.Count == 0 && p.Pieces.Count > 0) figs.Add(FigureFactory.ForPieces(p, [p.Pieces[0].Id]));
        return figs;
    });

    [RelayCommand]
    private void AddSectionFigure(string? type) => AddFigures((_, _) => [FigureFactory.Section(type ?? SectionTypes.PlainSeamOpen)]);

    [RelayCommand]
    private void AddMachineFigure() => AddFigures((_, _) => [FigureFactory.Machine("straight", 2.5, needle: L["DefaultNeedle"], foot: L["DefaultFoot"])]);

    [RelayCommand]
    private void AddCuttingFigure() => AddFigures((p, _) => [FigureFactory.Cutting(p.Materials.FirstOrDefault()?.Id)]);

    [RelayCommand]
    private async Task AddImageFigure()
    {
        var i = SelectedStepModelIndex;
        if (i < 0) return;
        var path = await Main.Dialogs.OpenImageAsync();
        if (path == null) return;
        AddImageFigureFromFile(path, i);
    }

    /// <summary>Imports a picture (downscaled, JPEG) into the step.</summary>
    public void AddImageFigureFromFile(string path, int stepIndex)
    {
        byte[] data;
        try
        {
            data = Services.ImageImport.Prepare(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError(Loc.Instance.Format("ImageImportFailed", Services.FileProblems.Reading(ex)));
            return;
        }
        Apply(p =>
        {
            var img = ProjectEditor.AddImage(p, data, Path.GetFileNameWithoutExtension(path));
            ProjectEditor.AddFigure(p, stepIndex, new StepFigure { Kind = FigureKinds.Image, ImageId = img.Id, Caption = "" });
        });
    }

    [RelayCommand]
    private void PreviousStep()
    {
        if (SelectedStep == null || Steps.Count == 0) return;
        SelectedStep = Steps[Math.Max(0, Steps.IndexOf(SelectedStep) - 1)];
    }

    [RelayCommand]
    private void NextStep()
    {
        if (SelectedStep == null || Steps.Count == 0) return;
        SelectedStep = Steps[Math.Min(Steps.Count - 1, Steps.IndexOf(SelectedStep) + 1)];
    }

    partial void OnSelectedStepChanged(StepRow? value)
    {
        OnPropertyChanged(nameof(SelectedStepIndex));
        OnPropertyChanged(nameof(StepPosition));
        OnPropertyChanged(nameof(SewStepText));
        OnPropertyChanged(nameof(IsCurrentStepDone));
        RequestRedraw();
    }

    public string StepPosition =>
        SelectedStep == null ? "" : $"{Steps.IndexOf(SelectedStep) + 1} / {Steps.Count}";

    /// <summary>All instruction steps rendered as one Markdown document.</summary>
    public string InstructionsMarkdown =>
        string.Join("\n\n", Project.Instructions.Select((s, i) => $"## {i + 1}. {s.Title}\n\n{s.Body}"));

    [RelayCommand]
    private Task GoHome() => Main.GoHome();
}
