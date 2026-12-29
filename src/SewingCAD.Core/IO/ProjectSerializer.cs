using System.Text.Json;
using System.Text.Json.Serialization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(Project))]
[JsonSerializable(typeof(Piece))]
[JsonSerializable(typeof(Material))]
[JsonSerializable(typeof(Accessory))]
[JsonSerializable(typeof(Embroidery))]
[JsonSerializable(typeof(Seam))]
[JsonSerializable(typeof(InstructionStep))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(PeopleLibrary))]
[JsonSerializable(typeof(string))]
public partial class SewingJsonContext : JsonSerializerContext;

/// <summary>Reads and writes .swcad project files (UTF-8 JSON).</summary>
public static class ProjectSerializer
{
    public static string Serialize(Project project) => JsonSerializer.Serialize(project, SewingJsonContext.Default.Project);

    public static Project Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize(json, SewingJsonContext.Default.Project)
                      ?? throw new InvalidDataException(Localization.CoreText.T("Empty project file"));
        if (project.FormatVersion > Project.CurrentFormatVersion)
            throw new InvalidDataException(
                $"This project was created by a newer SewingCAD (format {project.FormatVersion}). Please update the application.");
        project.FormatVersion = Project.CurrentFormatVersion;
        ProjectNormalizer.Normalize(project);
        return project;
    }

    public static Project Load(string path) => Deserialize(File.ReadAllText(path));

    /// <summary>Saves atomically (write to temp file then replace).</summary>
    public static void Save(Project project, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(project));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Deep copy via JSON round-trip.</summary>
    public static Project Clone(Project project) => Deserialize(Serialize(project));

    public static T CloneObject<T>(T value) where T : class
    {
        var info = (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)SewingJsonContext.Default.GetTypeInfo(typeof(T))!;
        return JsonSerializer.Deserialize(JsonSerializer.Serialize(value, info), info)!;
    }
}

/// <summary>Per-user application settings (recent files, language).</summary>
public sealed class AppSettings
{
    public string Language { get; set; } = "";
    public List<RecentProject> RecentProjects { get; set; } = [];
    /// <summary>"System" (follow the OS), "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";
    public bool CheckForUpdates { get; set; } = true;
    public bool FileAssociationRegistered { get; set; }
    /// <summary>The one-line tool hint under the drawing; the "?" button turns it off and on.</summary>
    public bool ShowCanvasHint { get; set; } = true;

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SewingCAD");

    public static string DefaultPath => Path.Combine(DefaultDirectory, "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize(File.ReadAllText(path), SewingJsonContext.Default.AppSettings) ?? new AppSettings();
        }
        catch (Exception)
        {
            // corrupted settings: start fresh
        }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, SewingJsonContext.Default.AppSettings));
    }

    public void AddRecent(string path, string name, int max = 15)
    {
        var full = Path.GetFullPath(path);
        RecentProjects.RemoveAll(r => string.Equals(r.Path, full, StringComparison.OrdinalIgnoreCase));
        RecentProjects.Insert(0, new RecentProject { Path = full, Name = name, OpenedAt = DateTime.UtcNow });
        if (RecentProjects.Count > max) RecentProjects.RemoveRange(max, RecentProjects.Count - max);
    }
}

public sealed class RecentProject
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime OpenedAt { get; set; }
}
