using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Input;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class MainWindow : Window
{
    private bool _confirmedClose;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DropEvent, OnDrop);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(KeyDownEvent, OnShortcutListKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>F1 lists the keyboard shortcuts anywhere; while the list is open it takes the keys.</summary>
    private void OnShortcutListKey(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.F1)
        {
            vm.ToggleShortcuts();
            e.Handled = true;
        }
        else if (vm.ShowShortcuts)
        {
            if (e.Key == Key.Escape) vm.ShowShortcuts = false;
            e.Handled = e.Key != Key.Tab && e.Key != Key.Enter && e.Key != Key.Space;
        }
        else if (vm.NewProjectPage is { } page)
        {
            if (e.Key == Key.Escape) page.Close();
            e.Handled = e.Key is not (Key.Tab or Key.Enter or Key.Space or Key.Left or Key.Right or Key.Up or Key.Down);
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? [];
        var file = files.FirstOrDefault(p => p.EndsWith(".swcad", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault();
        if (file != null && Vm is { } vm) await vm.DropFile(file);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_confirmedClose) Vm?.Editor?.CommitPendingEdits();
        Vm?.Editor?.StopSewing();
        if (_confirmedClose || Vm?.Editor is not { IsDirty: true } editor) return;
        e.Cancel = true;
        var result = await ConfirmDialog.AskSaveAsync(this, editor.DisplayName);
        if (result == ConfirmResult.Cancel) return;
        if (result == ConfirmResult.Save && !await editor.Save()) return;
        Vm?.DiscardRecovery();
        _confirmedClose = true;
        Close();
    }
}
