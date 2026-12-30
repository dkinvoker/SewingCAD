using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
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
            var preview = Array.IndexOf(StartupArgs, "--preview-window");
            if (preview >= 0 && preview + 1 < StartupArgs.Length)
            {
                // developer aid: only the 3D view of a sample (checks the OpenGL path and its speed)
                var view = new Controls.GarmentView { Project = Core.IO.SampleLibrary.Load(StartupArgs[preview + 1]) };
                if (preview + 2 < StartupArgs.Length && double.TryParse(StartupArgs[preview + 2], System.Globalization.CultureInfo.InvariantCulture, out var angle))
                    view.Angle = angle;
                desktop.MainWindow = new Avalonia.Controls.Window { Width = 900, Height = 900, Content = view, Title = "SewingCAD 3D" };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var vm = new MainViewModel();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            CatchUnexpectedErrors(vm);
            // other threads: the process ends, but the work is kept
            AppDomain.CurrentDomain.UnhandledException += (_, _) => vm.TryWriteRecovery();
            var file = StartupArgs.FirstOrDefault(a => !a.StartsWith('-') && (File.Exists(a) || a.EndsWith(Core.Model.Project.FileExtension, StringComparison.OrdinalIgnoreCase)));
            if (file != null) vm.OpenFile(file);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>An error in an event handler or a command is reported and the app goes on. Returns how to stop that.</summary>
    public static Action CatchUnexpectedErrors(MainViewModel vm)
    {
        void Handle(object? sender, DispatcherUnhandledExceptionEventArgs e)
        {
            if (e.Exception is OutOfMemoryException)
            {
                vm.TryWriteRecovery();
                return;
            }
            e.Handled = true;
            _ = vm.ReportUnexpectedErrorAsync(e.Exception);
        }
        Dispatcher.UIThread.UnhandledException += Handle;
        return () => Dispatcher.UIThread.UnhandledException -= Handle;
    }
}
