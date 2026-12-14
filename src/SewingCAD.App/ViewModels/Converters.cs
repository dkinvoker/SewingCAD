using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using SewingCAD.App.Localization;

namespace SewingCAD.App.ViewModels;

public static class Converters
{
    public static readonly IValueConverter NotNone =
        new FuncValueConverter<string?, bool>(s => !string.IsNullOrEmpty(s) && s != "none");

    /// <summary>Translates an identifier such as "button" via the localisation table ("Acc_button").</summary>
    public static readonly IValueConverter Localize =
        new FuncValueConverter<string?, string>(s => s == null ? "" : Loc.Instance.Get("Acc_" + s));

    /// <summary>Translates an identifier with the prefix given as converter parameter ("Reg_" + "front").</summary>
    public static readonly IValueConverter LocalizeKey = new LocalizeKeyConverter();

    private sealed class LocalizeKeyConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value == null ? "" : Loc.Instance.Get(parameter + value.ToString());

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
    }

    public static readonly IValueConverter BoolToBold =
        new FuncValueConverter<bool, FontWeight>(b => b ? FontWeight.Bold : FontWeight.Normal);

    public static readonly IValueConverter ToBrush =
        new FuncValueConverter<string?, IBrush>(s => Color.TryParse(s, out var c) ? new SolidColorBrush(c) : Brushes.LightGray);

    public static readonly IValueConverter ToolIs = new ToolIsConverter();

    private sealed class ToolIsConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value?.ToString() == parameter?.ToString();

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            Enum.TryParse<EditorTool>(parameter?.ToString(), out var t) ? t : EditorTool.Select;
    }
}
