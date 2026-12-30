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
[JsonSerializable(typeof(SewingProgress))]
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
            throw new InvalidDataException(Localization.CoreText.F("This project was created by a newer SewingCAD (format {0}). Please update the application.", project.FormatVersion));
        project.FormatVersion = Project.CurrentFormatVersion;
        ProjectNormalizer.Normalize(project);
        return project;
    }

    public static Project Load(string path)
    {
        var text = File.ReadAllText(path);
        // any other JSON file would open as an empty project, and saving would destroy it
        if (text.TrimStart().StartsWith('{') && !text.Contains("\"formatVersion\"", StringComparison.OrdinalIgnoreCase) && !text.Contains("\"pieces\"", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Localization.CoreText.T("This is not a SewingCAD project"));
        return Deserialize(text);
    }

    /// <summary>The id of the project in a file; null when it has none or cannot be read.</summary>
    public static string? ReadId(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var json = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                && id.GetString() is { Length: > 0 } text ? text : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Saves atomically (write to temp file then replace).</summary>
    public static void Save(Project project, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // a name of its own: two running copies must not write into the same temporary file
        var tmp = $"{path}.{Guid.NewGuid().ToString("N")[..8]}.tmp";
        try
        {
            File.WriteAllText(tmp, Serialize(project));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>Deep copy via JSON round-trip; only the data of the pictures, which never changes, is shared.</summary>
    public static Project Clone(Project project) => ProjectSnapshot.Take(project).Restore();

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

    private const int MaxRecent = 15;

    /// <summary>The settings as last read or written: what differs from it was changed by this running copy.</summary>
    private AppSettings? _base;

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        // a damaged or missing file: the one before the last save, else start fresh
        var settings = Read(path) ?? Read(path + ".bak") ?? new AppSettings();
        settings._base = settings.Copy();
        return settings;
    }

    private static AppSettings? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var settings = JsonSerializer.Deserialize(File.ReadAllText(path), SewingJsonContext.Default.AppSettings);
            if (settings != null) settings.RecentProjects ??= [];
            return settings;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private AppSettings Copy() =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(this, SewingJsonContext.Default.AppSettings), SewingJsonContext.Default.AppSettings)!;

    /// <summary>Saves together with what other running copies have saved meanwhile.</summary>
    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        using var held = SharedFile.Lock(path);
        if (Read(path) is { } theirs) Merge(theirs);
        SharedFile.Write(path, JsonSerializer.Serialize(this, SewingJsonContext.Default.AppSettings));
        _base = Copy();
    }

    private void Merge(AppSettings theirs)
    {
        var had = _base ?? new AppSettings();
        if (Language == had.Language) Language = theirs.Language;
        if (Theme == had.Theme) Theme = theirs.Theme;
        if (CheckForUpdates == had.CheckForUpdates) CheckForUpdates = theirs.CheckForUpdates;
        if (FileAssociationRegistered == had.FileAssociationRegistered) FileAssociationRegistered = theirs.FileAssociationRegistered;
        if (ShowCanvasHint == had.ShowCanvasHint) ShowCanvasHint = theirs.ShowCanvasHint;

        static RecentProject? Find(List<RecentProject> list, string path) =>
            list.FirstOrDefault(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase));
        var merged = new List<RecentProject>();
        foreach (var mine in RecentProjects)
        {
            var other = Find(theirs.RecentProjects, mine.Path);
            if (other != null) merged.Add(other.OpenedAt > mine.OpenedAt ? other : mine);
            // not in the file: opened here since, unless the other copy took it off the list
            else if (Find(had.RecentProjects, mine.Path) is not { } before || mine.OpenedAt > before.OpenedAt) merged.Add(mine);
        }
        foreach (var other in theirs.RecentProjects)
            if (Find(RecentProjects, other.Path) == null
                && (Find(had.RecentProjects, other.Path) is not { } before || other.OpenedAt > before.OpenedAt)) merged.Add(other);
        RecentProjects = merged.OrderByDescending(r => r.OpenedAt).Take(MaxRecent).ToList();
    }

    public void AddRecent(string path, string name, int max = MaxRecent)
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
