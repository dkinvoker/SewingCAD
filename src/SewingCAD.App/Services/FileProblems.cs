using SewingCAD.App.Localization;

namespace SewingCAD.App.Services;

/// <summary>What went wrong with a file, in words that say what to do.</summary>
public static class FileProblems
{
    /// <summary>Why a file could not be read; stands after "Cannot open …:".</summary>
    public static string Reading(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => Loc.T("ReadGone"),
        UnauthorizedAccessException => Loc.T("ReadDenied"),
        // written by SewingCAD itself
        InvalidDataException => ex.Message,
        IOException when InUse(ex) => Loc.T("ReadInUse"),
        IOException => ex.Message,
        _ => Loc.T("ReadDamaged"),
    };

    /// <summary>"Cannot open coat.swcad: …"</summary>
    public static string Opening(string path, Exception ex) => Loc.Instance.Format("ErrorOpening", Path.GetFileName(path), Reading(ex));

    /// <summary>Why a file could not be written.</summary>
    public static string Writing(string path, Exception ex) => ex switch
    {
        SafeFile.LockedException => Loc.Instance.Format("FileLocked", Path.GetFileName(path)),
        UnauthorizedAccessException when IsReadOnly(path) => Loc.Instance.Format("FileReadOnly", Path.GetFileName(path)),
        UnauthorizedAccessException => Loc.Instance.Format("FileNoAccess", path),
        DirectoryNotFoundException or DriveNotFoundException => Loc.Instance.Format("FolderGone", Path.GetDirectoryName(path)),
        IOException when IsDiskFull(ex) => Loc.Instance.Format("DiskFull", Path.GetFileName(path)),
        _ => Loc.Instance.Format("FileNotWritten", Path.GetFileName(path), ex.Message),
    };

    private static bool IsReadOnly(string path) => File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly);

    // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION; EAGAIN
    private static bool InUse(Exception ex) => OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) is 32 or 33 : ex.HResult == 11;

    // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL; ENOSPC
    private static bool IsDiskFull(Exception ex) => OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) is 39 or 112 : ex.HResult == 28;
}
