using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

/// <summary>The bar of the photo tool: scale, angle, strength and lock.</summary>
public partial class UnderlayTools : UserControl
{
    private EditorViewModel? _editor;

    public UnderlayTools() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor != null) _editor.UnderlayMarked -= OnMarked;
        _editor = DataContext as EditorViewModel;
        if (_editor != null) _editor.UnderlayMarked += OnMarked;
    }

    /// <summary>Both ends are clicked: the distance can be typed straight away.</summary>
    private void OnMarked(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            PhotoDistanceBox.Focus();
            PhotoDistanceBox.SelectAll();
        });

    private void OnDistanceKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _editor?.ScaleUnderlay();
        e.Handled = true;
    }
}
