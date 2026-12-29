using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SewingCAD.App.Controls;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;

namespace SewingCAD.App.Views;

public partial class PeopleView : UserControl
{
    public PeopleView()
    {
        InitializeComponent();
        AddHandler(GotFocusEvent, (_, e) =>
        {
            if (Row(e.Source) is { } row && DataContext is PeopleViewModel vm) vm.CurrentField = row;
        });
        AddHandler(LostFocusEvent, (_, e) => Row(e.Source)?.Validate());
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Row(e.Source)?.Validate();
            if (e.Source == PersonNameBox && DataContext is PeopleViewModel vm) vm.Name = PersonNameBox.Text ?? "";
        });
        Diagram.PropertyChanged += (_, e) =>
        {
            if (e.Property == BodyDiagram.MeasurementProperty)
                ViewLabel.Text = Loc.T(BodyDiagram.IsBackView(Diagram.Measurement) ? "BackViewLabel" : "FrontViewLabel");
        };
    }

    private static PersonFieldRow? Row(object? source) => (source as TextBox)?.DataContext as PersonFieldRow;
}
