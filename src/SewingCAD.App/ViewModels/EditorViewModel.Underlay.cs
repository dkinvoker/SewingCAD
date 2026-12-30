using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>What lies under or over the drawing to compare it with: a photo of an existing pattern and the other sizes.</summary>
public partial class EditorViewModel
{
    // ------------------------------------------------------------------ all sizes on top of each other

    /// <summary>Thin outlines of the other sizes round the one being drawn.</summary>
    [ObservableProperty] private bool _showAllSizes;
    partial void OnShowAllSizesChanged(bool value) => RequestRedraw();

    private EvaluatedProject? _sizesOf;
    private IReadOnlyList<SizeVariant> _allSizes = [];

    /// <summary>Every size of the pattern as it is now; empty when they are not shown.</summary>
    public IReadOnlyList<SizeVariant> AllSizes
    {
        get
        {
            if (!ShowAllSizes || !CanNestSizes) return [];
            if (_sizesOf != Evaluated) (_sizesOf, _allSizes) = (Evaluated, NestedSizes.Evaluate(Project));
            return _allSizes;
        }
    }

    // ------------------------------------------------------------------ the photo

    /// <summary>Longest side of an imported photo in pixels: a metre of paper keeps a third of a millimetre.</summary>
    private const int UnderlayPixels = 3000;

    public ProjectImage? UnderlayImage => Project.FindImage(Project.Underlay?.ImageId);
    public bool HasUnderlay => UnderlayImage != null;
    public bool NoUnderlay => !HasUnderlay;
    public bool CanEditUnderlay => HasUnderlay && !UnderlayLocked;

    // the two places clicked on the photo, in its pixels
    private Vec2? _markA, _markB;
    public (Vec2? A, Vec2? B) UnderlayMarks => HasUnderlay ? (_markA, _markB) : (null, null);
    public bool HasUnderlayMarks => CanEditUnderlay && _markA != null && _markB != null;

    /// <summary>What the two marks are apart in reality (cm).</summary>
    [ObservableProperty] private string _underlayDistance = "";

    public double UnderlayOpacity
    {
        get => Project.Underlay?.Opacity ?? 1;
        set
        {
            if (HasUnderlay && Math.Abs(value - UnderlayOpacity) > 1e-6) Apply(p => p.Underlay!.Opacity = Math.Round(Math.Clamp(value, 0, 1), 2), nameof(UnderlayOpacity), coalesce: true);
        }
    }

    public bool ShowUnderlay
    {
        get => Project.Underlay is { Hidden: false };
        set { if (HasUnderlay && value != ShowUnderlay) EditUnderlay(p => p.Underlay!.Hidden = !value); }
    }

    public bool UnderlayLocked
    {
        get => Project.Underlay?.Locked == true;
        set { if (HasUnderlay && value != UnderlayLocked) EditUnderlay(p => p.Underlay!.Locked = value); }
    }

    /// <summary>Degrees, clockwise.</summary>
    public string UnderlayRotation
    {
        get => (Project.Underlay?.Rotation ?? 0).ToString("0.#", Loc.Instance.Culture);
        set
        {
            if (value == UnderlayRotation) return;
            if (RowBase.TryNumber(value, out var degrees)) EditUnderlay(p => ProjectEditor.TurnUnderlay(p, degrees));
            else ShowError(L["UnderlayBadNumber"]);
            OnPropertyChanged();
        }
    }

    private bool EditUnderlay(Action<Project> edit)
    {
        var done = Apply(edit);
        NotifyUnderlay();
        return done;
    }

    private void NotifyUnderlay()
    {
        foreach (var name in (string[])[nameof(HasUnderlay), nameof(NoUnderlay), nameof(CanEditUnderlay), nameof(HasUnderlayMarks), nameof(UnderlayOpacity),
                     nameof(ShowUnderlay), nameof(UnderlayLocked), nameof(UnderlayRotation), nameof(ShowFirstSteps), nameof(ToolHint)]) OnPropertyChanged(name);
        RequestRedraw();
    }

