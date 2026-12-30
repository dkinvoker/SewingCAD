using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public sealed class PeopleTests
{
    [Fact]
    public void APersonFillsTheMeasurementsInEitherLanguageAsAProfile()
    {
        var project = ProjectTemplates.Blank(polish: true);
        var person = new Person { Name = "Ania", Values = { ["waist"] = 68, ["chest"] = 90 } };
        var applied = PeopleLibrary.Apply(project, person);
        Assert.Equal("Ania", project.ActiveProfile);
        Assert.Equal(68, project.FindProfile("Ania")!.Values["talia"]);
        Assert.Equal(["klatka", "talia"], applied.Applied.Order());
        Assert.Contains("biodra", applied.Missing);

        // a value taken away from the person does not linger in the project
        person.Values.Remove("chest");
        PeopleLibrary.Apply(project, person);
        Assert.False(project.FindProfile("Ania")!.Values.ContainsKey("klatka"));
        Assert.Single(project.Profiles);
    }

    [Fact]
    public void OnlyMeasurementsThePatternUsesAreReportedMissing()
    {
        var project = SampleLibrary.Load("womens-wide-trousers");
        var applied = PeopleLibrary.Apply(project, new Person { Name = "Ania", Values = { ["waist"] = 68, ["neck"] = 35 } });
        Assert.Contains("biodra", applied.Missing);
        Assert.DoesNotContain("klatka", applied.Missing); // trousers need no chest
        Assert.Equal(68, project.FindProfile("Ania")!.Values["talia"]);
    }

    [Fact]
    public void ThingsThatAreNotClothingAndEmptyPeopleAreRefused()
    {
        var bag = SampleLibrary.Load("tote-bag");
        var person = new Person { Name = "Ania", Values = { ["waist"] = 68 } };
        Assert.Throws<EditException>(() => PeopleLibrary.Apply(bag, person));
        Assert.Throws<EditException>(() => PeopleLibrary.Apply(ProjectTemplates.Blank(false), new Person { Name = "Nobody" }));
        Assert.False(SampleLibrary.List().Single(s => s.Id == "tote-bag").Fits);
        Assert.True(SampleLibrary.List().Single(s => s.Id == "mens-shirt").Fits);
    }

    [Fact]
    public void ADamagedPeopleFileIsKeptAsideNotOverwritten()
    {
        var dir = Directory.CreateTempSubdirectory("sewingcad-people").FullName;
        var path = Path.Combine(dir, "people.json");
        File.WriteAllText(path, "{ not json");
        var library = PeopleLibrary.Load(path);
        Assert.Empty(library.People);
        library.People.Add(new Person { Name = "A" });
        library.Save();
        Assert.Equal("{ not json", File.ReadAllText(path + ".bak"));
        Assert.Single(PeopleLibrary.Load(path).People);
        Directory.Delete(dir, true);
    }
}
