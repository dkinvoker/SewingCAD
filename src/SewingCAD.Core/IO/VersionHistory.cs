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
/// versions show it. They are filed under the id of the project, so they stay with it when the file is renamed or moved; a
/// copy ("save as", or made in the file manager) starts with those of the original and goes its own way from there.
/// Best effort: when it cannot be written, saving the project itself still works.
/// </summary>
public sealed class VersionHistory(string directory)
{
    public const int MaxVersions = 20;
    private const string Extension = ".swcad.gz", PictureMark = "sha:", TimeFormat = "yyyyMMdd-HHmmss-fff";

    public static string FolderFor(string? settingsPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath ?? AppSettings.DefaultPath))!, "history");

    /// <summary>In the folder of a project: its id and the file it was last saved to.</summary>
    private const string PlaceFile = "project.txt";

    private static string Normal(string projectPath)
    {
        var full = Path.GetFullPath(projectPath);
        return OperatingSystem.IsWindows() ? full.ToUpperInvariant() : full;
    }

    private string Named(string key) => Path.Combine(directory, Hash(Encoding.UTF8.GetBytes(key))[..24]);

    private string FolderOfId(string id) => Named("id:" + id);

    /// <summary>Where the versions of a file were kept before projects had ids.</summary>
    private string FolderOfPath(string projectPath) => Named(Normal(projectPath));

    /// <summary>The folder with the versions of a project; null when it has none.</summary>
    private string? Find(string projectPath, string? id)
    {
        if (id != null && FolderOfId(id) is var own && Directory.Exists(own)) return own;
        if (FolderOfPath(projectPath) is var old && Directory.Exists(old)) return old;
        // a file that lost its id (saved by an older SewingCAD) is known by its place
        return id != null || !Directory.Exists(directory) ? null
            : Directory.GetDirectories(directory).FirstOrDefault(d => Place(d) is { } p && Normal(p.Path) == Normal(projectPath));
    }

    private static (string Id, string Path)? Place(string folder)
    {
        var file = Path.Combine(folder, PlaceFile);
        return System.IO.File.Exists(file) && System.IO.File.ReadAllLines(file) is [{ Length: > 0 } id, { Length: > 0 } path, ..] ? (id, path) : null;
    }

    /// <summary>
    /// The id under which a project is about to be saved at a path, with its earlier versions in place: its own, or a new one
    /// for its first save and for a copy of a project whose file is still there. <paramref name="openedFrom"/> is the file it
    /// was opened from.
    /// </summary>
    public string Claim(string projectPath, string? id, string? openedFrom = null)
    {
        try
        {
            string? from = null;
            if (id == null && openedFrom != null && Normal(openedFrom) != Normal(projectPath)) from = Find(openedFrom, ProjectSerializer.ReadId(openedFrom));
            else
            {
                // meanwhile somebody else may have given the file its id
                id ??= ProjectSerializer.ReadId(projectPath);
                from = Find(projectPath, id);
                id ??= from == null ? null : Place(from)?.Id;
            }
            // the original is still there, where it was last saved or opened: this is a copy of it
            bool StillAt(string? path) => path != null && Normal(path) != Normal(projectPath) && ProjectSerializer.ReadId(path) == id;
            if (id != null && from != null && (StillAt(Place(from)?.Path) || StillAt(openedFrom))) id = null;
            id ??= Guid.NewGuid().ToString("N");
            var folder = FolderOfId(id);
            if (from != null && from != folder)
            {
                Copy(from, folder);
                if (from == FolderOfPath(projectPath)) Directory.Delete(from, true);
            }
            Directory.CreateDirectory(folder);
            if (Place(folder) is not { } known || known.Path != Path.GetFullPath(projectPath))
                System.IO.File.WriteAllLines(Path.Combine(folder, PlaceFile), [id, Path.GetFullPath(projectPath)]);
            return id;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return id ?? Guid.NewGuid().ToString("N"); // adding the version fails as well and is reported
        }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        // the pictures first: a version without its pictures cannot be read
        foreach (var file in Directory.GetFiles(from, "*.img").Concat(Directory.GetFiles(from, "*" + Extension)))
            System.IO.File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
    }

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    /// <summary>The versions of a project, the newest first.</summary>
    public IReadOnlyList<SavedVersion> List(string projectPath, string? id = null)
    {
        try
        {
            return Find(projectPath, id) is { } folder ? Files(folder) : [];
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
    /// <param name="id">What <see cref="Claim"/> gave.</param>
    public bool Add(string projectPath, Project project, DateTime? savedAt = null, string? id = null)
    {
        try
        {
            var folder = id != null ? FolderOfId(id) : Find(projectPath, null) ?? FolderOfPath(projectPath);
            using var held = SharedFile.Lock(Path.Combine(folder, "versions"));
            var stored = project.WithoutPictures();
            for (var i = 0; i < stored.Images.Count; i++) stored.Images[i].Data = StorePicture(folder, project.Images[i].Data);
            var json = ProjectSerializer.Serialize(stored);
            var versions = Files(folder);
            if (versions.Count > 0 && TryRead(versions[0].File) == json) return true;

            var time = (savedAt ?? DateTime.UtcNow).ToUniversalTime();
            // file names hold milliseconds: two saves within one must not share a name
            time = new DateTime(time.Ticks - time.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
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
