using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SewingCAD.App.Localization;

namespace SewingCAD.App.Views;

public enum ConfirmResult { Save, Discard, Cancel }

/// <summary>"Save changes?" dialog built in code (no XAML needed).</summary>
public static class ConfirmDialog
{
    /// <summary>Message about an unexpected error; the technical details can be selected and copied.</summary>
    public static Task ShowErrorAsync(Window owner, string message, string details)
    {
        var dialog = new Window
        {
            Title = "SewingCAD",
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var ok = new Button { Content = Loc.T("ContinueWork"), MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true, IsCancel = true };
        ok.Classes.Add("primary");
        ok.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 14 },
                new Expander
                {
                    Header = Loc.T("ErrorDetails"), HorizontalAlignment = HorizontalAlignment.Stretch,
                    Content = new TextBox { Text = details, IsReadOnly = true, AcceptsReturn = true, MaxHeight = 220, FontSize = 11 },
                },
                ok,
            },
        };
        return dialog.ShowDialog(owner);
    }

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
