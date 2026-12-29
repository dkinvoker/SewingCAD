using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || DataContext is not StartViewModel { ShowSettings: true } vm) return;
            vm.ShowSettings = false;
            e.Handled = true;
        };
    }

    /// <summary>With several people saved, "Sew for me" asks for whom.</summary>
    private void OnSewForMe(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StartViewModel.SampleItem item } button || DataContext is not StartViewModel vm) return;
        var people = vm.Main.People.People.Where(p => p.Values.Count > 0).ToList();
        if (people.Count < 2)
        {
            item.SewForMeCommand.Execute(null);
            return;
        }
        var menu = new MenuFlyout();
        foreach (var person in people)
        {
            var entry = new MenuItem { Header = person.Name.Replace("_", "__") };
            entry.Click += (_, _) => vm.Main.SewSample(item.Info.Id, person);
            menu.Items.Add(entry);
        }
        menu.ShowAt(button);
    }
}
