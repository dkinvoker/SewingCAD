using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public sealed class InstructionDraftTests
{
    [Fact]
    public void EverySampleGetsAStepForEachSeam()
    {
        foreach (var sample in SampleLibrary.List())
        foreach (var pl in new[] { true, false })
        {
            var p = SampleLibrary.Load(sample.Id);
            var count = InstructionDraft.Apply(p, pl, replace: true);
            Assert.Equal(count, p.Instructions.Count);
            Assert.Equal(p.Seams.Select(s => s.Id).Order(), p.Instructions.SelectMany(s => s.Seams).Order());
            Assert.All(p.Instructions, s =>
            {
                Assert.NotEmpty(s.Title);
                Assert.NotEmpty(s.Body);
                Assert.All(s.Pieces, id => Assert.NotNull(p.FindPiece(id)));
                if (s.Seams.Count > 0) Assert.NotEmpty(s.Figures);
            });
            Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        }
    }

    [Fact]
    public void StepsFollowTheSeamsAndExistingOnesAreKept()
    {
        var p = SampleLibrary.Load("mens-shirt");
        Assert.Throws<EditException>(() => InstructionDraft.Apply(p, true));
        p.Instructions.Clear();
        InstructionDraft.Apply(p, true);
        Assert.Equal("Krojenie", p.Instructions[0].Title);
        Assert.Contains(FigureKinds.Cutting, p.Instructions[0].Figures.Select(f => f.Kind));
        Assert.Equal("Wykończenie", p.Instructions[^1].Title);
        var sewn = p.Instructions.SelectMany(s => s.Seams).ToList();
        Assert.Equal(p.Seams.GroupBy(s => s.Name).SelectMany(g => g).Select(s => s.Id), sewn);
    }

    [Fact]
    public void AnEmptyProjectIsRefused() => Assert.Throws<EditException>(() => InstructionDraft.Apply(ProjectTemplates.Blank(true), true));
}
