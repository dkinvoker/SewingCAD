using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SewingCAD.App.Views;

/// <summary>The saved versions of the project, shown under the history button.</summary>
public partial class HistoryList : UserControl
{
    public HistoryList() => InitializeComponent();

    /// <summary>A version was chosen; the list can close.</summary>
    public event EventHandler? Restored;

    // the click comes before the command
    private void OnRestore(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => Restored?.Invoke(this, EventArgs.Empty));
}
