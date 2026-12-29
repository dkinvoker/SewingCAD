using Avalonia.Controls;
using Avalonia.Data;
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
        AddHandler(KeyDownEvent, OnBoxKeyDown);
        AddHandler(LostFocusEvent, (_, e) =>
        {
            // the binding has written the text; when the model refused it the box must show the old value again
            if (e.Source is TextBox box) TextBinding(box)?.UpdateTarget();
        });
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
        if (_editor != null)
        {
            _editor.SeamShown -= OnSeamShown;
            _editor.CommitRequested -= OnCommitRequested;
        }
        _editor = DataContext as EditorViewModel;
        if (_editor == null) return;
        _editor.SeamShown += OnSeamShown;
        _editor.CommitRequested += OnCommitRequested;
    }

    private EditorViewModel? _editor;

    // ---- text boxes write to the model when they lose focus, on Enter, and when the view model asks for it

    private static BindingExpressionBase? TextBinding(TextBox box) =>
        // boxes inside other controls (NumericUpDown) are looked after by those
        box.TemplatedParent == null && !box.IsReadOnly ? BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty) : null;

    private static void Commit(TextBox box)
    {
        TextBinding(box)?.UpdateSource();
        TextBinding(box)?.UpdateTarget();
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Source is not TextBox { AcceptsReturn: false } box || TextBinding(box) == null) return;
        Commit(box);
        Dispatcher.UIThread.Post(box.SelectAll); // once the box shows the new text
        e.Handled = true;
    }

    private void OnCommitRequested(object? sender, EventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox box && this.IsVisualAncestorOf(box)) Commit(box);
    }

    private void OnSeamShown(object? sender, SeamRow row) =>
        // the tab may have to be laid out first
        Dispatcher.UIThread.Post(() => SeamList.ContainerFromItem(row)?.BringIntoView(), DispatcherPriority.Background);

    private void OnPointFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PointRow row } && DataContext is EditorViewModel vm)
            vm.SelectedPointName = row.Name;
    }
}
