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
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var file = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && p.EndsWith(".swcad", StringComparison.OrdinalIgnoreCase));
        if (file != null && Vm is { } vm && await vm.ConfirmLeaveEditorAsync()) vm.OpenFile(file);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_confirmedClose) Vm?.Editor?.CommitPendingEdits();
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
