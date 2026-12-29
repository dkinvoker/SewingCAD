namespace SewingCAD.Core.IO;

/// <summary>Files of the user that several running copies of SewingCAD read and write.</summary>
public static class SharedFile
{
    /// <summary>
    /// Holds off other copies while <paramref name="path"/> is read, merged and written again. After a few seconds of
    /// waiting an <see cref="IOException"/> is thrown.
    /// </summary>
    public static IDisposable Lock(string path)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(full + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 100)
            {
                Thread.Sleep(30);
            }
        }
    }

    /// <summary>
    /// Writes through a temporary file of its own, so that a failure or a second writer never leaves half a file; the
    /// previous content is kept as <paramref name="path"/>.bak.
    /// </summary>
    public static void Write(string path, string text)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = $"{full}.{Guid.NewGuid().ToString("N")[..8]}.tmp";
        try
        {
            File.WriteAllText(temp, text);
            if (File.Exists(full))
            {
                try
                {
                    File.Replace(temp, full, full + ".bak");
                    return;
                }
                catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
                {
                    // e.g. a file system without replacing: move over it below
                }
            }
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
