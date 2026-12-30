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

    [Theory]
    [InlineData(true, 148, 92, 100, "women")] // a short woman
    [InlineData(true, 160, 76, 85, "women")]
    [InlineData(true, 128, 74, 85, "kids")]
    [InlineData(true, 146, 73, 78, "kids")]
    [InlineData(false, 155, 78, 84, "kids")] // a boy
    [InlineData(false, 160, 96, 98, "men")]
    [InlineData(false, 178, 80, 84, "men")]
    [InlineData(true, 145, 0, 0, "kids")] // only the height is known
    [InlineData(true, 155, 0, 0, "women")]
    public void TheGirthsTellAShortAdultFromAChild(bool female, double height, double chest, double hip, string audience)
    {
        var person = new Person { Name = "X", Female = female, Values = { ["height"] = height } };
        if (chest > 0) (person.Values["chest"], person.Values["hip"]) = (chest, hip);
        Assert.Equal(audience, ProjectTemplates.ForPerson(false, person).Audience);
    }

    [Fact]
    public void EverySizeOfTheTablesIsTakenForWhatItIs()
    {
        foreach (var (table, female) in new[] { (SizeTables.Women, true), (SizeTables.Men, false) })
            foreach (var size in SizeTables.SizesOf(table))
                Assert.Equal(table, ProjectTemplates.ForPerson(false, new Person { Name = "X", Female = female, Values = new(SizeTables.Values(table, size)) }).Audience);
        foreach (var size in SizeTables.SizesOf(SizeTables.Children).Where(s => int.Parse(s) <= 152))
            foreach (var female in new[] { true, false })
                Assert.Equal("kids", ProjectTemplates.ForPerson(false, new Person { Name = "X", Female = female, Values = new(SizeTables.Values(SizeTables.Children, size)) }).Audience);
    }
}
