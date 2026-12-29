using Avalonia.Controls;
using Avalonia.Interactivity;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
        // the settings column gives way on a narrow window
        SizeChanged += (_, e) => StartGrid.ColumnDefinitions[1].Width = new GridLength(e.NewSize.Width < 1150 ? 300 : 380);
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
