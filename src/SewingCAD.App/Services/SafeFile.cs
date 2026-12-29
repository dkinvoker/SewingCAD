namespace SewingCAD.App.Services;

/// <summary>Writes files so that a failure never leaves a damaged or missing one behind.</summary>
public static class SafeFile
{
    /// <summary>The file is open in another program (e.g. a PDF viewer) that does not let it be replaced.</summary>
    public sealed class LockedException(string path) : IOException(path);

    /// <summary>Lets <paramref name="write"/> create a temporary file next to <paramref name="path"/> and then replaces it.</summary>
    public static void Write(string path, Action<string> write)
    {
        // checked first: the export may take a while
        if (IsLocked(path)) throw new LockedException(path);
        var full = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(full)!, $"~{Guid.NewGuid().ToString("N")[..8]}{Path.GetExtension(full)}");
        try
        {
            write(temp);
            try
            {
                File.Move(temp, full, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && IsLocked(full, replacing: true))
            {
                throw new LockedException(path);
            }
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // nothing more can be done
            }
        }
    }

    /// <param name="replacing">After a failed replacement any other user of the file is the reason; before it only one that
    /// forbids writing (many PDF viewers do not mind).</param>
    public static bool IsLocked(string path, bool replacing = false)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, replacing ? FileShare.None : FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>A path in the temporary folder that no earlier printout uses; printouts older than a day are removed.</summary>
    public static string NewPrintPath(string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "SewingCAD");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir, "*.pdf"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // still open in a viewer
            }
        }
        for (var i = 1; ; i++)
        {
            var path = Path.Combine(dir, $"{name} {DateTime.Now:yyyy-MM-dd HH.mm.ss}{(i > 1 ? $" ({i})" : "")}.pdf");
            if (!File.Exists(path)) return path;
        }
    }
}
