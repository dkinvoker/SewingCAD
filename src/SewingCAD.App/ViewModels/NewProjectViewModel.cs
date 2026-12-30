using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;

namespace SewingCAD.App.ViewModels;

/// <summary>For whom a new project is: a woman, a man, a child of a standard size, or somebody from "My measurements".</summary>
public sealed partial class NewProjectViewModel : ViewModelBase
{
    private readonly MainViewModel _main;

    public NewProjectViewModel(MainViewModel main)
    {
        _main = main;
        Audiences = [new(this, "women", L["ForWoman"]), new(this, "men", L["ForMan"]), new(this, "kids", L["ForChild"])];
        People = [.. main.People.People.Where(p => p.Values.Count > 0).Select(p => new WhomChoice(this, "", p.Name, p))];
        Choose(Audiences[0]);
    }

    public Loc L => Loc.Instance;
    public IReadOnlyList<WhomChoice> Audiences { get; }
    public IReadOnlyList<WhomChoice> People { get; }
    public bool HasPeople => People.Count > 0;

    [ObservableProperty] private IReadOnlyList<NewSizeChoice> _sizes = [];
    /// <summary>A person has measurements of their own.</summary>
    public bool HasSizes => Sizes.Count > 0;
    partial void OnSizesChanged(IReadOnlyList<NewSizeChoice> value) => OnPropertyChanged(nameof(HasSizes));

    internal void Choose(WhomChoice whom)
    {
        foreach (var c in Audiences.Concat(People)) c.IsChosen = c == whom;
        // in the middle of each table
        var usual = whom.Audience switch { "women" => "40", "men" => "M", _ => "128" };
        Sizes = whom.Person != null ? [] : [.. SizeTables.SizesOf(whom.Audience).Select(s => new NewSizeChoice(this, s) { IsChosen = s == usual })];
    }

    internal void Choose(NewSizeChoice size)
    {
        foreach (var c in Sizes) c.IsChosen = c == size;
    }

    [RelayCommand]
    private Task Create()
    {
        var whom = Audiences.Concat(People).First(c => c.IsChosen);
        var size = Sizes.FirstOrDefault(s => s.IsChosen)?.Name;
        var pl = Loc.Instance.IsPolish;
        return _main.StartProject(() => whom.Person is { } person ? ProjectTemplates.ForPerson(pl, person) : ProjectTemplates.ForSize(pl, whom.Audience, size!));
    }

    [RelayCommand]
    public void Close() => _main.NewProjectPage = null;
}

public sealed partial class WhomChoice(NewProjectViewModel page, string audience, string label, Person? person = null) : ObservableObject
{
    public string Audience => audience;
    public string Label => label;
    public Person? Person => person;
    [ObservableProperty] private bool _isChosen;

    [RelayCommand]
    private void Choose()
    {
        page.Choose(this);
        OnPropertyChanged(nameof(IsChosen)); // clicking the chosen one must not release it
    }
}

public sealed partial class NewSizeChoice(NewProjectViewModel page, string name) : ObservableObject
{
    public string Name => name;
    /// <summary>For screen readers: a chip that says "S" explains nothing.</summary>
    public string Label => Loc.Instance.Format("SizeNamed", name);
    [ObservableProperty] private bool _isChosen;

    [RelayCommand]
    private void Choose()
    {
        page.Choose(this);
        OnPropertyChanged(nameof(IsChosen));
    }
}
