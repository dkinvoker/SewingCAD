using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class EditorView : UserControl
{
    public EditorView()
    {
        InitializeComponent();
        // a click anywhere on a seam card (also in its boxes) shows that seam on the canvas
        SeamList.AddHandler(PointerPressedEvent, OnSeamCardPressed, RoutingStrategies.Tunnel);
    }

    private void OnSeamCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is EditorViewModel vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<Border>(true, b => b.DataContext is SeamRow) is { DataContext: SeamRow row })
            vm.HighlightSeam(row.Model.Id);
    }

    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.ZoomToFit();
    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(0.8);

    private void OnIssueClick(object? sender, RoutedEventArgs e) => IssuesButton.Flyout?.Hide();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_seamSource != null) _seamSource.SeamShown -= OnSeamShown;
        _seamSource = DataContext as EditorViewModel;
        if (_seamSource != null) _seamSource.SeamShown += OnSeamShown;
    }

    private EditorViewModel? _seamSource;

    private void OnSeamShown(object? sender, SeamRow row) =>
        // the tab may have to be laid out first
        Dispatcher.UIThread.Post(() => SeamList.ContainerFromItem(row)?.BringIntoView(), DispatcherPriority.Background);

    private void OnPointFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PointRow row } && DataContext is EditorViewModel vm)
            vm.SelectedPointName = row.Name;
    }
}
