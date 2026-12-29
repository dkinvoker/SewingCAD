using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Plausible values of body measurements, from a toddler to a very large adult, to catch typing mistakes.</summary>
public static class MeasurementRange
{
    /// <summary>Above this no measurement makes sense and the calculations would run out of bounds.</summary>
    private const double Maximum = 1000;

    private static readonly Dictionary<string, (double Min, double Max)> Standard = new()
    {
        ["height"] = (45, 230),
        ["chest"] = (35, 200),
        ["waist"] = (35, 200),
        ["hip"] = (35, 210),
        ["neck"] = (18, 70),
        ["shoulder"] = (4, 25),
        ["backWidth"] = (14, 65),
        ["backLength"] = (14, 65),
        ["armLength"] = (15, 90),
        ["upperArm"] = (10, 70),
        ["wrist"] = (8, 32),
        ["inseam"] = (12, 115),
        ["thigh"] = (18, 110),
        ["rise"] = (9, 50),
        ["head"] = (32, 70),
    };

    /// <summary>False for values no measurement can have: zero, negative, not a number.</summary>
    public static bool IsPossible(double value) => value > 0 && value <= Maximum;

    /// <summary>What is wrong with the value (in the UI language), or null. Names of the standard measurements in either
    /// language are checked against the range of human bodies, other names (and everything in a project that is not a garment) only for being positive.</summary>
    public static string? Problem(Project? project, string name, double value)
    {
        if (!(value > 0)) return CoreText.F("{0} must be greater than zero", name);
        if (value > Maximum) return CoreText.F("{0}: {1:0.##} cm is far too much", name, value);
        if (project is { IsObject: true }) return null;
        if (!Standard.TryGetValue(NameLocalizer.Translate(name, "en"), out var range) || value >= range.Min && value <= range.Max) return null;
        return CoreText.F("{0}: {1:0.##} cm is unusual (typically {2}–{3} cm)", name, value, range.Min, range.Max);
    }
}
