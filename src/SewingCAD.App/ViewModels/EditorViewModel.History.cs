using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>Earlier saved states of the open project.</summary>
public partial class EditorViewModel
{
    private string? _lastKeptText;
    /// <summary>The id of the project in its file. Undo, and versions without it, do not change it.</summary>
    private string? _projectId;

    public ObservableCollection<VersionRow> Versions { get; } = [];
    [ObservableProperty] private bool _hasNoVersions = true;

    /// <summary>What saving is about to replace goes into the history, unless it is there already (made by an agent, on another computer, by an older SewingCAD).</summary>
    /// <returns>False when it should have been kept and could not.</returns>
    private bool KeepReplacedVersion(string path, string id)
    {
        try
        {
            if (!File.Exists(path) || File.ReadAllText(path) is not { } text || text == _lastKeptText) return true;
            return Main.History.Add(path, ProjectSerializer.Deserialize(text), File.GetLastWriteTimeUtc(path), id);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // not a project, or not readable: nothing to keep
            return true;
        }
    }

    /// <summary>The project came from a recovery copy: no file holds this state.</summary>
    internal void NeverSaved() => _saved = null;

    /// <summary>Lists the versions; called when the list opens.</summary>
    [RelayCommand]
    public void LoadVersions()
    {
        CommitPendingEdits();
        Versions.Clear();
        if (FilePath != null)
            foreach (var version in Main.History.List(FilePath, _projectId)) Versions.Add(new VersionRow(this, version));
        HasNoVersions = Versions.Count == 0;
    }

    internal void RestoreVersion(VersionRow row)
    {
        Project project;
        try
        {
            project = Main.History.Load(row.Version);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError(Loc.Instance.Format("VersionDamaged", row.Time, FileProblems.Reading(ex)));
            return;
        }
        ReplaceProject(project, markDirty: true);
        Status = Loc.Instance.Format("VersionRestored", row.Time);
    }
}

/// <summary>One saved state in the "History" list.</summary>
public sealed partial class VersionRow(EditorViewModel editor, SavedVersion version) : ObservableObject
{
    public SavedVersion Version { get; } = version;

    public string Time
    {
        get
        {
            var at = Version.SavedAt.ToLocalTime();
            var key = (DateTime.Today - at.Date).Days switch { 0 => "TodayAt", 1 => "YesterdayAt", _ => null };
            return key == null ? at.ToString("g", Loc.Instance.Dates) : Loc.Instance.Format(key, at.ToString("t", Loc.Instance.Dates));
        }
    }

    [ObservableProperty] private string _details = "";
    /// <summary>The same as what is on the canvas now: nothing to restore.</summary>
    [ObservableProperty] private bool _isCurrent;

    private IReadOnlyList<IReadOnlyList<Vec2>>? _outlines;
    private bool _asked;

    /// <summary>The cutting lines, drawn small; read when first shown.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>>? Outlines
    {
        get
        {
            if (!_asked)
            {
                _asked = true;
                Dispatcher.UIThread.Post(Read, DispatcherPriority.Background);
            }
            return _outlines;
        }
    }

    private void Read()
    {
        try
        {
            var project = editor.Main.History.Load(Version);
            _outlines = StartViewModel.OutlinesOf(ProjectEvaluator.Evaluate(project));
            Details = Loc.Instance.Format("VersionPieces", project.Pieces.Count);
            IsCurrent = ProjectSnapshot.Take(project).Equals(ProjectSnapshot.Take(editor.Project));
            OnPropertyChanged(nameof(Outlines));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Details = Loc.T("VersionUnreadable");
        }
    }

    [RelayCommand]
    private void Restore() => editor.RestoreVersion(this);
}
