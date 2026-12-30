using System.Diagnostics;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>Selecting a piece and undo must not build the whole piece panel again.</summary>
public class EditorSpeedTests
{
    /// <summary>Writes the times to the file named by SEWINGCAD_SPEED (for comparing before and after a change).</summary>
    [AvaloniaFact]
    public void MeasureSelectingAndUndo()
    {
        if (Environment.GetEnvironmentVariable("SEWINGCAD_SPEED") is not { Length: > 0 } file) return;
        var lines = new List<string>();
        foreach (var sample in new[] { "mens-shirt", "womens-wide-trousers", "mens-jeans" })
        {
            var (window, vm, _) = Open("pl");
            vm.OpenSample(sample);
            var ed = vm.Editor!;
            void Settle()
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
            }
            double Time(Action action)
            {
                var watch = Stopwatch.StartNew();
                action();
                Settle();
                return watch.Elapsed.TotalMilliseconds;
            }
            Settle();
            List<double> select = [], undo = [], edit = [];
            for (var round = 0; round < 3; round++)
                foreach (var row in ed.Pieces.ToList())
                {
                    var t = Time(() => ed.SelectedPiece = ed.Pieces.First(p => p.Model.Id == row.Model.Id));
                    if (round > 0) select.Add(t);
                }
            for (var i = 0; i < 6; i++)
            {
                ed.SelectedPiece = ed.Pieces[i % ed.Pieces.Count];
                Settle();
                edit.Add(Time(() => ed.Pieces[i % ed.Pieces.Count].SeamAllowance = "1." + (i + 1)));
                undo.Add(Time(ed.Undo));
            }
            string Text(List<double> t) => $"median {t.Order().ElementAt(t.Count / 2):0} ms, worst {t.Max():0} ms";
            lines.Add($"{sample}: select {Text(select)}; edit {Text(edit)}; undo {Text(undo)}");
            ed.IsDirty = false;
            window.Close();
        }
        File.WriteAllLines(file, lines);
    }
}
