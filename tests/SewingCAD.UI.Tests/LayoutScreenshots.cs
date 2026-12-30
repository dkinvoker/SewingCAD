using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SewingCAD.App.Controls;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;

namespace SewingCAD.UI.Tests;

/// <summary>Captures every editor panel at small window sizes (only when SEWINGCAD_LAYOUT_SHOTS is set) to spot clipped controls.</summary>
public class LayoutScreenshots
{
    [AvaloniaFact]
    public void CaptureLayouts()
    {
        var dir = Environment.GetEnvironmentVariable("SEWINGCAD_LAYOUT_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        GarmentView.Synchronous = true;
        try
        {
            foreach (var (w, h) in new[] { (1000, 640), (1280, 720), (1440, 900), (1920, 1080) })
            {
                var vm = new MainViewModel(new FakeDialogs(), Screenshots.TempSettings()) { Language = Environment.GetEnvironmentVariable("SEWINGCAD_LAYOUT_LANG") ?? "pl" };
                // SEWINGCAD_LAYOUT_THEME=Dark captures the dark theme
                vm.Theme = Environment.GetEnvironmentVariable("SEWINGCAD_LAYOUT_THEME") ?? "Light";
                var window = new MainWindow { DataContext = vm, Width = w, Height = h };
                window.Show();
                void Pump() { for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs(); }
                void Shot(string name)
                {
                    Pump();
                    using var frame = window.CaptureRenderedFrame();
                    frame?.Save(Path.Combine(dir, $"{w}-{name}.png"));
                }
                Pump();
                Shot("start");
                vm.Start.ShowSettings = true;
                Shot("start-settings");
                vm.Start.ShowSettings = false;
                var recent = Path.Combine(Path.GetTempPath(), "moja-koszula-" + Guid.NewGuid().ToString("N")[..6] + ".swcad");
                SewingCAD.Core.IO.ProjectSerializer.Save(SewingCAD.Core.IO.SampleLibrary.Load("mens-shirt"), recent);
                vm.Settings.AddRecent(recent, "Koszula dla Tomka");
                vm.Start.Refresh();
                Shot("start-recent");
                File.Delete(recent);
                vm.Settings.RecentProjects.Clear();
                vm.ShowPeople();
                vm.PeoplePage!.AddCommand.Execute(null);
                vm.PeoplePage!.Fields.Single(f => f.Key == "waist").Text = "960";
                vm.PeoplePage!.Fields.Single(f => f.Key == "waist").Validate();
                vm.PeoplePage!.CurrentField = vm.PeoplePage!.Fields.Single(f => f.Key == "waist");
                Shot("people");
                vm.PeoplePage!.Fields.Single(f => f.Key == "waist").Text = "68";
                vm.PeoplePage!.CurrentField = vm.PeoplePage!.Fields.Single(f => f.Key == "backLength");
                vm.PeoplePage!.IsMale = true;
                Shot("people-back");
                vm.PeoplePage!.CloseCommand.Execute(null);
                vm.ToggleShortcuts();
                Shot("shortcuts");
                vm.ToggleShortcuts();
                vm.OpenSample("mens-shirt");
                var ed = vm.Editor!;
                ed.SelectedPiece = ed.Pieces.First();
                for (var i = 0; i < 5; i++) { ed.SideTabIndex = i; Shot($"side{i}"); }
                ed.SideTabIndex = 0;
                ed.SelectedPiece = ed.Pieces.Single(p => p.Model.Id == "front");
                ed.SelectedEdgeIndex = 1;
                Shot("edge");
                var add = UiTests.Find<Avalonia.Controls.Button>(window, "AddPartButton").Flyout!;
                add.ShowAt(UiTests.Find<Avalonia.Controls.Button>(window, "AddPartButton"));
                Shot("add-menu");
                add.Hide();
                ed.SelectedEdgeIndex = -1;
                ed.ShowPrint();
                ed.PrintPage!.Pieces[1].IsChosen = false;
                while (!ed.PrintPage!.Counting.IsCompleted) Pump();
                Shot("print");
                ed.PrintPage!.Close();
                ed.HasDiskConflict = true;
                Shot("conflict");
                ed.HasDiskConflict = false;
                ed.SelectedTabIndex = 1;
                Shot("preview");
                ed.SelectedTabIndex = 2;
                Shot("instructions");
                ed.StartSewing();
                ed.SelectedStep = ed.Steps[2];
                Shot("sewing");
                ed.ShowSewOverview = true;
                Shot("sewing-overview");
                ed.StopSewing();
                ed.EditInstructions = true;
                ed.SelectedStep = ed.Steps[2];
                if (ed.SelectedStep.Model.Figures.Count == 0)
                {
                    ed.AddAutoFiguresCommand.Execute(null);
                    ed.AddSectionFigureCommand.Execute("seam-flat-felled");
                    ed.AddMachineFigureCommand.Execute(null);
                }
                Shot("instructions-figures");
                ed.SelectedTabIndex = 3;
                Shot("description");
                ed.IsDirty = false;
                vm.OpenSample("womens-wide-trousers");
                vm.Editor!.SideTabIndex = 1;
                vm.Editor!.SelectedPiece = vm.Editor.Pieces.Single(p => p.Model.Id == "front");
                Shot("trousers");
                vm.Editor!.StartAddPartCommand.Execute(vm.Editor.AddParts.Single(p => p.Id == "Waistband"));
                Shot("add-waistband");
                vm.OpenSample("tote-bag");
                vm.Editor!.SelectedTabIndex = 1;
                Shot("object-preview");
                vm.Editor.SelectedTabIndex = 3;
                Shot("object-description");
                vm.NewProject();
                var ne = vm.Editor!;
                Shot("pattern-empty");
                ne.AddBlockCommand.Execute("bodice-front");
                ne.AddBlockCommand.Execute("sleeve");
                ne.SelectedPiece = ne.Pieces.First();
                ne.SelectedEdgeIndex = ne.CurrentPiece!.Outline.FindIndex(x => x.From == "AP");
                ne.CurveSelectedEdgeCommand.Execute(null);
                ne.Tool = SewingCAD.App.ViewModels.EditorTool.Pen;
                Shot("pattern-blocks");
                ne.IsDirty = false;
                window.Close();
                vm.Theme = "Light";
            }
        }
        finally { GarmentView.Synchronous = false; }
    }
}
