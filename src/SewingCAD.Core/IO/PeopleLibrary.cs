using System.Text.Json;
using System.Text.Json.Serialization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>A person the user sews for. Values are in cm, keyed by the English standard measurement names.</summary>
public sealed class Person
{
    /// <summary>Stays the same when the person is renamed; merging the lists of two running copies goes by it.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Shape of the body diagram and of the 3D mannequin.</summary>
    public bool Female { get; set; } = true;
    public Dictionary<string, double> Values { get; set; } = [];
}

/// <summary>What happened when a person was applied to a project.</summary>
/// <param name="Profile">Name of the measurement profile in the project.</param>
/// <param name="Applied">Project measurements that got the person's value.</param>
/// <param name="Missing">Standard body measurements the formulas use that the person has no value for (they keep the project's).</param>
/// <param name="Unmatched">Used project measurements with names of their own (e.g. renamed ones): no person can fill them.</param>
public sealed record PersonApplied(string Profile, IReadOnlyList<string> Applied, IReadOnlyList<string> Missing, IReadOnlyList<string> Unmatched);

/// <summary>
/// The user's own people ("Moje wymiary"): a file next to the settings, never part of a project until a person is applied
/// to it. It is separate from the settings file so that saving recent files can not drop or overwrite measurements.
/// </summary>
public sealed class PeopleLibrary
{
    public List<Person> People { get; set; } = [];

    private string _path = "";
    /// <summary>The people as last read from or written to the file: what differs from it was changed here.</summary>
    private Dictionary<string, Person> _base = [];

    /// <summary>Set when the file could not be understood: where the copy of it was put.</summary>
    [JsonIgnore]
    public string? DamagedCopy { get; private set; }

