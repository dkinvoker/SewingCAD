using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace SewingCAD.App.Services;

/// <summary>File dialogs abstraction so view models can be tested without UI.</summary>
public interface IDialogs
{
    Task<string?> OpenProjectAsync();
    Task<string?> SaveFileAsync(string title, string suggestedName, string extension, string filterName);
    Task<string?> OpenImageAsync();
    /// <summary>"Save changes to …?": true = save, false = don't save, null = cancel.</summary>
    Task<bool?> AskSaveChangesAsync(string documentName);
    /// <summary>Opens a file in its default program; false when there is none.</summary>
    bool OpenExternally(string path) => Shell.Open(path);
    /// <summary>Shows a file in the file manager; false when that is not possible.</summary>
    bool ShowInFolder(string path) => Shell.ShowInFolder(path);
    /// <summary>Puts text on the clipboard; false when that is not possible.</summary>
    Task<bool> CopyTextAsync(string text) => Task.FromResult(false);
    /// <summary>Tells the user about an unexpected error.</summary>
    Task ShowErrorAsync(string message, string details) => Task.CompletedTask;
}

public sealed class AvaloniaDialogs : IDialogs
{
    private static TopLevel? Top =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;

    public async Task<string?> OpenProjectAsync()
    {
        if (Top is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("SewingCAD") { Patterns = ["*.swcad"] }],
        });
        return await LocalPath(files.FirstOrDefault());
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName, string extension, string filterName)
    {
        if (Top is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(filterName) { Patterns = ["*" + extension] }],
        });
        return await LocalPath(file);
    }

    /// <summary>A phone or a cloud without a folder on this computer gives files that have no path: said, not taken for "cancel".</summary>
    private async Task<string?> LocalPath(IStorageItem? file)
    {
        if (file == null) return null;
        var path = file.TryGetLocalPath();
        if (path == null) await ShowErrorAsync(Localization.Loc.T("NoLocalPath"), file.Path.ToString());
        return path;
    }

    public async Task<bool?> AskSaveChangesAsync(string documentName)
    {
        if (Top is not Window window) return false;
        return await Views.ConfirmDialog.AskSaveAsync(window, documentName) switch
        {
            Views.ConfirmResult.Save => true,
            Views.ConfirmResult.Discard => false,
            _ => null,
        };
    }

    public async Task<bool> CopyTextAsync(string text)
    {
        if (Top?.Clipboard is not { } clipboard) return false;
        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    public async Task ShowErrorAsync(string message, string details)
    {
        if (Top is Window { IsVisible: true } window) await Views.ConfirmDialog.ShowErrorAsync(window, message, details);
    }

    public async Task<string?> OpenImageAsync()
    {
        if (Top is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });
        return await LocalPath(files.FirstOrDefault());
    }
}

/// <summary>Opens files/URLs with the OS default handler.</summary>
public static class Shell
{
    /// <summary>False when no program is registered for it.</summary>
    public static bool Open(string pathOrUrl) => Start(new System.Diagnostics.ProcessStartInfo(pathOrUrl) { UseShellExecute = true });

    /// <summary>Opens the folder of a file, with the file selected where the system can do that.</summary>
    public static bool ShowInFolder(string path) =>
        OperatingSystem.IsWindows() && File.Exists(path)
            ? Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{Path.GetFullPath(path)}\""))
            : Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder && Open(folder);

    private static bool Start(System.Diagnostics.ProcessStartInfo info)
    {
        try
        {
            using var _ = System.Diagnostics.Process.Start(info);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
