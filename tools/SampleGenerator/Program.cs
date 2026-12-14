using SewingCAD.Core.IO;

namespace SampleGenerator;

internal static class Program
{
    /// <summary>Regenerates samples/*.swcad. Usage: dotnet run --project tools/SampleGenerator -- [outputDir]</summary>
    private static int Main(string[] args)
    {
        var dir = args.Length > 0 ? args[0] : Path.Combine(FindRepoRoot(), "samples");
        Directory.CreateDirectory(dir);
        foreach (var (id, project) in Samples.All())
        {
            ProjectSerializer.Save(project, Path.Combine(dir, id + ".swcad"));
            Console.WriteLine($"{id}: {project.Name}");
        }
        return 0;
    }

    private static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "SewingCAD.slnx"))) d = d.Parent;
        return d?.FullName ?? Directory.GetCurrentDirectory();
    }
}
