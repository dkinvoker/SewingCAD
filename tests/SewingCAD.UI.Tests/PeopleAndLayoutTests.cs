using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.Controls;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.App.Views;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.UI.Tests;

public class PeopleAndLayoutTests
{
    private static void Pump()
    {
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
    }

    private static (MainWindow Window, MainViewModel Vm) Open(string lang = "en", int width = 1440, int height = 900, string? settings = null)
    {
        var vm = new MainViewModel(new FakeDialogs(), settings ?? Screenshots.TempSettings()) { Language = lang };
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static void Close(MainWindow window, MainViewModel vm)
    {
        if (vm.Editor is { } e) e.IsDirty = false;
        window.Close();
    }

    private static T Find<T>(Visual root, string name) where T : Control => UiTests.Find<T>(root, name);

    private static void Type(PeopleViewModel people, string measurement, string text) =>
        people.Fields.Single(f => f.Key == measurement).Text = text;

    // ------------------------------------------------------------------ people

    [AvaloniaFact]
    public void TypedMeasurementsStayOutOfProjectsUntilAPersonIsApplied()
    {
        var settings = Screenshots.TempSettings();
        var (window, vm) = Open(settings: settings);
        try
        {
            UiTests.Click(Find<Button>(window, "PeopleButton"));
            var people = vm.PeoplePage!;
            UiTests.Click(Find<Button>(window, "AddPersonButton"));
            var name = Find<TextBox>(window, "PersonNameBox");
            name.Focus();
            name.Text = "Ania";
            var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "ValueBox").ToList();
            Assert.Equal(15, boxes.Count);
            var waist = boxes.Single(b => ((PersonFieldRow)b.DataContext!).Key == "waist");
            waist.Focus();
            Pump();
            Assert.Equal("waist", Find<BodyDiagram>(window, "Diagram").Measurement);
            Assert.Equal(Loc.T("How_waist"), Find<TextBlock>(window, "CurrentHow").Text);
            waist.Text = "68,5";
            // implausible values are kept but pointed out, impossible ones are not stored
            var hip = boxes.Single(b => ((PersonFieldRow)b.DataContext!).Key == "hip");
            hip.Focus();
            hip.Text = "960";
            var neck = boxes.Single(b => ((PersonFieldRow)b.DataContext!).Key == "neck");
            neck.Focus();
            Pump();
            Assert.Contains("unusual", ((PersonFieldRow)hip.DataContext!).Problem);
            neck.Text = "-4";
            waist.Focus();
            Pump();
            Assert.True(((PersonFieldRow)neck.DataContext!).HasProblem);
            UiTests.Click(Find<Button>(window, "PeopleDoneButton"));
            Assert.Null(vm.PeoplePage);

            var saved = PeopleLibrary.Load(PeopleLibrary.PathFor(settings)).People.Single();
            Assert.Equal("Ania", saved.Name);
            Assert.Equal(68.5, saved.Values["waist"]);
            Assert.False(saved.Values.ContainsKey("neck"));
            Assert.DoesNotContain("Ania", File.ReadAllText(settings));
            vm.OpenSample("womens-a-line-skirt");
            Assert.DoesNotContain("Ania", ProjectSerializer.Serialize(vm.Editor!.Project));
        }
        finally { Close(window, vm); }
    }

