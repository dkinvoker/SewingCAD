using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SewingCAD.App.Services;

/// <summary>
/// Registers the .swcad extension for the current user (no admin rights needed) so double-clicking a project opens SewingCAD.
/// Other operating systems would plug in here (e.g. .desktop + MIME type on Linux, Info.plist on macOS).
/// </summary>
public static class FileAssociation
{
    private const string ProgId = "SewingCAD.Project";
    private const string Extension = ".swcad";

    /// <summary>The executable that should be used for the association: the Velopack stub if present (stable across updates).</summary>
    public static string LauncherPath
    {
        get
        {
            var exe = Environment.ProcessPath ?? "SewingCAD.exe";
            var dir = Path.GetDirectoryName(exe);
            if (dir != null && Path.GetFileName(dir).Equals("current", StringComparison.OrdinalIgnoreCase))
            {
                var stub = Path.Combine(Path.GetDirectoryName(dir)!, Path.GetFileName(exe));
                if (File.Exists(stub)) return stub;
            }
            return exe;
        }
    }

    public static bool Register(string? exePath = null)
    {
        if (!OperatingSystem.IsWindows()) return false;
        RegisterWindows(exePath ?? LauncherPath);
        return true;
    }

    public static bool Unregister()
    {
        if (!OperatingSystem.IsWindows()) return false;
        UnregisterWindows();
        return true;
    }

    public static bool IsRegistered()
    {
        if (!OperatingSystem.IsWindows()) return false;
        return IsRegisteredWindows();
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterWindows(string exe)
    {
        using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        using (var ext = classes.CreateSubKey(Extension))
        {
            ext.SetValue("", ProgId);
            ext.SetValue("Content Type", "application/x-sewingcad");
            using var open = ext.CreateSubKey("OpenWithProgids");
            open.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }
        using (var prog = classes.CreateSubKey(ProgId))
        {
            prog.SetValue("", "SewingCAD Project");
            using (var icon = prog.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{exe}\",0");
            using var cmd = prog.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{exe}\" \"%1\"");
        }
        NotifyShell();
    }

    [SupportedOSPlatform("windows")]
    private static void UnregisterWindows()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        if (classes == null) return;
        classes.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
        using (var ext = classes.OpenSubKey(Extension, writable: true))
        {
            if (ext?.GetValue("") as string == ProgId)
            {
                ext.Close();
                classes.DeleteSubKeyTree(Extension, throwOnMissingSubKey: false);
            }
        }
        NotifyShell();
    }

    [SupportedOSPlatform("windows")]
    private static bool IsRegisteredWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Extension);
        return key?.GetValue("") as string == ProgId;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static void NotifyShell()
    {
        try
        {
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
        }
        catch (Exception)
        {
            // best effort
        }
    }
}
