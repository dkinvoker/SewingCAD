using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

/// <summary>The print dialog over the editor. While it is open the keys are meant for it alone.</summary>
public partial class PrintView : UserControl
{
    public PrintView() => InitializeComponent();

    private TopLevel? _topLevel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() => PrintNowButton.Focus());
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnKey);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PrintViewModel vm) return;
        // an open list closes first
        if (e.Key == Key.Escape && !PaperCombo.IsDropDownOpen) vm.Close();
        else if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift) return;
        e.Handled = true;
    }
}
