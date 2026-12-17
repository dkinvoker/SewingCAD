using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.Services;

/// <summary>A project that was not saved when SewingCAD last stopped (crash, power cut, killed process).</summary>
public sealed record RecoveredProject(string File, string Name, string? OriginalPath, DateTime SavedAt);

/// <summary>
/// Crash recovery: while a project has unsaved changes, a copy is written to the recovery folder every minute. The copy
/// is removed when the project is saved or deliberately closed, so whatever is left there at start-up was lost by
/// accident and is offered on the start page.
/// </summary>
public sealed class Recovery(string directory)
{
    public string Directory { get; } = directory;

    private string ProjectFile(string id) => Path.Combine(Directory, id + Project.FileExtension);
    private string InfoFile(string id) => Path.Combine(Directory, id + ".info");

    /// <summary>Writes the recovery copy of a project (best effort).</summary>
    public void Write(string id, Project project, string? originalPath)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            ProjectSerializer.Save(project, ProjectFile(id));
            File.WriteAllLines(InfoFile(id), [originalPath ?? "", project.Name]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // recovery is best effort
        }
    }

    public void Delete(string id)
    {
        TryDelete(ProjectFile(id));
        TryDelete(InfoFile(id));
    }

    public void Delete(RecoveredProject item)
    {
        TryDelete(item.File);
        TryDelete(Path.ChangeExtension(item.File, ".info"));
    }

    public List<RecoveredProject> List()
    {
        var result = new List<RecoveredProject>();
        if (!System.IO.Directory.Exists(Directory)) return result;
        foreach (var file in System.IO.Directory.GetFiles(Directory, "*" + Project.FileExtension))
        {
            try
            {
                var info = Path.ChangeExtension(file, ".info");
                var lines = File.Exists(info) ? File.ReadAllLines(info) : [];
                var original = lines.Length > 0 && lines[0].Length > 0 ? lines[0] : null;
                var name = lines.Length > 1 ? lines[1] : Path.GetFileNameWithoutExtension(file);
                result.Add(new RecoveredProject(file, name, original, File.GetLastWriteTime(file)));
            }
            catch (IOException)
            {
                // skip unreadable entries
            }
        }
        return result.OrderByDescending(r => r.SavedAt).ToList();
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
