using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

/// <summary>"Style": lengths, flare and ease of the garment in cm, without the formulas behind them.</summary>
public sealed partial class EditorViewModel
{
    public ObservableCollection<StyleRow> StyleRows { get; } = [];
    public bool HasStyle => StyleRows.Count > 0;

    /// <summary>Also the details a garment has many of (heights of cuffs, widths of plackets…).</summary>
    [ObservableProperty] private bool _showAllStyle;
    partial void OnShowAllStyleChanged(bool value) => RebuildStyle();
    public bool HasMoreStyle { get; private set; }
    public string MoreStyleText => L[ShowAllStyle ? "StyleLess" : "StyleMore"];

    private void RebuildStyle()
    {
        var settings = StyleSettings.Of(Project);
        var main = settings.Where(s => s.Rank < StyleRank.Detail).ToList();
        // a scarf has nothing but details
        HasMoreStyle = main.Count > 0 && main.Count < settings.Count;
        var shown = (ShowAllStyle || main.Count == 0 ? settings : main).Select(s => s.Variable).ToList();
        Sync(StyleRows, shown, v => new StyleRow(this, v), r => r.Model, bind: (r, v) =>
        {
            r.Bind(v);
            return true;
        });
        foreach (var r in StyleRows) r.Refresh();
        OnPropertyChanged(nameof(HasStyle));
        OnPropertyChanged(nameof(HasMoreStyle));
        OnPropertyChanged(nameof(MoreStyleText));
    }

    /// <summary>
    /// Makes a variable this much longer. A formula keeps following the body: "height*0.4" becomes "height*0.4 + 3".
    /// </summary>
    internal void ShiftVariable(Variable variable, double by, bool step = false)
    {
        var before = variable.Formula;
        if (!Apply(p => ProjectEditor.SetVariable(p, variable.Name, FormulaMath.Shift(before, by)), "Style:" + variable.Name, coalesce: step)) return;
        if (!FormulaMath.IsNumber(before)) Status = Loc.Instance.Format("FormulaChanged", $"{variable.Name}: {before} → {variable.Formula}");
    }
}

public enum StyleRank { Length, Hem, Ease, Detail }

