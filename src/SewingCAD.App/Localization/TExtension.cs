using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace SewingCAD.App.Localization;

/// <summary>XAML markup extension: <c>Text="{l:T Save}"</c> binds to the localised string and updates on language change.</summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }

    public TExtension(string key) => Key = key;

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
}
