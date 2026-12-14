using Avalonia;
using SewingCAD.App.Services;
using Velopack;

namespace SewingCAD.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Velopack install/update/uninstall hooks (no-op when running portable / from the IDE)
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => FileAssociation.Register())
            .OnAfterUpdateFastCallback(_ => FileAssociation.Register())
            .OnBeforeUninstallFastCallback(_ => FileAssociation.Unregister())
            .Run();

        if (args.Contains("--mcp"))
            return Mcp.McpHost.RunAsync(args).GetAwaiter().GetResult();
        if (args.Contains("--register"))
            return FileAssociation.Register() ? 0 : 1;
        if (args.Contains("--unregister"))
            return FileAssociation.Unregister() ? 0 : 1;

        App.StartupArgs = args;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
