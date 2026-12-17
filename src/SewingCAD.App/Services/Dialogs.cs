using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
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
        return file?.TryGetLocalPath();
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

    public async Task<string?> OpenImageAsync()
    {
        if (Top is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}

/// <summary>Opens files/URLs with the OS default handler.</summary>
public static class Shell
{
    public static void Open(string pathOrUrl)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pathOrUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // ignore: no handler available (e.g. headless tests)
        }
    }
}
