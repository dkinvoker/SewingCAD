using Avalonia.Controls;

namespace SewingCAD.App.Views;

public partial class NewProjectView : UserControl
{
    public NewProjectView()
    {
        InitializeComponent();
        // Enter creates the project, and Tab starts inside the question
        AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => CreateProjectButton.Focus());
    }
}
