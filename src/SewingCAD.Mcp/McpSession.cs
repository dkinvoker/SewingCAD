using System.Security.Cryptography;
using System.Text.Json;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Mcp;

/// <summary>
/// State shared by all tool calls of one MCP session: the open project, its file and the undo history.
/// The file is shared with the desktop app, so it is read again when somebody else has written it.
/// </summary>
public sealed class McpSession
{
    private readonly SnapshotStack _undo = new(maxSteps: 30);
    /// <summary>Hash of the file as this session last read or wrote it.</summary>
    private string? _knownHash;
    private bool _unsaved;

    public Project? Project { get; private set; }
    public string? Path { get; private set; }
    public bool AutoSave { get; private set; } = true;
    private string? _startNote;
    /// <summary>The user's saved people (read only here).</summary>
    public string PeopleFile { get; set; } = PeopleLibrary.DefaultPath;
    /// <summary>Where earlier saved states are kept; null: nowhere.</summary>
    public VersionHistory? History { get; set; }
    /// <summary>The file as it was opened: put into the history before this session writes over it.</summary>
    private ProjectSnapshot? _opened;
    /// <summary>The file was changed by someone else while this session had unsaved edits: nothing is written until the agent decides.</summary>
    public bool Conflict { get; private set; }

    public Project Require() =>
        Project ?? throw new EditException("No project is open. Call new_project, open_project or open_sample first.");

    /// <summary>Why the current state is not in the file, or null when it is.</summary>
    public string? NotSaved =>
        Project == null ? null
        : Path == null ? "The project has no file yet: save_project with a path."
        : !_unsaved ? null
        : Conflict ? "The file was changed outside this session: open_project takes that version, save_project with overwrite=true keeps yours, another path keeps both."
        : "Autosave is off: save_project writes the changes.";

    /// <summary>Turning it on also writes what is pending.</summary>
    public void SetAutoSave(bool enabled)
    {
        AutoSave = enabled;
        if (enabled && _unsaved && Path != null && !Conflict) Write();
    }

    /// <summary>Opens the file given on the command line. A file that cannot be read must not end the server: the first call tells why.</summary>
    public void OpenAtStart(string path)
    {
        try
        {
            Open(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _startNote = $"Note: the project given at start, {path}, could not be opened ({ex.Message}). No project is open: call open_project or new_project.";
        }
    }

    /// <summary>The note about the start, once.</summary>
    public string? TakeStartNote()
    {
        var note = _startNote;
        _startNote = null;
        return note;
    }

    /// <summary>"pl" when the project uses Polish measurement names, otherwise "en".</summary>
    public string Language => Project is { Measurements.Count: > 0 } p && BlockLibrary.UsesPolishNames(p) ? "pl" : "en";

    /// <summary>Reads a project file and proves that it can be evaluated before it replaces anything.</summary>
    public static Project Load(string path) => Parse(File.ReadAllText(path));

    public static Project Parse(string json)
    {
        try
        {
            var project = ProjectSerializer.Deserialize(json);
            ProjectEvaluator.Evaluate(project);
            foreach (var seam in project.Seams) _ = seam.AllEdges().Count();
            return project;
        }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException("The project JSON is damaged or incomplete: " + ex.Message);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not a valid project JSON: " + ex.Message);
        }
    }

    /// <summary>Opens a file.</summary>
    public void Open(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var hash = HashFile(path);
        SetProject(Load(path), path);
        _knownHash = hash;
        if (History != null) _opened = ProjectSnapshot.Take(Project!);
    }

    /// <summary>Makes a project from elsewhere current; with a path it is written there at once.</summary>
    public void Start(Project project, string? path, bool overwrite)
    {
        if (path != null)
        {
            path = System.IO.Path.GetFullPath(path);
            RequireFree(path, overwrite);
            ProjectSerializer.Save(project, path);
        }
        SetProject(project, path);
        _knownHash = path == null ? null : HashFile(path);
    }

