using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.IO;

namespace SewingCAD.UI.Tests;

/// <summary>The start page gallery, saving over a file that changed, and numbers in the Polish UI.</summary>
public class GalleryTests
{
    private static void Pump()
    {
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Run <c>dotnet run -c Release --project tools/Thumbnails</c> after adding or removing a sample.</summary>
    [AvaloniaFact]
    public void EverySampleHasAThumbnail()
    {
        var ids = SampleLibrary.List().Select(s => s.Id).ToList();
        long total = 0;
        foreach (var id in ids)
        {
            var uri = StartViewModel.SampleItem.ThumbnailUri(id);
            Assert.True(AssetLoader.Exists(uri), $"no thumbnail of {id}: dotnet run -c Release --project tools/Thumbnails");
            using var stream = AssetLoader.Open(uri);
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            total += copy.Length;
            copy.Position = 0;
            using var picture = new Avalonia.Media.Imaging.Bitmap(copy);
            Assert.True(picture.PixelSize.Width >= 200);
        }
        Assert.True(total < 1_500_000, $"{total} bytes of thumbnails");
        Assert.Equal(ids.Count, AssetLoader.GetAssets(new Uri("avares://SewingCAD/Assets/Thumbs"), null).Count());
    }

    [AvaloniaFact]
    public void EnglishStartPageShowsAndOpensTheSamplesInEnglish()
    {
        var (window, vm, _) = UiTests.Open("en");
        var shirt = vm.Start.Samples.Single(s => s.Info.Id == "mens-shirt");
        Assert.Equal("Men's classic shirt", shirt.Name);
        Assert.False(shirt.InPolish);
        Assert.Contains("set_active_profile", vm.Start.SkillAndConfig);
        Assert.Contains("\"--mcp\"", vm.Start.SkillAndConfig);
        Screenshots.Save(window, "gallery-en");

        vm.OpenSample("mens-shirt");
        Assert.Equal("Men's classic shirt", Assert.IsType<EditorViewModel>(vm.Content).Project.Name);

        vm.Language = "pl";
        Assert.Equal("Koszula męska klasyczna", vm.Start.Samples.Single(s => s.Info.Id == "mens-shirt").Name);
        window.Close();
    }

    [AvaloniaFact]
    public void GalleryIsFilteredByCategorySearchAndDifficulty()
    {
        var (window, vm, _) = UiTests.Open("pl");
        var start = vm.Start;
        Assert.Equal(SampleLibrary.List().Count, start.VisibleSamples.Count);
        // every sample is under some chip besides "all"
        var seen = new HashSet<string>();
        foreach (var chip in start.Categories.Where(c => c.Key != "All"))
        {
            chip.SelectCommand.Execute(null);
            Assert.NotEmpty(start.VisibleSamples);
            seen.UnionWith(start.VisibleSamples.Select(s => s.Info.Id));
        }
        Assert.Equal(start.Samples.Count, seen.Count);

        start.Categories[0].SelectCommand.Execute(null);
        var box = UiTests.Find<TextBox>(window, "SampleSearch");
        box.Text = "spodnica";
        Pump();
        Assert.Contains(start.VisibleSamples, s => s.Info.Id == "womens-a-line-skirt");
        Assert.DoesNotContain(start.VisibleSamples, s => s.Info.Id == "mens-jeans");
        box.Text = "KOSZULA meska";
        Pump();
        Assert.Contains(start.VisibleSamples, s => s.Info.Id == "mens-shirt");

        box.Text = "";
        start.DifficultyIndex = 3;
        Assert.All(start.VisibleSamples, s => Assert.True(s.Info.Difficulty >= 4));
        Assert.NotEmpty(start.VisibleSamples);

        box.Text = "no such thing";
        Pump();
        Assert.True(start.NoMatches);
        start.ClearFiltersCommand.Execute(null);
        Assert.Equal(start.Samples.Count, start.VisibleSamples.Count);

        // chip labels and card categories follow the language, the chosen filter stays
        start.DifficultyIndex = 1;
        vm.Language = "en";
        Assert.Equal(1, start.DifficultyIndex);
        Assert.Equal("All", start.Categories[0].Label);
        Assert.Contains(start.VisibleSamples, s => s.Category == "Trousers");
        window.Close();
    }

    [AvaloniaFact]
    public async Task RecentProjectsShowTheirPiecesAndOnlyAFewAtFirst()
    {
        var (window, vm, dialogs) = UiTests.Open();
        var dir = Directory.CreateTempSubdirectory("sewingcad-recent").FullName;
        for (var i = 0; i < 6; i++)
        {
            var path = Path.Combine(dir, $"p{i}.swcad");
            ProjectSerializer.Save(SampleLibrary.Load("mens-tshirt"), path);
            vm.Settings.AddRecent(path, "P" + i);
        }
        vm.Start.Refresh();
        Pump();
        Assert.Equal(4, vm.Start.VisibleRecent.Count);
        Assert.NotEmpty(vm.Start.VisibleRecent[0].Outlines!);
        Assert.Contains(window.GetVisualDescendants().OfType<OutlineView>(), o => o.Outlines?.Count > 0);
        vm.Start.ToggleRecentCommand.Execute(null);
        Assert.Equal(6, vm.Start.VisibleRecent.Count);
        window.Close();
        Directory.Delete(dir, true);
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task SavingDoesNotOverwriteAFileChangedByAnotherProgram()
    {
        var (window, vm, _) = UiTests.Open();
        vm.NewProject().GetAwaiter().GetResult();
        var editor = vm.Editor!;
        var path = Path.Combine(Path.GetTempPath(), "swcad-conflict-" + Guid.NewGuid().ToString("N") + ".swcad");
        Assert.True(editor.SaveTo(path));
        void ChangeOutside(string name)
        {
            var other = ProjectSerializer.Load(path);
            other.Name = name;
            ProjectSerializer.Save(other, path);
        }

        editor.ProjectName = "Mine";
        ChangeOutside("Theirs");
        // saving notices by itself, without the file watcher having run
        Assert.False(await editor.Save());
        Assert.True(editor.HasDiskConflict);
        Assert.True(editor.IsDirty);
        Assert.Equal("Theirs", ProjectSerializer.Load(path).Name);
        Pump();
        Assert.True(UiTests.Find<Border>(window, "ConflictBar").IsVisible);

        editor.KeepMineCommand.Execute(null);
        Assert.False(editor.HasDiskConflict);
        Assert.True(await editor.Save());
        Assert.Equal("Mine", ProjectSerializer.Load(path).Name);

        editor.ProjectName = "Mine again";
        editor.ProjectName = "Mine once more";
        editor.Undo(); // still an unsaved change
        Assert.True(editor.CanRedo);
        ChangeOutside("Theirs again");
        editor.ReloadFromDisk();
        Assert.True(editor.HasDiskConflict);
        editor.LoadFromDiskCommand.Execute(null);
        Assert.Equal("Theirs again", editor.Project.Name);
        Assert.False(editor.IsDirty);
        Assert.False(editor.HasDiskConflict);
        Assert.False(editor.CanRedo);
        editor.Undo();
        Assert.Equal("Mine again", editor.Project.Name);
        editor.IsDirty = false;
        window.Close();
        File.Delete(path);
    }

    [AvaloniaFact]
    public void PolishNumbersHaveADecimalComma()
    {
        var (window, vm, _) = UiTests.Open("pl");
        try
        {
            vm.OpenSample("kids-rocket-tee");
            var editor = vm.Editor!;
            var row = editor.Measurements.First(m => m.Name == "szyja");
            row.Value = "30,5";
            Assert.Equal("30,5", row.Value);
            Assert.DoesNotContain(editor.Pieces, p => p.Summary.Contains('.'));
            Assert.Contains(editor.Pieces, p => p.Summary.Contains(','));
            // a child's pattern is not worn by "Male"
            Assert.Equal("Dziecięcy (chłopiec)", editor.MannequinChoices[editor.MannequinIndex]);
            vm.Language = "en";
            Assert.Equal("30.5", editor.Measurements.First(m => m.Model == row.Model).Value);
            Assert.Equal("Child (boy)", editor.MannequinChoices[editor.MannequinIndex]);
            editor.IsDirty = false;
        }
        finally
        {
            vm.Language = "en";
            window.Close();
        }
    }
}
