using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SewingCAD.App.Services;

[assembly: AvaloniaTestApplication(typeof(SewingCAD.UI.Tests.TestAppBuilder))]

namespace SewingCAD.UI.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<SewingCAD.App.App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Dialogs stub returning predefined paths.</summary>
public sealed class FakeDialogs : IDialogs
{
    public string? NextOpen { get; set; }
    public string? NextSave { get; set; }
    public Task<string?> OpenProjectAsync() => Task.FromResult(NextOpen);
    public Task<string?> SaveFileAsync(string title, string suggestedName, string extension, string filterName) => Task.FromResult(NextSave);
    public Task<string?> OpenImageAsync() => Task.FromResult<string?>(null);
    /// <summary>Files handed to other programs and folders shown.</summary>
    public List<string> Opened { get; } = [];
    public bool HasViewer { get; set; } = true;
    public string Clipboard { get; private set; } = "";
    public Task<bool> CopyTextAsync(string text)
    {
        Clipboard = text;
        return Task.FromResult(true);
    }
    public List<string> Errors { get; } = [];
    public bool OpenExternally(string path)
    {
        Opened.Add(path);
        return HasViewer;
    }
    public bool ShowInFolder(string path)
    {
        Opened.Add("folder of " + path);
        return true;
    }
    public Task ShowErrorAsync(string message, string details)
    {
        Errors.Add(message);
        return Task.CompletedTask;
    }
    /// <summary>Answer to "save changes?": true save, false don't save (default), null cancel.</summary>
    public bool? NextAskSave { get; set; } = false;
    public int AskSaveCount { get; private set; }
    public Task<bool?> AskSaveChangesAsync(string documentName)
    {
        AskSaveCount++;
        return Task.FromResult(NextAskSave);
    }
}

public static class Screenshots
{
    /// <summary>Saves a PNG of the window when SEWINGCAD_SCREENSHOTS is set (used to build the user guide).</summary>
    public static void Save(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SEWINGCAD_SCREENSHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
    }

    /// <summary>A folder of its own per test: settings, people and recovery copies live next to each other.</summary>
    public static string TempSettings() => Path.Combine(Path.GetTempPath(), "sewingcad-tests", Guid.NewGuid().ToString("N"), "settings.json");
}