    private void SetProject(Project project, string? path)
    {
        Project = project;
        Path = path;
        _undo.Clear();
        _opened = null;
        _unsaved = false;
        Conflict = false;
    }

    private static void RequireFree(string path, bool overwrite)
    {
        if (!overwrite && File.Exists(path)) throw new EditException($"{path} already exists. Choose another path, open_project to edit it, or pass overwrite=true to replace it.");
    }

    public void Save(string? path, bool overwrite)
    {
        var target = path == null ? Path ?? throw new EditException("No path: pass a path") : System.IO.Path.GetFullPath(path);
        if (target != Path) RequireFree(target, overwrite);
        else if (Conflict && !overwrite)
            throw new EditException("The file was changed by someone else meanwhile. open_project takes their version, save_project with overwrite=true keeps yours, another path keeps both.");
        Path = target;
        Write();
    }

    private void Write()
    {
        // only the file it was opened from: "save as" leaves that one alone
        if (_opened is { } opened && _knownHash != null && File.Exists(Path) && HashFile(Path!) == _knownHash)
            History?.Add(Path!, opened.Restore(), File.GetLastWriteTimeUtc(Path!));
        _opened = null;
        ProjectSerializer.Save(Require(), Path!);
        _knownHash = HashFile(Path!);
        _unsaved = false;
        Conflict = false;
    }

    /// <summary>
    /// Runs an edit: all or nothing. The result is evaluated before it is written, so a project that breaks the evaluation
    /// never reaches the file. The state before the edit becomes an undo step.
    /// </summary>
    public (EvaluatedProject Evaluated, bool Saved) Commit(Action edit)
    {
        var before = ProjectSnapshot.Take(Require());
        var result = Run(edit, before);
        _undo.Push(before);
        return result;
    }

    private (EvaluatedProject Evaluated, bool Saved) Run(Action edit, ProjectSnapshot before)
    {
        EvaluatedProject evaluated;
        bool saved;
        var unsaved = _unsaved;
        try
        {
            edit();
            evaluated = ProjectEvaluator.Evaluate(Require());
            _unsaved = true;
            saved = AutoSave && Path != null && !Conflict;
            if (saved) Write();
        }
        catch
        {
            Project = before.Restore();
            _unsaved = unsaved;
            throw;
        }
        return (evaluated, saved);
    }

    /// <summary>Replaces the whole project as an ordinary, undoable edit.</summary>
    public (EvaluatedProject Evaluated, bool Saved) Replace(Project project) => Commit(() => Project = project);

    /// <summary>Goes back over the last edits; returns how many steps are left.</summary>
    public int Undo(int steps)
    {
        Require();
        if (steps < 1 || steps > _undo.Count)
            throw new EditException(_undo.Count == 0 ? "Nothing to undo in this session." : $"steps must be 1 to {_undo.Count}");
        Run(() => Project = _undo.Peek(steps).Restore(), ProjectSnapshot.Take(Project!));
        _undo.Drop(steps);
        return _undo.Count;
    }

    /// <summary>
    /// Takes over a file that was changed outside this session. Returns a note for the agent, or null when nothing changed.
    /// </summary>
    public string? Refresh()
    {
        if (Path == null || Conflict || !File.Exists(Path)) return null;
        string hash;
        try
        {
            hash = HashFile(Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // being written right now: the next call sees it
        }
        if (hash == _knownHash) return null;
        if (!_unsaved)
        {
            try
            {
                Open(Path);
                return "Note: the project file was changed outside this session (probably by the user in SewingCAD) and was reloaded before this call. Undo starts anew; re-read what you rely on.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Conflict = true;
                return $"Note: the project file was changed outside this session and cannot be read ({ex.Message}). Your version is kept in memory only; save_project with overwrite=true or another path writes it.";
            }
        }
        Conflict = true;
        return "Note: the project file was changed outside this session while you had unsaved edits. Nothing is written until you choose: open_project takes the file, save_project with overwrite=true keeps yours, another path keeps both.";
    }

    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