    [RelayCommand]
    private async Task ChooseUnderlay()
    {
        CommitPendingEdits();
        if (await Main.Dialogs.OpenImageAsync() is { } path) await LoadUnderlay(path);
    }

    /// <summary>Puts a photo under the drawing, in the middle of the pattern.</summary>
    public async Task<bool> LoadUnderlay(string path)
    {
        byte[] data;
        Status = L["Working"];
        try
        {
            data = await Task.Run(() => ImageImport.Prepare(File.ReadAllBytes(path), UnderlayPixels));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError(Loc.Instance.Format("ImageImportFailed", FileProblems.Reading(ex)));
            return false;
        }
        var drawn = Evaluated.Pieces.Where(p => p.Points.Count > 0).SelectMany(p => p.Points.Values.Select(v => v + new Vec2(p.Source.LayoutX, p.Source.LayoutY))).ToList();
        var middle = drawn.Count > 0 ? Rect.FromPoints(drawn) is var b ? new Vec2(b.X + b.Width / 2, b.Y + b.Height / 2) : default : new Vec2(40, 40);
        ClearUnderlayMarks();
        if (!EditUnderlay(p => ProjectEditor.SetUnderlay(p, data, Path.GetFileNameWithoutExtension(path), middle))) return false;
        Tool = EditorTool.Underlay;
        RequestFit();
        return true;
    }

    /// <summary>The tool with which the photo is chosen, scaled and moved.</summary>
    [RelayCommand]
    private void AdjustUnderlay()
    {
        Tool = EditorTool.Underlay;
        if (!HasUnderlay) ChooseUnderlayCommand.Execute(null);
        else ShowUnderlay = true;
    }

    [RelayCommand]
    private void RemoveUnderlay()
    {
        ClearUnderlayMarks();
        EditUnderlay(ProjectEditor.RemoveUnderlay);
        Tool = EditorTool.Select;
    }

    /// <summary>A click on the photo: the first end of a known distance, the second one, then a new first one.</summary>
    public void MarkUnderlay(Vec2 pixel)
    {
        if (_markA == null || _markB != null) (_markA, _markB) = (pixel, null);
        else _markB = pixel;
        NotifyUnderlay();
        if (HasUnderlayMarks) UnderlayMarked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Both ends are marked: the distance can be typed.</summary>
    public event EventHandler? UnderlayMarked;

    public bool ClearUnderlayMarks()
    {
        if (_markA == null) return false;
        _markA = _markB = null;
        NotifyUnderlay();
        return true;
    }

    [RelayCommand]
    public void ScaleUnderlay()
    {
        if (!HasUnderlayMarks) return;
        if (!RowBase.TryNumber(UnderlayDistance, out var cm))
        {
            ShowError(L["UnderlayBadNumber"]);
            return;
        }
        if (!EditUnderlay(p => ProjectEditor.ScaleUnderlay(p, _markA!.Value, _markB!.Value, cm))) return;
        Status = Loc.Instance.Format("UnderlayScaled", Loc.Numbers($"{UnderlayImage!.Width * Project.Underlay!.Scale:0.0}"), Loc.Numbers($"{UnderlayImage.Height * Project.Underlay.Scale:0.0}"));
        RequestFit();
    }

    [RelayCommand]
    private void StraightenUnderlay()
    {
        if (HasUnderlayMarks) EditUnderlay(p => ProjectEditor.StraightenUnderlay(p, _markA!.Value, _markB!.Value));
    }

    [RelayCommand]
    private void QuarterTurnUnderlay()
    {
        if (CanEditUnderlay) EditUnderlay(p => ProjectEditor.TurnUnderlay(p, p.Underlay!.Rotation + 90));
    }

    /// <summary>The photo was dragged or turned on the canvas.</summary>
    public void PlaceUnderlay(Underlay to) => EditUnderlay(p =>
    {
        ProjectEditor.MoveUnderlay(p, to.X - p.Underlay!.X, to.Y - p.Underlay.Y);
        ProjectEditor.TurnUnderlay(p, to.Rotation);
    });
}
