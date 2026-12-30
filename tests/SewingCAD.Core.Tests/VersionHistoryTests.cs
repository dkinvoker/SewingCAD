using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

/// <summary>Undo steps, saved versions and the photo under the drawing.</summary>
public sealed class VersionHistoryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sewingcad-history").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private static byte[] Picture(int width = 40, int height = 20, byte shade = 90)
    {
        var image = new RasterImage(width, height);
        for (var i = 0; i < image.Pixels.Length; i++) image.Pixels[i] = (byte)(i % 4 == 3 ? 255 : shade);
        return image.ToPng();
    }

    [Fact]
    public void UndoStepsShareTheirPictures()
    {
        var p = SampleLibrary.Load("mens-shirt");
        // 4 MB of picture data
        p.Images.Add(new ProjectImage { Id = "big", Width = 10, Height = 10, Data = new string('A', 4_000_000) });
        var stack = new SnapshotStack();
        for (var i = 0; i < 100; i++)
        {
            p.Name = "step " + i;
            stack.Push(ProjectSnapshot.Take(p));
        }
        Assert.Equal(100, stack.Count);
        Assert.True(stack.Bytes < 60_000_000, $"{stack.Bytes / 1e6:0} MB");
        var back = stack.Pop().Restore();
        Assert.Equal("step 99", back.Name);
        Assert.Same(p.FindImage("big")!.Data, back.FindImage("big")!.Data);
        // the file still holds the picture
        Assert.Contains("AAAAAAAA", ProjectSerializer.Serialize(back));
        Assert.Same(p.FindImage("big")!.Data, ProjectSerializer.Clone(p).FindImage("big")!.Data);
    }

    [Fact]
    public void OldUndoStepsGoWhenTheyTakeTooMuchMemory()
    {
        var p = new Project();
        var stack = new SnapshotStack(maxSteps: 50, maxBytes: 10_000_000);
        for (var i = 0; i < 80; i++)
        {
            // another picture each time: nothing to share
            p.Images = [new ProjectImage { Id = "a", Data = new string((char)('A' + i % 26), 1_000_000) }];
            stack.Push(ProjectSnapshot.Take(p));
            Assert.True(stack.Bytes <= 10_000_000);
        }
        Assert.InRange(stack.Count, 3, 5);
        p.Images = [new ProjectImage { Id = "a", Data = new string('x', 9_000_000) }];
        stack.Push(ProjectSnapshot.Take(p));
        Assert.Equal(1, stack.Count);
        p.Images = [];
        for (var i = 0; i < 80; i++) stack.Push(ProjectSnapshot.Take(p));
        Assert.Equal(50, stack.Count);
    }

    [Fact]
    public void KeepsTheLastTwentyVersionsAndEachPictureOnce()
    {
        var history = new VersionHistory(_dir);
        var path = Path.Combine(_dir, "coat.swcad");
        var p = SampleLibrary.Load("mens-shirt");
        var first = ProjectEditor.AddImage(p, Picture(shade: 10), "first");
        var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 25; i++)
        {
            if (i == 3)
            {
                p.Images.Clear();
                ProjectEditor.AddImage(p, Picture(shade: 200), "second");
            }
            p.Name = "v" + i;
            Assert.True(history.Add(path, p, start.AddMinutes(i)));
            Assert.True(history.Add(path, p, start.AddMinutes(i).AddSeconds(5))); // the same again is no new version
        }
        var versions = history.List(path);
        Assert.Equal(20, versions.Count);
        Assert.Equal(start.AddMinutes(24), versions[0].SavedAt);
        Assert.Equal("v24", history.Load(versions[0]).Name);
        var oldest = history.Load(versions[^1]);
        Assert.Equal("v5", oldest.Name);
        Assert.True(ProjectSnapshot.Take(p).Pictures[0] == oldest.Images[0].Data);
        // the first picture is in no version any more
        Assert.Single(Directory.GetFiles(_dir, "*.img", SearchOption.AllDirectories));
        Assert.DoesNotContain(first.Data, ProjectSerializer.Serialize(oldest));
        var size = new DirectoryInfo(_dir).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        Assert.True(size < 20 * ProjectSerializer.Serialize(p).Length / 5, $"{size} bytes");
        Assert.Empty(history.List(Path.Combine(_dir, "other.swcad")));
    }

    [Fact]
    public void TwoSavesInOneMillisecondAreTwoVersions()
    {
        var history = new VersionHistory(_dir);
        var path = Path.Combine(_dir, "quick.swcad");
        var time = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        var p = new Project { Name = "first" };
        Assert.True(history.Add(path, p, time.AddTicks(100)));
        p.Name = "second";
        Assert.True(history.Add(path, p, time.AddTicks(900)));
        Assert.Equal(["second", "first"], history.List(path).Select(v => history.Load(v).Name));
    }

    [Fact]
    public void ScaleComesFromTwoPointsOfThePhoto()
    {
        var p = ProjectTemplates.Blank(false);
        var u = ProjectEditor.SetUnderlay(p, Picture(400, 200), "old pattern", new Vec2(50, 40), 80);
        var image = p.FindImage(u.ImageId)!;
        Assert.Equal(0.2, u.Scale, 6);
        var (a, b) = (new Vec2(100, 50), new Vec2(200, 50));
        var before = u.ToCanvas(image, a);
        ProjectEditor.ScaleUnderlay(p, a, b, 5);
        Assert.Equal(5, Vec2.Distance(u.ToCanvas(image, a), u.ToCanvas(image, b)), 6);
        Assert.True(Vec2.Distance(before, u.ToCanvas(image, a)) < 0.002);

        // a line that is 3 degrees off becomes upright
        ProjectEditor.TurnUnderlay(p, 93);
        ProjectEditor.StraightenUnderlay(p, a, b);
        Assert.Equal(90, u.Rotation, 2);
        Assert.Equal(u.ToCanvas(image, a).X, u.ToCanvas(image, b).X, 3);
        var back = u.ToPicture(image, u.ToCanvas(image, new Vec2(33, 44)));
        Assert.Equal((33, 44), (Math.Round(back.X, 6), Math.Round(back.Y, 6)));

        u.Locked = true;
        Assert.Throws<EditException>(() => ProjectEditor.MoveUnderlay(p, 1, 1));
        Assert.Throws<EditException>(() => ProjectEditor.ScaleUnderlay(p, a, b, 9));
        u.Locked = false;
        Assert.Throws<EditException>(() => ProjectEditor.ScaleUnderlay(p, a, a, 9));
        Assert.Throws<EditException>(() => ProjectEditor.ScaleUnderlay(p, a, b, 0));

        ProjectEditor.RemoveUnusedImages(p);
        Assert.NotNull(p.FindImage(u.ImageId));
        ProjectEditor.RemoveUnderlay(p);
        Assert.Empty(p.Images);
        Assert.DoesNotContain("underlay", ProjectSerializer.Serialize(p));
    }

    [Fact]
    public void ThePhotoIsNeitherPrintedNorSewn()
    {
        var p = SampleLibrary.Load("womens-a-line-skirt");
        string Print() => SvgExporter.ToSvg(PatternRenderer.Render(ProjectEvaluator.Evaluate(p), new RenderOptions()));
        var (print, drape) = (Print(), GarmentDrape.CacheKey(p));
        ProjectEditor.SetUnderlay(p, Picture(), "photo", new Vec2(10, 10));
        Assert.Equal(print, Print());
        Assert.Equal(drape, GarmentDrape.CacheKey(p));
        var read = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        Assert.Equal(p.Underlay!.Scale, read.Underlay!.Scale);
        // a photo whose picture is gone does not keep the file from opening
        read.Images.Clear();
        Assert.Null(ProjectSerializer.Deserialize(ProjectSerializer.Serialize(read)).Underlay);
    }

    private string Saved(VersionHistory history, Project p, string name, string? id, string? from = null)
    {
        var path = Path.Combine(_dir, name);
        p.Id = history.Claim(path, id, from);
        ProjectSerializer.Save(p, path);
        Assert.True(history.Add(path, p, id: p.Id));
        return path;
    }

    [Fact]
    public void VersionsStayWithARenamedFileAndACopyGoesItsOwnWay()
    {
        var history = new VersionHistory(Path.Combine(_dir, "history"));
        var p = new Project { Name = "one" };
        ProjectEditor.AddImage(p, Picture(), "photo");
        var a = Saved(history, p, "a.swcad", null);
        var id = p.Id!;
        Assert.Equal(id, ProjectSerializer.ReadId(a));

        // renamed outside SewingCAD
        var b = Path.Combine(_dir, "b.swcad");
        File.Move(a, b);
        Assert.Single(history.List(b, id));
        p.Name = "two";
        Saved(history, p, "b.swcad", id, b);
        Assert.Equal(id, p.Id);
        Assert.Equal(["two", "one"], history.List(b, id).Select(v => history.Load(v).Name));

        // "save as": the copy knows what was before, and the original does not hear of it
        p.Name = "three";
        var c = Saved(history, p, "c.swcad", id, b);
        Assert.NotEqual(id, p.Id);
        Assert.Equal(["three", "two", "one"], history.List(c, p.Id).Select(v => history.Load(v).Name));
        Assert.Equal(2, history.List(b, id).Count);
        Assert.Single(history.Load(history.List(c, p.Id)[^1]).Images);
        // a file whose id got lost is known by its place
        Assert.Equal(3, history.List(c).Count);
    }

    [Fact]
    public void VersionsKeptByPathMoveToTheId()
    {
        var history = new VersionHistory(Path.Combine(_dir, "history"));
        var a = Path.Combine(_dir, "a.swcad");
        var p = new Project { Name = "old" };
        ProjectSerializer.Save(p, a);
        Assert.True(history.Add(a, p));
        // saved under another name first: both have them
        var copy = new Project { Name = "copy" };
        var b = Saved(history, copy, "b.swcad", null, a);
        Assert.Equal(2, history.List(b, copy.Id).Count);
        Assert.Single(history.List(a));
        p.Name = "new";
        Saved(history, p, "a.swcad", null, a);
        Assert.Equal(["new", "old"], history.List(a, p.Id).Select(v => history.Load(v).Name));
    }

    [Fact]
    public void TheIdIsNoPartOfAState()
    {
        var p = new Project { Name = "x" };
        var before = ProjectSnapshot.Take(p);
        p.Id = "abc";
        Assert.Equal(before, ProjectSnapshot.Take(p));
        Assert.Null(before.Restore().Id);
        Assert.DoesNotContain("\"id\": null", ProjectSerializer.Serialize(before.Restore()));
    }

    [Fact]
    public void AnotherJsonFileIsNoProject()
    {
        var file = Path.Combine(_dir, "package.json");
        File.WriteAllText(file, "{\"name\":\"x\",\"version\":\"1\"}");
        Assert.Throws<InvalidDataException>(() => ProjectSerializer.Load(file));
    }

    [Fact]
    public void ADamagedPngIsLeftOutOfThePrint()
    {
        var png = Picture(200, 200);
        for (var i = 60; i < png.Length - 20; i++) png[i] = 0x55;
        Assert.Null(ImageCodec.DecodePng(png));
        png = Picture();
        png[33] = 0xFF; // a chunk of negative length
        Assert.Null(ImageCodec.DecodePng(png));
        var image = new ProjectImage { Id = "a", Data = Convert.ToBase64String(png) };
        Assert.Null(PdfImage.FromProjectImage(image));
    }

    /// <summary>The label of a piece and its grain line never cross on the picture agents look at.</summary>
    [Fact]
    public void TheLabelStandsBesideTheGrainLine()
    {
        var p = new Project { Name = "A", Materials = [new Material { Id = "m", Name = "Cotton", Color = "#FFFFFF" }] };
        p.Pieces.Add(new Piece
        {
            Id = "a", Name = "Coat front", MaterialId = "m", Grainline = ["G1", "G2"],
            Points = [new() { Name = "A", X = "0", Y = "0" }, new() { Name = "B", X = "40", Y = "0" }, new() { Name = "C", X = "40", Y = "60" }, new() { Name = "D", X = "0", Y = "60" },
                new() { Name = "G1", X = "20", Y = "10", IsConstruction = true }, new() { Name = "G2", X = "20", Y = "50", IsConstruction = true }],
            Outline = [new() { From = "A", To = "B" }, new() { From = "B", To = "C" }, new() { From = "C", To = "D" }, new() { From = "D", To = "A" }],
        });
        var ev = ProjectEvaluator.Evaluate(p);
        // the longest dark line upright in the middle is the grain line: no row of it has text next to it
        var image = PatternImage.Render(ev, 260, 340);
        bool Dark(int x, int y) => (image.Pixels[y * image.Width + x] & 0xFF) < 170;
        var column = Enumerable.Range(image.Width / 3, image.Width / 3).MaxBy(x => Enumerable.Range(0, image.Height).Count(y => Dark(x, y)));
        bool Near(int y, int side) => Enumerable.Range(3, 7).Any(d => Dark(column + side * d, y));
        var rows = Enumerable.Range(0, image.Height).Where(y => Dark(column, y)).ToList();
        var (top, bottom) = (rows.Min() + 60, rows.Max() - 60);
        Assert.True(bottom - top > 60, $"{top} {bottom}");
        for (var y = top; y < bottom; y++)
            Assert.False(Near(y, -1) && Near(y, 1), $"text across the grain line at {column}, {y}");
    }
}
