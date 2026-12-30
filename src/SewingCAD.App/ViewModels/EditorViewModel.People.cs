using SewingCAD.App.Localization;
using SewingCAD.Core.IO;

namespace SewingCAD.App.ViewModels;

/// <summary>Sewing for a person from "My measurements".</summary>
public partial class EditorViewModel
{
    public bool CanFitPeople => PeopleLibrary.Fits(Project);

    public IReadOnlyList<string> PeopleNames => Main.People.People.Where(p => p.Values.Count > 0).Select(p => p.Name).ToList();

    /// <summary>The person the project is drafted for, as long as the values still agree; choosing one applies them.</summary>
    public string? SewingFor
    {
        get
        {
            if (Project.FindProfile(Project.ActiveProfile) is not { } profile || Main.People.Find(profile.Person ?? profile.Name) is not { } person) return null;
            var same = profile.Values.All(v => person.Values.TryGetValue(Core.Editing.NameLocalizer.Translate(v.Key, "en"), out var x) && x == v.Value);
            return same ? person.Name : null;
        }
        set
        {
            if (value != null && value != SewingFor && Main.People.Find(value) is { } person) ApplyPerson(person);
        }
    }

    public void ApplyPerson(Person person)
    {
        PersonApplied? applied = null;
        if (!Apply(p => applied = PeopleLibrary.Apply(p, person)) || applied == null) return;
        var status = applied.Missing.Count == 0
            ? Loc.Instance.Format("PersonAppliedStatus", applied.Profile)
            : Loc.Instance.Format("PersonAppliedMissing", applied.Profile, string.Join(", ", applied.Missing));
        if (applied.Unmatched.Count > 0) status += " " + Loc.Instance.Format("PersonUnmatched", string.Join(", ", applied.Unmatched));
        Status = status;
        OnPropertyChanged(nameof(SewingFor));
    }

    public void RefreshPeople()
    {
        OnPropertyChanged(nameof(PeopleNames));
        OnPropertyChanged(nameof(SewingFor));
    }
}
