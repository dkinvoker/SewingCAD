using System.Text.Json;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>A person the user sews for. Values are in cm, keyed by the English standard measurement names.</summary>
public sealed class Person
{
    public string Name { get; set; } = "";
    /// <summary>Shape of the body diagram and of the 3D mannequin.</summary>
    public bool Female { get; set; } = true;
    public Dictionary<string, double> Values { get; set; } = [];
}

/// <summary>What happened when a person was applied to a project.</summary>
/// <param name="Profile">Name of the measurement profile in the project.</param>
/// <param name="Applied">Project measurements that got the person's value.</param>
/// <param name="Missing">Standard body measurements of the project that the person has no value for (they keep the project's).</param>
public sealed record PersonApplied(string Profile, IReadOnlyList<string> Applied, IReadOnlyList<string> Missing);

/// <summary>
/// The user's own people ("Moje wymiary"): a file next to the settings, never part of a project until a person is applied
/// to it. It is separate from the settings file so that saving recent files can not drop or overwrite measurements.
/// </summary>
public sealed class PeopleLibrary
{
    public List<Person> People { get; set; } = [];

    private string _path = "";
    private bool _damaged;

    public static string DefaultPath => Path.Combine(AppSettings.DefaultDirectory, "people.json");

    /// <summary>The people file that belongs to a settings file.</summary>
    public static string PathFor(string? settingsPath)
    {
        if (settingsPath == null) return DefaultPath;
        var stem = Path.GetFileNameWithoutExtension(settingsPath);
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, stem == "settings" ? "people.json" : stem + "-people.json");
    }

    public static PeopleLibrary Load(string? path = null)
    {
        path ??= DefaultPath;
        var library = new PeopleLibrary();
        try
        {
            if (File.Exists(path))
                library = JsonSerializer.Deserialize(File.ReadAllText(path), SewingJsonContext.Default.PeopleLibrary) ?? library;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            library._damaged = true;
        }
        library.People ??= [];
        library.People.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name));
        foreach (var p in library.People) p.Values ??= [];
        library._path = path;
        return library;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        // a file that could not be read is kept aside, not overwritten
        if (_damaged && File.Exists(_path)) File.Copy(_path, _path + ".bak", overwrite: true);
        _damaged = false;
        var tmp = _path + "." + Environment.ProcessId + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, SewingJsonContext.Default.PeopleLibrary));
        File.Move(tmp, _path, overwrite: true);
    }

    public Person? Find(string name) => People.FirstOrDefault(p => string.Equals(p.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary><paramref name="wanted"/>, or with a number when somebody else already has that name.</summary>
    public string FreeName(string wanted, Person? except = null)
    {
        var name = wanted;
        for (var i = 2; Find(name) is { } other && other != except; i++) name = $"{wanted} {i}";
        return name;
    }

    /// <summary>True when the project has body measurements a person can fill.</summary>
    public static bool Fits(Project project) => !project.IsObject && project.Measurements.Any(m => IsStandard(m.Name));

    private static bool IsStandard(string name)
    {
        var en = NameLocalizer.Translate(name, "en");
        return ProjectTemplates.Standard.Any(s => s.Name == en);
    }

    /// <summary>
    /// Writes the person into the project as a measurement profile (matched by the standard names, Polish or English) and
    /// makes it active. Only the measurements the project already has are copied.
    /// </summary>
    public static PersonApplied Apply(Project project, Person person)
    {
        if (project.IsObject) throw new EditException(CoreText.T("This project is not clothing, so body measurements do not change it"));
        var values = new Dictionary<string, double>();
        var missing = new List<string>();
        foreach (var m in project.Measurements)
        {
            if (!IsStandard(m.Name)) continue;
            if (person.Values.TryGetValue(NameLocalizer.Translate(m.Name, "en"), out var v) && MeasurementRange.IsPossible(v)) values[m.Name] = v;
            else missing.Add(m.Name);
        }
        if (values.Count == 0) throw new EditException(CoreText.F("'{0}' has none of the measurements this pattern uses", person.Name));
        var profile = ProjectEditor.SetProfile(project, person.Name, values, activate: true);
        // a value removed from the person since the last time must not stay behind
        foreach (var name in missing) profile.Values.Remove(name);
        project.Preview.Mannequin = person.Female ? "female" : "male";
        return new PersonApplied(profile.Name, [.. values.Keys], missing);
    }
}
