using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>Sample projects shipped inside the application (embedded resources).</summary>
public static class SampleLibrary
{
    private const string Prefix = "samples.";

    public sealed record SampleInfo(string Id, string Name, string Category, string Audience, int Difficulty, string Summary, bool Fits);

    private static IEnumerable<string> ResourceNames =>
        typeof(SampleLibrary).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Project.FileExtension, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    public static IReadOnlyList<SampleInfo> List()
    {
        var list = new List<SampleInfo>();
        foreach (var name in ResourceNames)
        {
            var id = name[Prefix.Length..^Project.FileExtension.Length];
            var p = Load(id);
            list.Add(new SampleInfo(id, p.Name, p.Category, p.Audience, p.Difficulty, p.Summary, PeopleLibrary.Fits(p)));
        }
        static int Group(string audience) => audience switch { "men" => 0, "women" => 1, "kids" => 2, _ => 3 };
        return [.. list.OrderBy(s => Group(s.Audience)).ThenBy(s => s.Difficulty).ThenBy(s => s.Name, StringComparer.CurrentCulture)];
    }

    public static Project Load(string id)
    {
        using var stream = typeof(SampleLibrary).Assembly.GetManifestResourceStream(Prefix + id + Project.FileExtension)
                           ?? throw new FileNotFoundException($"No sample '{id}'");
        using var reader = new StreamReader(stream);
        return ProjectSerializer.Deserialize(reader.ReadToEnd());
    }
}