    [AvaloniaFact]
    public void SewForMeOnASampleDraftsItForTheOnlyPerson()
    {
        var settings = Screenshots.TempSettings();
        var library = PeopleLibrary.Load(PeopleLibrary.PathFor(settings));
        library.People.Add(new Person { Name = "Ania", Values = { ["waist"] = 68, ["hip"] = 96 } });
        library.Save();
        var (window, vm) = Open("pl", settings: settings);
        try
        {
            var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SewForMeButton"
                && b.DataContext is StartViewModel.SampleItem { Info.Id: "womens-a-line-skirt" });
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Pump();
            var editor = vm.Editor!;
            Assert.Equal("Ania", editor.Project.ActiveProfile);
            Assert.Equal(68, editor.Evaluated.Values["talia"]);
            Assert.Equal("female", editor.Project.Preview.Mannequin);
            Assert.Equal("Ania", editor.SewingFor);
            editor.SideTabIndex = 1;
            Pump();
            Assert.Equal("Ania", Find<ComboBox>(window, "PersonCombo").SelectedItem);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Obwód talii" && t.IsEffectivelyVisible);
            editor.Undo();
            Assert.Equal("", editor.Project.ActiveProfile);
        }
        finally { Close(window, vm); }
    }

    [AvaloniaFact]
    public void SewForMeWithNobodySavedOpensTheFormAndGoesOn()
    {
        var (window, vm) = Open();
        try
        {
            vm.SewSample("mens-shirt", null);
            Pump();
            var people = vm.PeoplePage!;
            Assert.False(people.CanSew);
            Type(people, "chest", "104");
            Assert.True(people.CanSew);
            Pump();
            UiTests.Click(Find<Button>(window, "SewButton"));
            Assert.Null(vm.PeoplePage);
            Assert.Equal(104, vm.Editor!.Evaluated.Values["chest"]);
        }
        finally { Close(window, vm); }
    }

    [AvaloniaFact]
    public void SomebodyAddedAndLeftEmptyIsNotKept()
    {
        var (window, vm) = Open();
        vm.ShowPeople();
        vm.PeoplePage!.AddCommand.Execute(null);
        vm.PeoplePage!.CloseCommand.Execute(null);
        Assert.Empty(vm.People.People);
        Close(window, vm);
    }

    // ------------------------------------------------------------------ hint, shortcuts, accessibility

    [AvaloniaFact]
    public void CanvasHintIsOneLineAndCanBeSwitchedOffForGood()
    {
        var settings = Screenshots.TempSettings();
        var (window, vm) = Open("pl", 1000, 640, settings);
        vm.OpenSample("mens-shirt");
        Pump();
        var hint = Find<Border>(window, "ToolHintBorder");
        Assert.True(hint.IsVisible);
        Assert.InRange(hint.Bounds.Height, 1, 32);
        UiTests.Click(Find<Button>(window, "HintToggle"));
        Assert.False(hint.IsVisible);
        Close(window, vm);
        Assert.False(AppSettings.Load(settings).ShowCanvasHint);
    }

    [AvaloniaFact]
    public void ToolKeysWorkWithoutClickingTheCanvasButNotWhileTyping()
    {
        var (window, vm) = Open();
        try
        {
            vm.OpenSample("mens-shirt");
            Pump();
            var editor = vm.Editor!;
            Assert.IsType<PatternCanvas>(window.FocusManager!.GetFocusedElement());

            Find<Button>(window, "AddPieceButton").Focus();
            window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
            Assert.Equal(EditorTool.Measure, editor.Tool);

            Find<TextBox>(window, "PieceNameBox").Focus();
            window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
            Assert.Equal(EditorTool.Measure, editor.Tool);

            editor.SelectedTabIndex = 3;
            Pump();
            window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
            Assert.Equal(EditorTool.Measure, editor.Tool);

            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Pump();
            Assert.True(Find<Border>(window, "Shortcuts").IsVisible);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(vm.ShowShortcuts);
        }
        finally { Close(window, vm); }
    }

    [AvaloniaFact]
    public void IconButtonsHaveNamesAndSmallButtonsAreBigEnough()
    {
        var (window, vm) = Open("pl");
        try
        {
            vm.OpenSample("mens-shirt");
            for (var side = 0; side < 5; side++)
            {
                vm.Editor!.SideTabIndex = side;
                Pump();
                foreach (var b in window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent == null))
                {
                    var wordless = b.Content is Icon || b.Content is string { Length: <= 1 };
                    if (wordless) Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(b)), $"{b.Name} {b.Content} has no name");
                    if (b.Content is "✕" || b.Content is Icon)
                        Assert.True(b.Bounds is { Width: >= 28, Height: >= 28 }, $"{AutomationProperties.GetName(b)}: {b.Bounds.Size}");
                }
            }
        }
        finally { Close(window, vm); }
    }

    // ------------------------------------------------------------------ nothing is cut off on small screens

    [AvaloniaTheory]
    [InlineData(1000, 640, "pl")]
    [InlineData(1000, 640, "en")]
    [InlineData(1280, 720, "pl")]
    [InlineData(1280, 720, "en")]
    public void NoControlIsClipped(int width, int height, string lang)
    {
        GarmentView.Synchronous = true;
        var (window, vm) = Open(lang, width, height);
        var problems = new List<string>();
        void Check(string screen)
        {
            Pump();
            using (window.CaptureRenderedFrame()) { }
            problems.AddRange(Clipped(window).Select(p => screen + ": " + p));
        }
        try
        {
            Check("start");
            vm.ShowPeople();
            vm.PeoplePage!.AddCommand.Execute(null);
            Type(vm.PeoplePage!, "waist", "960");
            foreach (var f in vm.PeoplePage!.Fields) f.Validate();
            Check("people");
            vm.PeoplePage!.CloseCommand.Execute(null);
            vm.ToggleShortcuts();
            Check("shortcuts");
            vm.ToggleShortcuts();
            vm.OpenSample("mens-shirt");
            var editor = vm.Editor!;
            for (var i = 0; i < 5; i++)
            {
                editor.SideTabIndex = i;
                Check("side" + i);
            }
            editor.SideTabIndex = 0;
            editor.SelectedEdgeIndex = 0;
            Check("edge selected");
            editor.Tool = EditorTool.Slash;
            Check("slash");
            editor.Tool = EditorTool.Select;
            editor.SelectPoints(editor.CurrentPiece!.Points.Take(3).Select(p => p.Name));
            Check("points selected");
            editor.ShowPieceProperties = false;
            Check("properties hidden");
            Assert.False(Find<Border>(window, "PiecePanel").IsVisible);
            editor.ShowPieceProperties = true;
            for (var tab = 1; tab < 4; tab++)
            {
                editor.SelectedTabIndex = tab;
                Check("tab" + tab);
            }
        }
        finally
        {
            Close(window, vm);
            GarmentView.Synchronous = false;
        }
        Assert.True(problems.Count == 0, $"{problems.Count} clipped:\n" + string.Join("\n", problems.Distinct().Take(40)));
    }

    /// <summary>
    /// Controls and texts that stick out of the window or of a panel around them, or whose words do not fit. What scrolls
    /// may be out of view in the direction it scrolls.
    /// </summary>
    private static IEnumerable<string> Clipped(Window window)
    {
        foreach (var control in window.GetVisualDescendants().OfType<Control>())
        {
            if (control is not (Button or TextBox or ComboBox or ToggleButton or Slider or ListBox or TabItem or TextBlock or NumericUpDown or ScrollViewer)) continue;
            // parts of a control's own template are looked after by the theme
            if (!control.IsEffectivelyVisible || control.TemplatedParent != null) continue;
            var what = $"{control.GetType().Name} {control.Name} '{(control as TextBlock)?.Text ?? (control as ContentControl)?.Content as string ?? AutomationProperties.GetName(control)}'";
            if (control is TextBlock { Text.Length: > 0, TextTrimming: var trimming } text && trimming == TextTrimming.None
                && text.TextLayout.Width > text.Bounds.Width - text.Padding.Left - text.Padding.Right + 1.5)
                yield return $"{what} needs {text.TextLayout.Width:0} px, has {text.Bounds.Width:0}";
            var rect = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
            bool x = true, y = true;
            foreach (var parent in control.GetVisualAncestors().OfType<Control>())
            {
                var outer = parent == window
                    ? new Rect(window.ClientSize)
                    : new Rect(parent.Bounds.Size).TransformToAABB(parent.TransformToVisual(window)!.Value);
                var viewport = parent is Avalonia.Controls.Presenters.ScrollContentPresenter;
                if (viewport)
                {
                    // from here on only the viewport counts; the ScrollViewer itself is checked on its own
                    var scroll = parent.FindAncestorOfType<ScrollViewer>()!;
                    if (scroll.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled) x = false;
                    if (scroll.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled) y = false;
                }
                else if (parent is not (Panel or Border or UserControl or Window)) continue;
                if (x && (rect.Left < outer.Left - 1.5 || rect.Right > outer.Right + 1.5) || y && (rect.Top < outer.Top - 1.5 || rect.Bottom > outer.Bottom + 1.5))
                {
                    yield return $"{what} [{rect}] outside {parent.GetType().Name} {parent.Name} [{outer}]";
                    break;
                }
                if (viewport) break;
            }
        }
    }
}
