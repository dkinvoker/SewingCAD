using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>"My measurements": the people library with its guided form. Changes are saved as they are typed.</summary>
public sealed partial class PeopleViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private readonly Action<Person>? _sew;
    private readonly HashSet<Person> _added = [];

    /// <param name="sew">What "Sew for …" does with the chosen person; null when there is nothing to sew.</param>
    /// <param name="project">The pattern to sew: the measurements it needs are marked and come first.</param>
    public PeopleViewModel(MainViewModel main, Action<Person>? sew, Project? project = null)
    {
        _main = main;
        _sew = sew;
        Library.Refresh();
        if (Library.DamagedCopy is { } copy) Error = Loc.Instance.Format("PeopleDamaged", copy);
        foreach (var p in Library.People) People.Add(new PersonItem(p));
        var needed = sew == null || project == null ? [] : PatternCheck.UsedMeasurements(project).Select(n => NameLocalizer.Translate(n, "en")).ToHashSet();
        Fields = [.. ProjectTemplates.Standard.Select(m => new PersonFieldRow(this, m, needed.Contains(m.Name))).OrderBy(f => !f.IsNeeded)];
        MarksNeeded = Fields.Any(f => f.IsNeeded);
        // sewing for somebody with nobody saved: go straight to the form
        if (People.Count == 0 && sew != null) Add();
        else Selected = People.FirstOrDefault();
        CurrentField = Fields[0];
    }

    private PeopleLibrary Library => _main.People;

    public ObservableCollection<PersonItem> People { get; } = [];
    public IReadOnlyList<PersonFieldRow> Fields { get; }
    public bool MarksNeeded { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPerson), nameof(Name), nameof(IsFemale), nameof(IsMale), nameof(SewText), nameof(CanSew))]
    private PersonItem? _selected;

    [ObservableProperty] private PersonFieldRow? _currentField;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DeleteText))] private bool _confirmingDelete;

    public Person? Person => Selected?.Person;
    public bool HasPerson => Selected != null;
    public string DeleteText => Loc.T(ConfirmingDelete ? "DeletePersonConfirm" : "DeletePerson");
    public string SewText => Loc.Instance.Format("SewFor", Person?.Name ?? "");
    public bool CanSew => _sew != null && Person is { Values.Count: > 0 };

    partial void OnSelectedChanged(PersonItem? value)
    {
        ConfirmingDelete = false;
        foreach (var f in Fields) f.Load();
    }

    public string Name
    {
        get => Person?.Name ?? "";
        set
        {
            if (Person is not { } p || Selected is not { } item) return;
            var name = (value ?? "").Trim();
            // an empty box keeps the old name
            if (name.Length == 0 || name == p.Name) return;
            p.Name = Library.FreeName(name, p);
            _added.Remove(p);
            item.Refresh();
            Save();
            OnPropertyChanged(nameof(SewText));
        }
    }

    public bool IsFemale { get => Person?.Female ?? true; set { if (value) SetFemale(true); } }
    public bool IsMale { get => Person is { Female: false }; set { if (value) SetFemale(false); } }

    private void SetFemale(bool female)
    {
        if (Person is not { } p || p.Female == female) return;
        p.Female = female;
        _added.Remove(p);
        Save();
        OnPropertyChanged(nameof(IsFemale));
        OnPropertyChanged(nameof(IsMale));
        foreach (var f in Fields) f.Load();
    }

    internal void Save()
    {
        try
        {
            Library.Save();
            Error = Library.DamagedCopy is { } copy ? Loc.Instance.Format("PeopleDamaged", copy) : "";
            // another running copy may have added or removed somebody
            foreach (var gone in People.Where(i => !Library.People.Contains(i.Person) && i != Selected).ToList()) People.Remove(gone);
            foreach (var added in Library.People.Where(p => People.All(i => i.Person != p)).ToList()) People.Add(new PersonItem(added));
            foreach (var item in People) item.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = Loc.Instance.Format("FileNotWritten", Path.GetFileName(PeopleLibrary.PathFor(_main.SettingsPath)), ex.Message);
        }
        OnPropertyChanged(nameof(CanSew));
    }

    [RelayCommand]
    private void Add()
    {
        var person = new Person { Name = Library.FreeName(Loc.T("DefaultPersonName")) };
        Library.People.Add(person);
        _added.Add(person);
        var item = new PersonItem(person);
        People.Add(item);
        Selected = item;
        Save();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is not { } item) return;
        if (!ConfirmingDelete)
        {
            ConfirmingDelete = true;
            return;
        }
        var index = People.IndexOf(item);
        Library.People.Remove(item.Person);
        People.Remove(item);
        Selected = People.Count == 0 ? null : People[Math.Min(index, People.Count - 1)];
        Save();
    }

    [RelayCommand]
    private void Sew()
    {
        if (!CanSew) return;
        var person = Person!;
        Close();
        _sew!(person);
    }

    [RelayCommand]
    public void Close()
    {
        // somebody added and left without a single value or change is not kept
        if (Library.People.RemoveAll(p => _added.Contains(p) && p.Values.Count == 0) > 0) Save();
        _main.PeoplePage = null;
    }
}

public sealed partial class PersonItem(Person person) : ViewModelBase
{
    public Person Person { get; } = person;
    public string Name => Person.Name;
    public void Refresh() => OnPropertyChanged(nameof(Name));
}

/// <summary>One measurement of the selected person.</summary>
public sealed partial class PersonFieldRow(PeopleViewModel owner, ProjectTemplates.StandardMeasurement standard, bool needed = false) : ViewModelBase
{
    /// <summary>The pattern about to be sewn is drafted from it.</summary>
    public bool IsNeeded { get; } = needed;
    private string _text = "";

    public string Key => standard.Name;
    public string Label => Loc.T("Meas_" + Key);
    public string How => Loc.T("How_" + Key);
    public string Typical => Loc.Instance.Format("TypicalValue", (owner.Person?.Female ?? true) ? standard.Female : standard.Male);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))] private string? _problem;
    public bool HasProblem => Problem != null;

    public string Text
    {
        get => _text;
        set
        {
            value ??= "";
            if (value == _text || owner.Person is not { } person) return;
            _text = value;
            Problem = null; // judged when the box is left, not while "7" is on the way to "74"
            if (value.Trim().Length == 0) person.Values.Remove(Key);
            else if (TryNumber(value, out var v) && MeasurementRange.IsPossible(v)) person.Values[Key] = v;
            else return;
            owner.Save();
        }
    }

    private static bool TryNumber(string s, out double v) =>
        double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);

    public void Load()
    {
        _text = owner.Person is { } p && p.Values.TryGetValue(Key, out var v) ? v.ToString("0.##", SewingCAD.App.Localization.Loc.Instance.Culture) : "";
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Typical));
        Validate();
    }

    /// <summary>Says what is wrong with the typed text, or what is odd about the value.</summary>
    public void Validate()
    {
        if (_text.Trim().Length == 0) Problem = null;
        else if (!TryNumber(_text, out var v)) Problem = Loc.Instance.Format("NotANumber", _text);
        else
        {
            var name = NameLocalizer.Translate(Key, Loc.Instance.Language);
            Problem = MeasurementRange.Problem(null, name, v) is { } text && text.StartsWith(name, StringComparison.Ordinal)
                ? Label + text[name.Length..]
                : MeasurementRange.Problem(null, name, v);
        }
    }
}