/// <summary>Which variables of a project are choices of style, and which only serve the drafting.</summary>
public static partial class StyleSettings
{
    [GeneratedRegex(@"[\p{L}_][\p{L}\p{Nd}_]*\.[\p{L}_]")]
    private static partial Regex Points();

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{Nd}_]*")]
    private static partial Regex Names();

    [GeneratedRegex(@"^(promień|radius)\b|\bradius\b", RegexOptions.IgnoreCase)]
    private static partial Regex RadiusWord();

    [GeneratedRegex(@"^(połowa szer(okości|\.)|half the|half)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex HalfWord();

    /// <summary>A variable that holds half a width is shown as the whole width: that is what a tape measure shows.</summary>
    public static bool IsHalf(Variable v) => HalfWord().IsMatch(v.Description);

    /// <summary>The description, for a half width that of the whole one.</summary>
    public static string LabelOf(Variable v)
    {
        if (HalfWord().Match(v.Description) is not { Success: true } half) return v.Description;
        var rest = v.Description[half.Length..];
        return half.Value.StartsWith("po", StringComparison.OrdinalIgnoreCase) ? "Szerokość " + rest : char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    private static readonly string[] Girths = ["chest", "waist", "hip", "neck", "upperArm", "wrist", "thigh", "head"];

    /// <summary>Follows how far round the body is: the length of a band or an arc, which must fit, and no length to choose.</summary>
    private static bool FollowsGirth(string formula) => Names().Matches(formula).Any(m => Girths.Contains(NameLocalizer.Translate(m.Value, "en")));

    [GeneratedRegex(@"^(długość|dług|length)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LengthWord();

    [GeneratedRegex(@"\b(dół|dołu|hem|flare)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HemWord();

    [GeneratedRegex(@"^(luz|ease)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EaseWord();

    /// <summary>Lengths first, then the hem, the ease, and last the details; within these as the project lists them.</summary>
    public static IReadOnlyList<(Variable Variable, StyleRank Rank)> Of(Project project)
    {
        var formulas = project.Variables.Select(v => v.Formula).Concat(project.Pieces.SelectMany(p => p.Points).SelectMany(p => new[] { p.X, p.Y })).ToList();
        return [.. project.Variables.Select(v => (Variable: v, Rank: Rank(v, formulas))).Where(s => s.Rank != null).Select(s => (s.Variable, s.Rank!.Value)).OrderBy(s => s.Value)];
    }

    private static StyleRank? Rank(Variable v, List<string> formulas)
    {
        // without a description there is no readable name, and what follows from drawn points is not chosen
        if (string.IsNullOrWhiteSpace(v.Description) || Points().IsMatch(v.Formula)) return null;
        var number = FormulaMath.IsNumber(v.Formula);
        // the radius of a hem follows from the waist and the length
        if (!number && RadiusWord().IsMatch(v.Description)) return null;
        if (LengthWord().IsMatch(v.Description)) return !number && FollowsGirth(v.Formula) ? null : StyleRank.Length;
        if (HemWord().IsMatch(v.Description)) return StyleRank.Hem;
        if (!number) return null;
        // "pi*angle", "waist*share": an angle or a factor, not a length
        var factor = new Regex($@"(?:[\p{{L}}_][\p{{L}}\p{{Nd}}_]*|\))\s*\*\s*{Regex.Escape(v.Name)}(?![\p{{L}}\p{{Nd}}_])|(?:sin|cos|tan)\({Regex.Escape(v.Name)}(?![\p{{L}}\p{{Nd}}_])");
        if (formulas.Any(factor.IsMatch)) return null;
        return EaseWord().IsMatch(v.Description) ? StyleRank.Ease : StyleRank.Detail;
    }
}

/// <summary>One choice of style: a label, the length in cm, shorter and longer.</summary>
public sealed partial class StyleRow(EditorViewModel editor, Variable model) : RowBase(editor)
{
    public Variable Model { get; private set; } = model;
    internal void Bind(Variable variable) => Model = variable;

    private double Scale => StyleSettings.IsHalf(Model) ? 2 : 1;
    public string Label => StyleSettings.LabelOf(Model);
    public string Tip => $"{Model.Name} = {Model.Formula}";
    public string LessName => Loc.Instance.Format("StyleShorter", Label);
    public string MoreName => Loc.Instance.Format("StyleLonger", Label);
    private double? Current => Editor.Evaluated.Values.TryGetValue(Model.Name, out var v) && double.IsFinite(v) ? v * Scale : null;

    public string Value
    {
        get => Current is { } v ? Num(v) : "⚠";
        set
        {
            if (value == Value || Current is not { } now) return;
            if (!TryNumber(value, out var v)) Editor.ShowError(Loc.Instance.Format("NotANumber", value ?? ""));
            else if (v < 0 && now > 0) Editor.ShowError(Loc.T("MustBePositive"));
            else Editor.ShiftVariable(Model, (v - now) / Scale);
        }
    }

    [RelayCommand]
    private void Less() => Step(-1);

    [RelayCommand]
    private void More() => Step(1);

    /// <summary>To the next whole centimetre; half centimetres for what is small.</summary>
    private void Step(int way)
    {
        if (Current is not { } now) return;
        var step = Math.Abs(now) < 10 ? 0.5 : 1;
        var next = way > 0 ? Math.Floor(now / step + 1e-6) * step + step : Math.Ceiling(now / step - 1e-6) * step - step;
        if (next < 0 && now >= 0) next = 0;
        if (next != now) Editor.ShiftVariable(Model, (next - now) / Scale, step: true);
    }
}
