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
}
