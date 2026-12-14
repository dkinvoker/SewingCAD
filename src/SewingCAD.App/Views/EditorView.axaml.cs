using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class EditorView : UserControl
{
    public EditorView() => InitializeComponent();

    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.ZoomToFit();
    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(0.8);

    private void OnPointFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PointRow row } && DataContext is EditorViewModel vm)
            vm.SelectedPointName = row.Name;
    }
}
