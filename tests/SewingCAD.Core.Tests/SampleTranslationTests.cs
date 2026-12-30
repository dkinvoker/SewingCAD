using System.Text.RegularExpressions;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;

namespace SewingCAD.Core.Tests;

/// <summary>The English companions of the samples (written by tools/SampleGenerator from tools/SampleGenerator/English).</summary>
public class SampleTranslationTests
{
    public static TheoryData<string> Samples => new(SampleLibrary.List().Select(s => s.Id));

    [Theory, MemberData(nameof(Samples))]
    public void EnglishSampleMissesNoTextAndKeepsNoPolishLetters(string id)
    {
        var translation = SampleLibrary.Translation(id);
        Assert.NotNull(translation);
        var missing = new List<string>();
        SampleTranslation.Visit(SampleLibrary.Load(id), s =>
        {
            if (s.Any(char.IsLetter) && !translation.Texts.ContainsKey(s)) missing.Add(s);
            return s;
        });
        Assert.Empty(missing);

        // the whole file: texts, names of variables and measurements, formulas
        var json = ProjectSerializer.Serialize(SampleLibrary.Load(id, "en"));
        Assert.Empty(Regex.Matches(Regex.Unescape(json), @"\S*[ąćęłńóśźżĄĆĘŁŃÓŚŹŻ]\S*").Select(m => m.Value));
    }

    [Theory, MemberData(nameof(Samples))]
    public void EnglishSampleHasTheGeometryOfThePolishOne(string id)
    {
        var pl = ProjectEvaluator.Evaluate(SampleLibrary.Load(id));
        var en = ProjectEvaluator.Evaluate(SampleLibrary.Load(id, "en"));
        Assert.Empty(en.AllErrors);
        Assert.Equal(pl.Pieces.SelectMany(p => p.CutLine), en.Pieces.SelectMany(p => p.CutLine));
    }

    [Fact]
    public void ListIsInTheLanguageAskedForAndKeepsTheCategoryKey()
    {
        var shirt = SampleLibrary.List("en").Single(s => s.Id == "mens-shirt");
        Assert.Equal("Men's classic shirt", shirt.Name);
        Assert.Equal("Shirts", shirt.CategoryName);
        Assert.Equal("Koszule", shirt.Category);
        Assert.True(shirt.Translated);
        Assert.Equal("Koszula męska klasyczna", SampleLibrary.List().Single(s => s.Id == "mens-shirt").Name);
        Assert.Contains("How much fabric to buy", SampleLibrary.Load("mens-shirt", "en").Description);
    }

    [Fact]
    public void ChildrensProjectStartsWithAChildAndKidsIsTheChildrensTable()
    {
        var p = ProjectTemplates.Blank(polish: false, "kids");
        Assert.Equal(128, p.Measurements.Single(m => m.Name == "height").Value);
        Assert.Equal(["104", "110"], SizeTables.Add(p, "kids", ["104", "110"]).Added);
    }
}
