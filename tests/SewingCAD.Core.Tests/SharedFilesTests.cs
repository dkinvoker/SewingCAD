using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Files that several running copies of the app write, and people applied to samples.</summary>
public sealed class SharedFilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sewingcad-shared").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string File(string name) => Path.Combine(_dir, name);

    [Fact]
    public void TwoCopiesDoNotLoseEachOthersPeople()
    {
        var path = File("people.json");
        var start = PeopleLibrary.Load(path);
        start.People.Add(new Person { Name = "Ala", Values = { ["waist"] = 70 } });
        start.People.Add(new Person { Name = "Old" });
        start.Save();

        var first = PeopleLibrary.Load(path);
        var second = PeopleLibrary.Load(path);
        first.People.Add(new Person { Name = "Basia" });
        first.Find("Ala")!.Values["chest"] = 90;
        first.Save();
        second.People.Add(new Person { Name = "Celina" });
        second.Find("Ala")!.Values["hip"] = 98;
        second.People.Remove(second.Find("Old")!);
        second.Save();

        var all = PeopleLibrary.Load(path);
        Assert.Equal(["Ala", "Basia", "Celina"], all.People.Select(p => p.Name).Order());
        Assert.Equal([90, 70, 98], new[] { "chest", "waist", "hip" }.Select(k => all.Find("Ala")!.Values[k]));

        // saving again from the copy that has not seen the removal must not bring "Old" back
        first.Save();
        Assert.Null(PeopleLibrary.Load(path).Find("Old"));
        Assert.Equal(3, PeopleLibrary.Load(path).People.Count);
    }

    [Fact]
    public void ADamagedPeopleFileGetsOneCopyWithTheTimeAndIsReported()
    {
        var path = File("people.json");
        System.IO.File.WriteAllText(path, "{ not json");
        var copy = PeopleLibrary.Load(path).DamagedCopy;
        Assert.NotNull(copy);
        Assert.Matches(@"people\.damaged-\d{8}-\d{6}\.json$", copy);
        Assert.Equal(copy, PeopleLibrary.Load(path).DamagedCopy);
        Assert.Single(Directory.GetFiles(_dir, "people.damaged-*"));
    }

    [Fact]
    public void SettingsOfTwoCopiesAreMergedAndKeptAsABackup()
    {
        var path = File("settings.json");
        var start = new AppSettings { Language = "en" };
        start.AddRecent(File("old.swcad"), "old");
        start.Save(path);

        var first = AppSettings.Load(path);
        var second = AppSettings.Load(path);
        first.AddRecent(File("a.swcad"), "a");
        first.Theme = "Dark";
        first.Save(path);
        second.AddRecent(File("b.swcad"), "b");
        second.Language = "pl";
        second.RecentProjects.RemoveAll(r => r.Name == "old");
        second.Save(path);

        var saved = AppSettings.Load(path);
        Assert.Equal(("Dark", "pl"), (saved.Theme, saved.Language));
        Assert.Equal(["a", "b"], saved.RecentProjects.Select(r => r.Name).Order());
        first.Save(path);
        Assert.DoesNotContain(AppSettings.Load(path).RecentProjects, r => r.Name == "old");

        System.IO.File.WriteAllText(path, "broken");
        Assert.Equal("Dark", AppSettings.Load(path).Theme); // the backup
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void APersonNamedLikeASizeLeavesTheSizeAlone()
    {
        var project = ProjectTemplates.Blank(polish: false);
        ProjectEditor.SetProfile(project, "M", new Dictionary<string, double> { ["waist"] = 86, ["chest"] = 100 });
        var person = new Person { Name = "M", Values = { ["waist"] = 68 } };
        var applied = PeopleLibrary.Apply(project, person);
        Assert.Equal("M (person)", applied.Profile);
        Assert.Equal(86, project.FindProfile("M")!.Values["waist"]);
        Assert.Equal(100, project.FindProfile("M")!.Values["chest"]);
        // the mark survives the file, so applying again reuses the same profile
        var again = ProjectSerializer.Clone(project);
        person.Values["waist"] = 69;
        Assert.Equal("M (person)", PeopleLibrary.Apply(again, person).Profile);
        Assert.Equal(2, again.Profiles.Count);
    }

    [Fact]
    public void MeasurementsWithOwnNamesAreReported()
    {
        var project = ProjectTemplates.Blank(polish: false);
        Renaming.RenameName(project, "waist", "my_waist");
        var applied = PeopleLibrary.Apply(project, new Person { Name = "Ania", Values = { ["chest"] = 90, ["waist"] = 68 } });
        Assert.Contains("my_waist", applied.Unmatched);
        Assert.DoesNotContain("chest", applied.Unmatched);
    }
}
