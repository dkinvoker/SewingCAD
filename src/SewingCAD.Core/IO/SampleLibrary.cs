using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>Sample projects shipped inside the application (embedded resources).</summary>
public static class SampleLibrary
{
    private const string Prefix = "samples.";

    /// <param name="Category">The category as written in the Polish file; the start page groups by it.</param>
    /// <param name="CategoryName">The category in the language asked for.</param>
    /// <param name="Translated">False when English was asked for and the sample has only its Polish texts.</param>
    public sealed record SampleInfo(string Id, string Name, string Category, string Audience, int Difficulty, string Summary, bool Fits,
        string CategoryName, bool Translated);

    private static IEnumerable<string> ResourceNames =>
        typeof(SampleLibrary).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Project.FileExtension, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <param name="language">"pl" (as the samples are written) or "en".</param>
    public static IReadOnlyList<SampleInfo> List(string language = "pl")
    {
        var list = new List<SampleInfo>();
        foreach (var name in ResourceNames)
        {
            var id = name[Prefix.Length..^Project.FileExtension.Length];
            var p = Load(id);
            var category = p.Category;
            var translation = language == "en" ? Translation(id) : null;
            translation?.Apply(p);
            list.Add(new SampleInfo(id, p.Name, category, p.Audience, p.Difficulty, p.Summary, PeopleLibrary.Fits(p), p.Category,
                language != "en" || translation != null));
        }
        static int Group(string audience) => audience switch { "men" => 0, "women" => 1, "kids" => 2, _ => 3 };
        var culture = System.Globalization.CultureInfo.GetCultureInfo(language == "en" ? "en-GB" : "pl-PL");
        return [.. list.OrderBy(s => Group(s.Audience)).ThenBy(s => s.Difficulty).ThenBy(s => s.Name, StringComparer.Create(culture, false))];
    }

    /// <summary>A copy of a sample. With "en" its texts and variable names are English, if the sample has a translation.</summary>
    public static Project Load(string id, string language = "pl")
    {
        using var stream = typeof(SampleLibrary).Assembly.GetManifestResourceStream(Prefix + id + Project.FileExtension)
                           ?? throw new FileNotFoundException($"No sample '{id}'");
        using var reader = new StreamReader(stream);
        var project = ProjectSerializer.Deserialize(reader.ReadToEnd());
        if (language == "en") Translation(id)?.Apply(project);
        return project;
    }

    /// <summary>The English companion of a sample, null when it has none.</summary>
    public static SampleTranslation? Translation(string id)
    {
        using var stream = typeof(SampleLibrary).Assembly.GetManifestResourceStream(Prefix + "en." + id + ".json");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        return SampleTranslation.FromJson(reader.ReadToEnd());
    }
}
