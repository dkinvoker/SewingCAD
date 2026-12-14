using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;

namespace SewingCAD.App;

public partial class App : Application
{
    /// <summary>Command line arguments passed to the desktop app (e.g. a project file to open).</summary>
    public static string[] StartupArgs { get; set; } = [];

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            var file = StartupArgs.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a));
            if (file != null) vm.OpenFile(file);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
