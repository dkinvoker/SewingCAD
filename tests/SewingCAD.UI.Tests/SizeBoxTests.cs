using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SewingCAD.Core.IO;
using static SewingCAD.UI.Tests.UiTests;

namespace SewingCAD.UI.Tests;

/// <summary>The box "Wymiary:" always names the size or person the pattern is drawn for.</summary>
public class SizeBoxTests
{
    [AvaloniaFact]
    public void SizeBoxFollowsEveryChange()
    {
        var (window, vm, _) = Open("pl");
        vm.People.People.Add(new Person { Name = "Ania", Values = { ["waist"] = 68, ["hip"] = 96, ["chest"] = 90 } });
        vm.OpenSample("womens-a-line-skirt");
        var ed = vm.Editor!;
        Dispatcher.UIThread.RunJobs();
        var box = Find<ComboBox>(window, "ProfileCombo");
        var wrong = new List<string>();
        void Check(string after)
        {
            Dispatcher.UIThread.RunJobs();
            if (box.SelectedItem as string != ed.ActiveProfile || ed.Project.ActiveProfile.Length > 0 && ed.ActiveProfile != ed.Project.ActiveProfile)
                wrong.Add($"{after}: shows '{box.SelectedItem}', active '{ed.ActiveProfile}'");
        }
        Check("opening");
        var size = ed.Project.Profiles[1].Name;
        box.SelectedItem = size;
        Check("choosing a size");
        Assert.Equal(size, ed.Project.ActiveProfile);
        ed.Variables[0].Formula = "61";
        Check("an edit");
        ed.Undo();
        Check("undo");
        ed.ApplyPerson(vm.People.People[0]);
        Check("a person");
        Assert.Equal("Ania", ed.Project.ActiveProfile);
        ed.Variables[0].Formula = "63";
        Check("an edit for a person");
        ed.ThreadColor = "#123456";
        Check("another edit");
        ed.Undo();
        ed.Undo();
        Check("undo for a person");
        ed.Undo();
        Check("undoing the person");
        ed.Redo();
        Check("redo");
        vm.Language = "en";
        Check("English");
        ed.ActiveProfile = ed.L["DefaultMeasurements"];
        Check("default");
        vm.Language = "pl";
        Check("Polish");
        ed.RemoveActiveProfileCommand.Execute(null);
        ed.ActiveProfile = size;
        ed.RemoveActiveProfileCommand.Execute(null);
        Check("removing the size");
        ed.NewProfileName = "Ola";
        ed.AddProfileCommand.Execute(null);
        Check("a new size");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        ed.IsDirty = false;
        window.Close();
    }
}
