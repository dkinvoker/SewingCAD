using System.Text.Json;

namespace SewingCAD.Core.IO;

/// <summary>How far somebody has got with sewing one project: the ticked steps and the time spent.</summary>
public sealed class ProjectProgress
{
    /// <summary>Keys of the finished steps (their titles; a repeated title gets "#2", "#3"…).</summary>
    public List<string> Done { get; set; } = [];
    /// <summary>Time spent in the step-by-step view.</summary>
    public double Minutes { get; set; }
}

/// <summary>
/// Sewing progress of the projects. It is personal, so it lives in the app's settings folder and never in the
/// .swcad file (ticking a step is not a change of the pattern).
/// </summary>
public sealed class SewingProgress
{
    public Dictionary<string, ProjectProgress> Projects { get; set; } = [];

    /// <summary>The backup is only for a file that is missing or damaged: a project that is not in a good file has no progress (any more).</summary>
    public static ProjectProgress? Load(string path, string key) => (Read(path) ?? Read(path + ".bak"))?.Projects.GetValueOrDefault(key);

    /// <summary>The key of a project that has neither a file nor a sample behind it yet, by the id of its recovery copy.</summary>
    public static string UnsavedKey(string recoveryId) => "new:" + recoveryId;

    /// <summary>Stores one project's progress and keeps what other running copies have stored for the others.</summary>
    public static void Save(string path, string key, ProjectProgress progress)
    {
        using var held = SharedFile.Lock(path);
        var all = Read(path) ?? Read(path + ".bak") ?? new SewingProgress();
        if (progress.Done.Count == 0 && progress.Minutes <= 0) all.Projects.Remove(key);
        else all.Projects[key] = progress;
        SharedFile.Write(path, JsonSerializer.Serialize(all, SewingJsonContext.Default.SewingProgress));
    }

    private static SewingProgress? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var all = JsonSerializer.Deserialize(File.ReadAllText(path), SewingJsonContext.Default.SewingProgress);
            if (all == null) return null;
            all.Projects ??= [];
            foreach (var p in all.Projects.Values) p.Done ??= [];
            return all;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