    /// <summary>Set when the file is there but could not be read (locked, no permission): the list is empty for that reason only.</summary>
    [JsonIgnore]
    public Exception? Unreadable { get; private set; }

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
        var library = new PeopleLibrary { _path = path ?? DefaultPath };
        try
        {
            library.People = library.Read() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // saving reads it again and fails rather than overwrite it
            library.Unreadable = ex;
        }
        library.Remember();
        return library;
    }

    /// <summary>The people in the file; null when there is none or it is damaged (then a copy of it is kept).</summary>
    private List<Person>? Read()
    {
        if (!File.Exists(_path)) return null;
        var text = File.ReadAllText(_path);
        PeopleLibrary? read;
        try
        {
            read = JsonSerializer.Deserialize(text, SewingJsonContext.Default.PeopleLibrary);
        }
        catch (JsonException)
        {
            KeepDamaged(text);
            return null;
        }
        var people = read?.People ?? [];
        people.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name));
        foreach (var p in people)
        {
            p.Values ??= [];
            if (string.IsNullOrEmpty(p.Id)) p.Id = "name:" + p.Name; // written before people had ids
        }
        return people;
    }

    /// <summary>Puts a damaged file aside under a name with the time, once for the same content.</summary>
    private void KeepDamaged(string text)
    {
        var full = Path.GetFullPath(_path);
        var (dir, stem) = (Path.GetDirectoryName(full)!, Path.GetFileNameWithoutExtension(full) + ".damaged-");
        var copy = Directory.GetFiles(dir, stem + "*").FirstOrDefault(f => File.ReadAllText(f) == text);
        if (copy == null)
        {
            var at = $"{stem}{DateTime.Now:yyyyMMdd-HHmmss}";
            copy = Path.Combine(dir, at + ".json");
            for (var i = 2; File.Exists(copy); i++) copy = Path.Combine(dir, $"{at}-{i}.json");
            File.WriteAllText(copy, text);
        }
        DamagedCopy = copy;
    }

    /// <summary>Takes in what another running copy has saved since; changes made here are kept.</summary>
    public void Refresh()
    {
        try
        {
            if (Read() is not { } theirs) return;
            Merge(theirs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // try again at the next save
        }
    }

    public void Save()
    {
        using var held = SharedFile.Lock(_path);
        foreach (var p in People.Where(p => string.IsNullOrEmpty(p.Id))) p.Id = Guid.NewGuid().ToString("N");
        if (Read() is { } theirs) Merge(theirs);
        SharedFile.Write(_path, JsonSerializer.Serialize(this, SewingJsonContext.Default.PeopleLibrary));
        Remember();
    }

    private void Remember() => _base = People.Where(p => p.Id.Length > 0).DistinctBy(p => p.Id).ToDictionary(p => p.Id, Copy);

    private static Person Copy(Person p) => new() { Id = p.Id, Name = p.Name, Female = p.Female, Values = new(p.Values) };

    private static bool Same(Person a, Person b) => a.Name == b.Name && a.Female == b.Female && a.Values.Count == b.Values.Count
        && a.Values.All(v => b.Values.TryGetValue(v.Key, out var x) && x == v.Value);

    /// <summary>
    /// Three-way merge by person and value: what was changed here wins, everything else comes from the file. The objects of
    /// people already in the list stay the same, the form holds on to them.
    /// </summary>
    private void Merge(List<Person> file)
    {
        var theirs = file.DistinctBy(p => p.Id).ToDictionary(p => p.Id);
        var next = new Dictionary<string, Person>(); // what is in the file for the people we have
        foreach (var mine in People.ToList())
        {
            var had = _base.GetValueOrDefault(mine.Id);
            if (!theirs.TryGetValue(mine.Id, out var other))
            {
                // removed by the other copy, unless changed or added here
                if (had != null && Same(mine, had)) People.Remove(mine);
                continue;
            }
            next[mine.Id] = Copy(other);
            if (had == null) continue;
            if (mine.Name == had.Name) mine.Name = other.Name;
            if (mine.Female == had.Female) mine.Female = other.Female;
            foreach (var key in had.Values.Keys.Concat(other.Values.Keys).Distinct().ToList())
            {
                var changedHere = mine.Values.TryGetValue(key, out var v) != had.Values.TryGetValue(key, out var old) || v != old;
                if (changedHere) continue;
                if (other.Values.TryGetValue(key, out var x)) mine.Values[key] = x;
                else mine.Values.Remove(key);
            }
        }
        foreach (var other in theirs.Values)
        {
            if (People.Any(p => p.Id == other.Id) || _base.ContainsKey(other.Id)) continue; // ours, or removed here
            var added = Copy(other);
            added.Name = FreeName(added.Name);
            People.Add(added);
            next[added.Id] = Copy(other);
        }
        // people removed here stay known, so that reading again does not bring them back
        foreach (var (id, had) in _base)
            if (People.All(p => p.Id != id) && theirs.ContainsKey(id)) next[id] = had;
        _base = next;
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
        var unmatched = new List<string>();
        var used = PatternCheck.UsedMeasurements(project);
        foreach (var m in project.Measurements)
        {
            if (!IsStandard(m.Name)) unmatched.Add(m.Name);
            else if (person.Values.TryGetValue(NameLocalizer.Translate(m.Name, "en"), out var v) && MeasurementRange.IsPossible(v)) values[m.Name] = v;
            else missing.Add(m.Name);
        }
        if (values.Count == 0) throw new EditException(CoreText.F("'{0}' has none of the measurements this pattern uses", person.Name));
        var profile = ProjectEditor.SetProfile(project, ProfileNameFor(project, person), values, activate: true);
        profile.Person = person.Name;
        // a value removed from the person since the last time must not stay behind
        foreach (var name in missing) profile.Values.Remove(name);
        project.Preview.Mannequin = person.Female ? "female" : "male";
        // what no formula uses changes nothing, so its lack is not worth telling
        bool Matters(string name) => used.Count == 0 || used.Contains(name);
        return new PersonApplied(profile.Name, [.. values.Keys], [.. missing.Where(Matters)], [.. unmatched.Where(Matters)]);
    }

    /// <summary>
    /// The profile of this person: the one made for them before, otherwise a new one. A size that happens to have the same
    /// name ("M") is not theirs and stays as it is.
    /// </summary>
    private static string ProfileNameFor(Project project, Person person)
    {
        if (project.Profiles.FirstOrDefault(p => p.Person == person.Name) is { } own) return own.Name;
        var name = person.Name;
        for (var i = 1; project.FindProfile(name) is { } taken && !LooksLikeTheirs(taken, person); i++)
            name = i == 1 ? CoreText.F("{0} (person)", person.Name) : $"{CoreText.F("{0} (person)", person.Name)} {i}";
        return name;
    }

    /// <summary>A profile saved before profiles of people were marked: every value in it is the person's.</summary>
    private static bool LooksLikeTheirs(MeasurementProfile profile, Person person) =>
        profile.Person == null && profile.Values.Count > 0
        && profile.Values.All(v => person.Values.TryGetValue(NameLocalizer.Translate(v.Key, "en"), out var x) && x == v.Value);
}
