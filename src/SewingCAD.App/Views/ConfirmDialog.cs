using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SewingCAD.App.Localization;

namespace SewingCAD.App.Views;

public enum ConfirmResult { Save, Discard, Cancel }

/// <summary>"Save changes?" dialog built in code (no XAML needed).</summary>
public static class ConfirmDialog
{
    public static async Task<ConfirmResult> AskSaveAsync(Window owner, string documentName)
    {
        var result = ConfirmResult.Cancel;
        var dialog = new Window
        {
            Title = "SewingCAD",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        Button Make(string text, ConfirmResult r, bool primary = false)
        {
            var b = new Button { Content = text, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (primary) b.Classes.Add("primary");
            b.Click += (_, _) =>
            {
                result = r;
                dialog.Close();
            };
            return b;
        }
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = Loc.Instance.Format("SaveChangesQuestion", documentName), TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 14 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { Make(Loc.T("Save"), ConfirmResult.Save, true), Make(Loc.T("DontSave"), ConfirmResult.Discard), Make(Loc.T("Cancel"), ConfirmResult.Cancel) },
                },
            },
        };
        await dialog.ShowDialog(owner);
        return result;
    }
}
