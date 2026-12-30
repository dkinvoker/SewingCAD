using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.Services;

/// <summary>A project that was not saved when SewingCAD last stopped (crash, power cut, killed process).</summary>
public sealed record RecoveredProject(string File, string Name, string? OriginalPath, DateTime SavedAt);

/// <summary>
/// Crash recovery: while a project has unsaved changes, a copy is written to the recovery folder every minute. The copy
/// is removed when the project is saved or deliberately closed, so whatever is left there at start-up was lost by
/// accident and is offered on the start page. A running copy of the app keeps a lock file open for every copy it writes,
/// so that another running copy does not offer work that is not lost.
/// </summary>
public sealed class Recovery(string directory)
{
    public string Directory { get; } = directory;

    private readonly Dictionary<string, FileStream> _held = [];

    private string LockFile(string id) => Path.Combine(Directory, id + ".lock");

    private void Hold(string id)
    {
        if (!_held.ContainsKey(id)) _held[id] = new FileStream(LockFile(id), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void Release(string id)
    {
        if (_held.Remove(id, out var stream)) stream.Dispose();
    }

    /// <summary>Lets go of all locks, as the end of the process does.</summary>
    public void ReleaseAll()
    {
        foreach (var id in _held.Keys.ToList()) Release(id);
    }

    /// <summary>Another running copy is working on this entry.</summary>
    private bool InUseElsewhere(string id)
    {
        if (_held.ContainsKey(id) || !File.Exists(LockFile(id))) return false;
        try
        {
            using var _ = new FileStream(LockFile(id), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private string ProjectFile(string id) => Path.Combine(Directory, id + Project.FileExtension);
    private string InfoFile(string id) => Path.Combine(Directory, id + ".info");

    /// <summary>Writes the recovery copy of a project; false when that is not possible.</summary>
    public bool Write(string id, Project project, string? originalPath)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            Hold(id);
            ProjectSerializer.Save(project, ProjectFile(id));
            File.WriteAllLines(InfoFile(id), [originalPath ?? "", project.Name]);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Delete(string id)
    {
        TryDelete(ProjectFile(id));
        TryDelete(InfoFile(id));
        Release(id);
        TryDelete(LockFile(id));
    }

    public void Delete(RecoveredProject item)
    {
        Delete(Path.GetFileNameWithoutExtension(item.File));
    }

    public List<RecoveredProject> List()
    {
        var result = new List<RecoveredProject>();
        foreach (var file in Files())
        {
            if (InUseElsewhere(Path.GetFileNameWithoutExtension(file))) continue;
            try
            {
                var info = Path.ChangeExtension(file, ".info");
                var lines = File.Exists(info) ? File.ReadAllLines(info) : [];
                var original = lines.Length > 0 && lines[0].Length > 0 ? lines[0] : null;
                var name = lines.Length > 1 ? lines[1] : Path.GetFileNameWithoutExtension(file);
                result.Add(new RecoveredProject(file, name, original, File.GetLastWriteTime(file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // skip unreadable entries
            }
        }
        return result.OrderByDescending(r => r.SavedAt).ToList();
    }

    private string[] Files()
    {
        try
        {
            return System.IO.Directory.Exists(Directory) ? System.IO.Directory.GetFiles(Directory, "*" + Project.FileExtension) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return []; // the app must start all the same
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignore
        }
    }
}
