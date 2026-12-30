using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>An earlier saved state of a project.</summary>
public sealed record SavedVersion(string File, DateTime SavedAt);

/// <summary>
/// The last saved states of each project, kept compressed in the app's data folder. A picture is stored once, however many
/// versions show it. Best effort: when it cannot be written, saving the project itself still works.
/// </summary>
public sealed class VersionHistory(string directory)
{
    public const int MaxVersions = 20;
    private const string Extension = ".swcad.gz", PictureMark = "sha:", TimeFormat = "yyyyMMdd-HHmmss-fff";

    public static string FolderFor(string? settingsPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath ?? AppSettings.DefaultPath))!, "history");

    /// <summary>The folder with the versions of the project saved at a path.</summary>
    private string Folder(string projectPath)
    {
        var full = Path.GetFullPath(projectPath);
        if (OperatingSystem.IsWindows()) full = full.ToUpperInvariant();
        return Path.Combine(directory, Hash(Encoding.UTF8.GetBytes(full))[..24]);
    }

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    /// <summary>The versions of a project, the newest first.</summary>
    public IReadOnlyList<SavedVersion> List(string projectPath)
    {
        try
        {
            return Files(Folder(projectPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<SavedVersion> Files(string folder)
    {
        var list = new List<SavedVersion>();
        if (!Directory.Exists(folder)) return list;
        foreach (var file in Directory.GetFiles(folder, "*" + Extension))
            if (DateTime.TryParseExact(Path.GetFileName(file)[..^Extension.Length], TimeFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
                list.Add(new SavedVersion(file, time));
        return [.. list.OrderByDescending(v => v.SavedAt)];
    }

    /// <summary>Stores a state unless it is the newest one already. False when it could not be written.</summary>
    public bool Add(string projectPath, Project project, DateTime? savedAt = null)
    {
        try
        {
            var folder = Folder(projectPath);
            using var held = SharedFile.Lock(Path.Combine(folder, "versions"));
            var stored = project.WithoutPictures();
            for (var i = 0; i < stored.Images.Count; i++) stored.Images[i].Data = StorePicture(folder, project.Images[i].Data);
            var json = ProjectSerializer.Serialize(stored);
            var versions = Files(folder);
            if (versions.Count > 0 && TryRead(versions[0].File) == json) return true;

            var time = (savedAt ?? DateTime.UtcNow).ToUniversalTime();
            // the clock may have been put back: the order of saving counts
            if (versions.Count > 0 && time <= versions[0].SavedAt) time = versions[0].SavedAt.AddMilliseconds(1);
            var file = Path.Combine(folder, time.ToString(TimeFormat, CultureInfo.InvariantCulture) + Extension);
            var temp = file + ".tmp";
            using (var gzip = new GZipStream(System.IO.File.Create(temp), CompressionLevel.Optimal)) gzip.Write(Encoding.UTF8.GetBytes(json));
            System.IO.File.Move(temp, file, overwrite: true);

            if (versions.Count < MaxVersions) return true;
            foreach (var old in versions.Skip(MaxVersions - 1)) System.IO.File.Delete(old.File);
            RemoveUnusedPictures(folder);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Reads a version; throws when it or one of its pictures is damaged.</summary>
    public Project Load(SavedVersion version)
    {
        var project = ProjectSerializer.Deserialize(Read(version.File));
        foreach (var image in project.Images.Where(i => i.Data.StartsWith(PictureMark, StringComparison.Ordinal)))
            image.Data = Convert.ToBase64String(System.IO.File.ReadAllBytes(PictureFile(Path.GetDirectoryName(version.File)!, image.Data[PictureMark.Length..])));
        return project;
    }

    private static string Read(string file)
    {
        using var reader = new StreamReader(new GZipStream(System.IO.File.OpenRead(file), CompressionMode.Decompress), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string? TryRead(string file)
    {
        try
        {
            return Read(file);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string PictureFile(string folder, string hash) => Path.Combine(folder, hash + ".img");

    /// <summary>Writes a picture as a file of its own and returns what stands for it in the version.</summary>
    private static string StorePicture(string folder, string data)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            return data;
        }
        if (bytes.Length == 0) return data;
        var hash = Hash(bytes);
        var file = PictureFile(folder, hash);
        if (!System.IO.File.Exists(file))
        {
            System.IO.File.WriteAllBytes(file + ".tmp", bytes);
            System.IO.File.Move(file + ".tmp", file, overwrite: true);
        }
        return PictureMark + hash;
    }

    private static void RemoveUnusedPictures(string folder)
    {
        var pictures = Directory.GetFiles(folder, "*.img");
        if (pictures.Length == 0) return;
        var used = new HashSet<string>();
        foreach (var version in Files(folder))
        {
            // unreadable for the moment: its pictures are not known, so none is deleted
            if (TryRead(version.File) is not { } json) return;
            foreach (var picture in pictures)
                if (json.Contains(PictureMark + Path.GetFileNameWithoutExtension(picture), StringComparison.Ordinal)) used.Add(picture);
        }
        foreach (var picture in pictures.Except(used)) System.IO.File.Delete(picture);
    }
}
