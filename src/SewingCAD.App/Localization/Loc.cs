using System.ComponentModel;
using System.Globalization;

namespace SewingCAD.App.Localization;

/// <summary>
/// Runtime-switchable localisation (Polish / English). XAML binds via <c>{l:T Key}</c>.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    public static readonly string[] Languages = ["pl", "en"];

    private string _language = "en";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language
    {
        get => _language;
        set
        {
            var lang = Languages.Contains(value) ? value : "en";
            if (lang == _language) return;
            _language = lang;
            Core.Localization.CoreText.Language = lang;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        }
    }

    public bool IsPolish => _language == "pl";

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        if (Strings.Table.TryGetValue(key, out var pair))
            return _language == "pl" ? pair.Pl : pair.En;
        return key;
    }

    public string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    public static string DetectSystemLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl" ? "pl" : "en";

    public static string T(string key) => Instance.Get(key);
}
