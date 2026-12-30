using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Rendering;

namespace SampleGenerator;

internal static class Program
{
    /// <summary>
    /// Regenerates samples/*.swcad. Usage: dotnet run --project tools/SampleGenerator -- [outputDir] [--report] [--render dir]
    /// --report prints evaluation errors and seam length differences; --render writes 3D/2D previews.
    /// </summary>
    private static int Main(string[] args)
    {
        SewingCAD.Core.Localization.CoreText.Language = "pl"; // samples are authored in Polish
        var report = args.Contains("--report");
        var renderIdx = Array.IndexOf(args, "--render");
        var renderDir = renderIdx >= 0 && renderIdx + 1 < args.Length ? args[renderIdx + 1] : null;
        var figIdx = Array.IndexOf(args, "--figures");
        var figDir = figIdx >= 0 && figIdx + 1 < args.Length ? args[figIdx + 1] : null;
        var positional = args.Where((a, i) => !a.StartsWith("--") && (renderIdx < 0 || i != renderIdx + 1) && (figIdx < 0 || i != figIdx + 1)).ToList();
        var dir = positional.Count > 0 ? positional[0] : Path.Combine(FindRepoRoot(), "samples");
        Directory.CreateDirectory(dir);
        var failed = false;
        var english = English.Read(Path.Combine(FindRepoRoot(), "tools", "SampleGenerator", "English"));
        var untranslated = new List<string>();
        foreach (var (id, project, prose) in Samples.All())
        {
            ProjectSerializer.Save(project, Path.Combine(dir, id + ".swcad"));
            var companion = Path.Combine(dir, "en", id + ".json");
            var translation = english.Translate(project, prose, untranslated);
            Directory.CreateDirectory(Path.GetDirectoryName(companion)!);
            if (translation != null) File.WriteAllText(companion, translation.ToJson());
            else File.Delete(companion);
            var ev = ProjectEvaluator.Evaluate(project);
            var errors = ev.AllErrors.ToList();
            Console.WriteLine($"{id}: {project.Name} — {project.Pieces.Count} pieces, {errors.Count} errors");
            foreach (var e in errors)
            {
                Console.WriteLine("   ERROR " + e);
                failed = true;
            }
            if (report)
                foreach (var issue in PatternCheck.Run(project)) Console.WriteLine($"   CHECK {issue.Message} [{string.Join(", ", issue.Sizes)}]");
            if (report)
                foreach (var size in FitReport.Run(project))
                {
                    if (size.Note.Length > 0) Console.WriteLine($"   FIT {size.Size}: {size.Note}");
                    foreach (var r in size.Rows) Console.WriteLine($"   FIT {size.Size,-4} {r.Place,-30} {r.Body,6:0.0} {r.Garment,6:0.0} {r.Opened,6:0.0}  {r.Label} ({r.Note})");
                }
            if (report)
                foreach (var s in project.Seams)
                {
                    double Len(string pid, int edge)
                    {
                        var pc = ev.Piece(pid);
                        if (pc == null || edge >= pc.Edges.Count) return 0;
                        var pts = pc.Edges[edge].Points;
                        double l = 0;
                        for (var i = 1; i < pts.Count; i++) l += Vec2.Distance(pts[i - 1], pts[i]);
                        return l;
                    }
                    var a = Len(s.PieceA, s.EdgeA);
                    var b = Len(s.PieceB, s.EdgeB);
                    Console.WriteLine($"   seam {s.Name,-32} {a,7:0.0} / {b,7:0.0}  diff {a - b,6:0.0}");
                }
            var bookletDir = Environment.GetEnvironmentVariable("SEWINGCAD_BOOKLETS");
            if (!string.IsNullOrEmpty(bookletDir))
            {
                Directory.CreateDirectory(bookletDir);
                SewingCAD.Core.Export.BookletExporter.Save(ev, Path.Combine(bookletDir, id + ".pdf"), new SewingCAD.Core.Export.BookletOptions { Language = "pl" });
            }
            if (figDir != null)
            {
                Directory.CreateDirectory(figDir);
                if (id == "mens-tshirt")
                {
                    foreach (var sec in SewingCAD.Core.Model.SectionTypes.All)
                        SewingCAD.Core.Export.SvgExporter.Save(SewingCAD.Core.Export.FigureRenderer.Render(ev, SewingCAD.Core.Editing.FigureFactory.Section(sec)),
                            Path.Combine(figDir, $"zz-section-{sec}.svg"));
                    foreach (var st in SewingCAD.Core.Model.MachineStitches.All)
                        SewingCAD.Core.Export.SvgExporter.Save(SewingCAD.Core.Export.FigureRenderer.Render(ev,
                                SewingCAD.Core.Editing.FigureFactory.Machine(st, 2.5, st == "zigzag" ? 4 : 0, "80/12 stretch", "standardowa", notes: "Docisk stopki lekko zmniejszony, transport różnicowy 1,3.")),
                            Path.Combine(figDir, $"zz-machine-{st}.svg"));
                    SewingCAD.Core.Export.SvgExporter.Save(SewingCAD.Core.Export.FigureRenderer.Render(ev, SewingCAD.Core.Editing.FigureFactory.Cutting()),
                        Path.Combine(figDir, "zz-cutting.svg"));
                }
                for (var i = 0; i < project.Instructions.Count; i++)
                {
                    var step = project.Instructions[i];
                    var figs = step.Figures.Count > 0 ? step.Figures : SewingCAD.Core.Editing.FigureFactory.ForStep(project, step);
                    for (var k = 0; k < figs.Count; k++)
                        SewingCAD.Core.Export.SvgExporter.Save(SewingCAD.Core.Export.FigureRenderer.Render(ev, figs[k]),
                            Path.Combine(figDir, $"{id}-s{i + 1:00}-{k + 1}-{figs[k].Kind}.svg"));
                }
            }
            if (renderDir != null)
            {
                Directory.CreateDirectory(renderDir);
                File.WriteAllBytes(Path.Combine(renderDir, id + "-3d.png"), GarmentRenderer.RenderPng(project, 450, 560, 25));
                File.WriteAllBytes(Path.Combine(renderDir, id + "-back.png"), GarmentRenderer.RenderPng(project, 450, 560, 200));
                File.WriteAllBytes(Path.Combine(renderDir, id + "-2d.png"), PatternImage.RenderPng(ev, 700, 500));
            }
        }
        // a sample with a missing text gets no companion, so the app says it is in Polish
        if (untranslated.Count > 0)
            Console.WriteLine($"No English for {untranslated.Distinct().Count()} texts:\n=== " + string.Join("\n=== ", untranslated.Distinct()));
        return failed ? 1 : 0;
    }

    private static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "SewingCAD.slnx"))) d = d.Parent;
        return d?.FullName ?? Directory.GetCurrentDirectory();
    }
}
