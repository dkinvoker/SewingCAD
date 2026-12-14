using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SewingCAD.App.Controls;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;

namespace SewingCAD.UI.Tests;

/// <summary>
/// Produces the screenshots used in docs/ (only when SEWINGCAD_SCREENSHOTS is set):
/// SEWINGCAD_SCREENSHOTS=docs/images ./tests/SewingCAD.UI.Tests/bin/Debug/net10.0/SewingCAD.UI.Tests
/// </summary>
public class ManualScreenshots
{
    private static bool Enabled => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SEWINGCAD_SCREENSHOTS"));

    private static void Pump()
    {
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void CaptureManualScreens()
    {
        if (!Enabled) return;
        GarmentView.Synchronous = true;
        try
        {
            foreach (var lang in new[] { "pl", "en" })
            {
                var vm = new MainViewModel(new FakeDialogs(), Screenshots.TempSettings()) { Language = lang };
                var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
                window.Show();
                Pump();
                Screenshots.Save(window, $"{lang}-start");

                vm.OpenSample("mens-shirt");
                Pump();
                var editor = vm.Editor!;
                editor.SelectedPiece = editor.Pieces.First(p => p.Model.Id == "front");
                Pump();
                Screenshots.Save(window, $"{lang}-pattern");

                editor.SelectedTabIndex = 1;
                editor.PreviewAngle = 25;
                Pump();
                Screenshots.Save(window, $"{lang}-3d");

                editor.SelectedTabIndex = 2;
                editor.SelectedStep = editor.Steps[3];
                Pump();
                Screenshots.Save(window, $"{lang}-instructions");

                editor.SelectedTabIndex = 0;
                editor.SideTabIndex = 1;
                Pump();
                Screenshots.Save(window, $"{lang}-measurements");

                editor.SideTabIndex = 2;
                Pump();
                Screenshots.Save(window, $"{lang}-materials");

                vm.OpenSample("kids-rocket-tee");
                Pump();
                vm.Editor!.SelectedTabIndex = 1;
                Pump();
                Screenshots.Save(window, $"{lang}-embroidery-3d");

                vm.OpenSample("mens-jeans");
                Pump();
                vm.Editor!.SelectedTabIndex = 1;
                vm.Editor!.PreviewAngle = 200;
                Pump();
                Screenshots.Save(window, $"{lang}-jeans-3d");
                vm.Editor!.IsDirty = false;
                window.Close();
            }
        }
        finally { GarmentView.Synchronous = false; }
    }
}
