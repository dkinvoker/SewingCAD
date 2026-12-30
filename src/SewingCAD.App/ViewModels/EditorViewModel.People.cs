using CommunityToolkit.Mvvm.ComponentModel;
using SewingCAD.App.Localization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;

namespace SewingCAD.App.ViewModels;

/// <summary>Sewing for a person from "My measurements".</summary>
public partial class EditorViewModel
{
    public bool CanFitPeople => PeopleLibrary.Fits(Project);

    private IReadOnlyList<string> _peopleNames = [];
    public IReadOnlyList<string> PeopleNames => Keep(ref _peopleNames, [.. Main.People.People.Where(p => p.Values.Count > 0).Select(p => p.Name)]);

    // ---- of the fifteen standard measurements a skirt needs three: the others stay out of the way

    private HashSet<string> _usedMeasurements = [];
    /// <summary>With no formulas yet every measurement may be the one looked for.</summary>
    internal bool IsMeasurementUsed(string name) => _usedMeasurements.Count == 0 || _usedMeasurements.Contains(name);

    [ObservableProperty] private bool _showAllMeasurements;
    public bool HasUnusedMeasurements => Measurements.Any(m => m.HasLabel && !m.IsUsed);
    public string UnusedMeasurementsText => Loc.Instance.Format("ShowUnusedMeasurements", Measurements.Count(m => m.HasLabel && !m.IsUsed));

    partial void OnShowAllMeasurementsChanged(bool value)
    {
        foreach (var m in Measurements) m.ShownChanged();
    }

    private void FindUsedMeasurements() => _usedMeasurements = [.. PatternCheck.UsedMeasurements(Project)];

    private void NotifyMeasurements()
    {
        OnPropertyChanged(nameof(HasUnusedMeasurements));
        OnPropertyChanged(nameof(UnusedMeasurementsText));
    }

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
