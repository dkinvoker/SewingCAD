using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
        ShapeTools.AddHandler(KeyDownEvent, OnShapeKeyDown);
        AddHandler(LostFocusEvent, (_, e) =>
        {
            // the binding has written the text; when the model refused it the box must show the old value again
            if (e.Source is TextBox box) TextBinding(box)?.UpdateTarget();
        });
        // a box whose list was filled anew forgets its choice, and its binding does not notice: read it again
        AddHandler(SelectingItemsControl.SelectionChangedEvent, (_, e) =>
        {
            if (e.Source is ComboBox { SelectedItem: null } box && BindingOperations.GetBindingExpressionBase(box, SelectingItemsControl.SelectedItemProperty) is { } binding)
                Dispatcher.UIThread.Post(binding.UpdateTarget);
        });
        PatternGrid.SizeChanged += (_, e) => FitColumns(e.NewSize.Width);
    }

    // ---- the side panels give way on a small window; widths the user dragged are kept while the window stays that size

    private bool? _narrow;
    private GridLength _propertiesWidth = new(380);

    private void FitColumns(double width)
    {
        var narrow = width < 1340;
        if (narrow == _narrow) return;
        _narrow = narrow;
        var columns = PatternGrid.ColumnDefinitions;
        columns[0].Width = new GridLength(narrow ? 260 : 340);
        _propertiesWidth = new GridLength(narrow ? 300 : 380);
        if (_editor?.ShowPieceProperties != false) columns[4].Width = _propertiesWidth;
    }

    private void ShowPropertiesColumn()
    {
        var show = _editor?.ShowPieceProperties != false;
        var columns = PatternGrid.ColumnDefinitions;
        PropertiesSplitter.IsVisible = show;
        columns[3].Width = new GridLength(show ? 6 : 0);
        if (show)
        {
            columns[4].MinWidth = 290;
            columns[4].Width = _propertiesWidth;
        }
        else
        {
            if (columns[4].Width.Value > 0) _propertiesWidth = columns[4].Width;
            columns[4].MinWidth = 0;
            columns[4].Width = new GridLength(0);
        }
    }

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.ShowPieceProperties)) ShowPropertiesColumn();
        if (e.PropertyName == nameof(EditorViewModel.IsSewing)) ShowSewing();
        if (e.PropertyName == nameof(EditorViewModel.PrintPage) && _editor is { PrintPage: null }) Dispatcher.UIThread.Post(() => Canvas.Focus());
        // the panel follows what is selected on the canvas
        RevealPicked(e.PropertyName);
        if (e.PropertyName == nameof(EditorViewModel.SelectedEdgeIndex) && _editor is { HasSelectedEdge: true } edges) Reveal(EdgesList, edges.SelectedEdgeIndex);
        if (e.PropertyName == nameof(EditorViewModel.SelectedPointName) && _editor is { SelectedPointName: { } name } points && Canvas.IsFocused)
            Reveal(PointsList, points.ShownPoints.Select(p => p.Name).ToList().IndexOf(name));
    }

    private void RevealPicked(string? property)
    {
        if (_editor is not { } editor) return;
        if (property == nameof(EditorViewModel.SelectedNotion) && editor.SelectedNotion is { } notion) Reveal(NotionList, editor.Project.Accessories.IndexOf(notion));
        if (property == nameof(EditorViewModel.SelectedLine) && editor is { SelectedLine: { } line, CurrentPiece: { } piece }) Reveal(LinesList, piece.InternalLines.IndexOf(line));
    }

    private static void Reveal(ItemsControl list, int index) =>
        Dispatcher.UIThread.Post(() => (index < 0 ? null : list.ContainerFromIndex(index))?.BringIntoView(), DispatcherPriority.Background);

    // ---- the shape tool: drag, type the width, Tab, the height, Enter

    private void OnShapeReady(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            ShapeWidthBox.Focus();
            ShapeWidthBox.SelectAll();
        });

    private void OnShapeKeyDown(object? sender, KeyEventArgs e)
    {
        if (_editor is not { HasShapeDraft: true } editor || e.Source is ComboBox or Button || e.Key is not (Key.Enter or Key.Escape)) return;
        if (e.Key == Key.Enter) editor.CreateShapeCommand.Execute(null);
        else editor.ClearShape();
        if (!editor.HasShapeDraft) Canvas.Focus();
        e.Handled = true;
    }

    // ---- shortcuts work wherever the focus is on the pattern tab, except where the keys are being typed or used

    private TopLevel? _topLevel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnShortcut);
        // ready for the tool keys without a click first
        Dispatcher.UIThread.Post(() => { if (IsEffectivelyVisible && Canvas.IsEffectivelyVisible) Canvas.Focus(); }, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnShortcut);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _editor is not { SelectedTabIndex: 0, PrintPage: null } || !IsEffectivelyVisible || e.Source is not Visual source) return;
        // the canvas has already had its say
        if (source == Canvas) return;
        if (source.FindAncestorOfType<TextBox>(true) != null || source.FindAncestorOfType<NumericUpDown>(true) != null
            || source.FindAncestorOfType<ComboBox>(true) != null || source.FindAncestorOfType<MenuItem>(true) != null) return;
        var arrows = e.Key is Key.Left or Key.Right or Key.Up or Key.Down;
        // lists, sliders and tabs move with the arrows; space and Enter press the focused button
        if ((arrows || e.Key == Key.Delete) && (source.FindAncestorOfType<ListBox>(true) != null || source.FindAncestorOfType<Slider>(true) != null
                       || source.FindAncestorOfType<TabItem>(true) != null || source.FindAncestorOfType<RadioButton>(true) != null)) return;
        if (e.Key is Key.Space or Key.Enter) return;
        // Ctrl, Alt combinations other than "select all" and those for whole pieces belong to the window
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) && !(e.Key is Key.A or Key.C or Key.V or Key.D && e.KeyModifiers == KeyModifiers.Control)) return;
        if (e.KeyModifiers == KeyModifiers.Shift && !arrows) return;
        e.Handled = Canvas.HandleShortcut(e.Key, e.KeyModifiers);
    }

    private void OnSeamCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is EditorViewModel vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<Border>(true, b => b.DataContext is SeamRow) is { DataContext: SeamRow row })
            vm.HighlightSeam(row.Model.Id);
    }

    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.ZoomToFit();
    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(0.8);

    private void OnAdjustUnderlay(object? sender, RoutedEventArgs e) => ViewMenuButton.Flyout?.Hide();
    private void OnVersionRestored(object? sender, EventArgs e) => HistoryButton.Flyout?.Hide();

    // ---- "Add…": the form of the chosen part opens under the button

    private FlyoutBase? _partForm;

    private void OnAddPartReady(object? sender, AddPart part) =>
        // once the menu is closed
        Dispatcher.UIThread.Post(() =>
        {
            if (!this.TryFindResource($"Add{part.Id}Form", out var form) || form is not FlyoutBase flyout) return;
            _partForm = flyout;
            flyout.ShowAt(AddPartButton);
        });

    /// <summary>The click comes before the command: look at the result afterwards, and leave the form open when it was refused.</summary>
    private void OnPartMade(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_editor is { StatusIsError: false }) _partForm?.Hide();
        });

    private void OnIssueClick(object? sender, RoutedEventArgs e) => IssuesButton.Flyout?.Hide();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor != null)
        {
            _editor.SeamShown -= OnSeamShown;
            _editor.AddPartReady -= OnAddPartReady;
            _editor.ShapeReady -= OnShapeReady;
            _editor.CommitRequested -= OnCommitRequested;
            _editor.PropertyChanged -= OnEditorPropertyChanged;
        }
        _editor = DataContext as EditorViewModel;
        if (_editor == null) return;
        _editor.SeamShown += OnSeamShown;
        _editor.AddPartReady += OnAddPartReady;
        _editor.ShapeReady += OnShapeReady;
        _editor.CommitRequested += OnCommitRequested;
        _editor.PropertyChanged += OnEditorPropertyChanged;
        ShowPropertiesColumn();
        ShowSewing();
    }

    private EditorViewModel? _editor;

    /// <summary>The step-by-step view (with its own 3D view) exists only while somebody is sewing.</summary>
    private void ShowSewing()
    {
        if (_editor?.IsSewing != true) SewHost.Children.Clear();
        else if (SewHost.Children.Count == 0) SewHost.Children.Add(new SewView());
    }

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
