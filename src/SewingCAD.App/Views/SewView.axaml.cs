using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

/// <summary>"Szyję to": one step per screen, turned with the keys.</summary>
public partial class SewView : UserControl
{
    private TopLevel? _topLevel;

    public SewView()
    {
        InitializeComponent();
        // after a click the keys must turn pages again, not press that button once more
        AddHandler(PointerReleasedEvent, (_, _) => Dispatcher.UIThread.Post(() => Focus()), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() => Focus());
        if (DataContext is EditorViewModel vm) vm.PropertyChanged += OnEditorChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnKey);
        _topLevel = null;
        if (DataContext is EditorViewModel vm) vm.PropertyChanged -= OnEditorChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnEditorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // a new step starts at its top
        if (e.PropertyName == nameof(EditorViewModel.SelectedStep)) SewScroll.Offset = default;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || !IsEffectivelyVisible || DataContext is not EditorViewModel vm) return;
        // "My measurements" or the shortcut list lie on top
        if (vm.Main.HasOverlay) return;
        var source = e.Source as Visual;
        switch (e.Key)
        {
            case Key.Right or Key.PageDown:
                vm.SewNext();
                break;
            case Key.Left or Key.PageUp:
                vm.SewPrevious();
                break;
            case Key.Down:
                SewScroll.Offset = SewScroll.Offset.WithY(SewScroll.Offset.Y + 80);
                break;
            case Key.Up:
                SewScroll.Offset = SewScroll.Offset.WithY(Math.Max(0, SewScroll.Offset.Y - 80));
                break;
            case Key.Escape:
                vm.StopSewing();
                break;
            // a focused button or box keeps its own Enter and space
            case Key.Enter when source?.FindAncestorOfType<Button>(true) == null:
                vm.DoneAndNext();
                break;
            case Key.Space when source?.FindAncestorOfType<Button>(true) == null:
                vm.IsCurrentStepDone = !vm.IsCurrentStepDone;
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
