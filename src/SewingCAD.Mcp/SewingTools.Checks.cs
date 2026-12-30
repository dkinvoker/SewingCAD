using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Model;

namespace SewingCAD.Mcp;

/// <summary>Validation of tool arguments. A wrong value is refused with the allowed ones instead of being ignored.</summary>
public sealed partial class SewingTools
{
    private static readonly string[] Audiences = ["men", "women", "unisex", "kids"];
    private static readonly string[] Patterns = ["none", "stripes", "checks", "dots", "herringbone"];
    private static readonly string[] Finishes = ["plastic", "metal", "wood", "horn", "pearl", "fabric", "leather"];
    private static readonly string[] Stitches = ["running", "backstitch", "satin", "chain", "stem", "cross", "french-knot", "fill"];
    private static readonly string[] LinearNotions = [AccessoryTypes.Zipper, AccessoryTypes.Ribbon, AccessoryTypes.Fringe, AccessoryTypes.Lace, AccessoryTypes.Drawstring, AccessoryTypes.Elastic];

    /// <summary>Returns the allowed value as it is spelt in the project format.</summary>
    private static string OneOf(string value, string what, IEnumerable<string> allowed) =>
        allowed.FirstOrDefault(a => a.Equals(value, StringComparison.OrdinalIgnoreCase))
        ?? throw new EditException($"Unknown {what} '{value}'. Use one of: {string.Join(", ", allowed)}");

    private static double InRange(double value, string what, double min, double max) =>
        value >= min && value <= max ? value : throw new EditException(FormattableString.Invariant($"{what} must be {min} to {max}, not {value}"));

    private static int InRange(int value, string what, int min, int max) => (int)InRange((double)value, what, min, max);

    private static string Colour(string value, string what) =>
        ColorUtil.IsValid(value) ? ColorUtil.Normalize(value) : throw new EditException($"Invalid {what} '{value}' (use #RRGGBB)");

    private static string Formula(string value, string what) =>
        Core.Expressions.Expression.TryParse(value, out _, out var error) ? value : throw new EditException($"Invalid formula for {what}: {error}");

    private static InstructionStep Step(Project p, int index) =>
        index >= 0 && index < p.Instructions.Count ? p.Instructions[index]
            : throw new EditException(p.Instructions.Count == 0 ? "There are no instruction steps" : $"No step {index} (0..{p.Instructions.Count - 1})");

    /// <summary>Body measurements must be positive; others (a seam extra) may be 0.</summary>
    private static void CheckMeasurement(string name, double value)
    {
        var body = ProjectTemplates.Standard.Any(s => s.Name == NameLocalizer.Translate(name, "en"));
        if (body && value <= 0 || value < 0 || value > 400) throw new EditException(FormattableString.Invariant($"{name} = {value} cm is not a possible measurement"));
    }

    /// <summary>Stops "chest" being added to a project that already calls it "klatka": the pattern would never use it.</summary>
    private static void RefuseTwin(Project p, string name)
    {
        var names = p.Measurements.Select(m => m.Name).Concat(p.Variables.Select(v => v.Name)).ToHashSet();
        if (names.Contains(name)) return;
        foreach (var language in new[] { "pl", "en" })
            if (NameLocalizer.Translate(name, language) is var twin && twin != name && names.Contains(twin))
                throw new EditException($"This project calls '{name}' '{twin}'. Use that name.");
    }

    /// <summary>Seam ids from ids or names.</summary>
    private static List<string> SeamIds(Project p, List<string> seams) => seams.Select(s => ProjectEditor.GetSeam(p, s).Id).ToList();

    private static void CheckAccessory(Accessory a)
    {
        InRange(a.Size, "size", 0.1, 200);
        InRange(a.Count, "count", 1, 500);
        a.Finish = OneOf(a.Finish, "finish", Finishes);
        if (string.IsNullOrWhiteSpace(a.X2) != string.IsNullOrWhiteSpace(a.Y2)) throw new EditException("Give both x2 and y2 or neither");
        if (a.X2 == null && LinearNotions.Contains(a.Type)) throw new EditException($"A {a.Type} needs its end: x2 and y2");
        if (a.X2 == null && a.Count > 1) throw new EditException("count > 1 needs x2 and y2 (the position of the last one)");
    }

    /// <summary>Absolute path of an exported file; its folder is created. A project file is never overwritten by an export.</summary>
    private static string Out(string path)
    {
        if (path.EndsWith(Project.FileExtension, StringComparison.OrdinalIgnoreCase)) throw new EditException("An export must not replace a .swcad project file");
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    internal static void RequireArgument(string name, IReadOnlyCollection<string> known)
    {
        if (!known.Contains(name)) throw new EditException($"Unknown argument '{name}'{Hint(name, known)}. Known: {string.Join(", ", known)}");
    }

    private static string Hint(string name, IEnumerable<string> known) => NameHint.Nearest(name, known) is { } near ? $" – did you mean '{near}'?" : "";

    [GeneratedRegex("['„]([^'„”]+)['”]")]
    private static partial Regex Quoted();

    /// <summary>The error object of a failed call; a name that does not exist gets the closest one that does.</summary>
    internal static string Error(Exception ex, Project? p)
    {
        var message = ex.Message;
        // what the agent can do about a file
        message += ex switch
        {
            FileNotFoundException or DirectoryNotFoundException => " Check the absolute path.",
            UnauthorizedAccessException => " It is a folder, read-only, or not yours to use: choose another path or ask the user.",
            InvalidDataException => "",
            IOException => " If another program has the file open, ask the user to close it, or choose another path.",
            _ => "",
        };
        if (ex is EditException && p != null && !message.Contains(" – ") && !message.Contains("Use one of") && !message.Contains("Known") && !message.Contains("Dostępne") && Quoted().Match(message) is { Success: true } m)
        {
            var name = m.Groups[1].Value;
            var known = p.Pieces.SelectMany(x => x.Points.Select(pt => pt.Name).Append(x.Id).Append(x.Name))
                .Concat(p.Measurements.Select(x => x.Name)).Concat(p.Variables.Select(x => x.Name)).Concat(p.Materials.Select(x => x.Id))
                .Concat(p.Profiles.Select(x => x.Name)).Concat(p.Seams.Select(x => x.Name)).ToHashSet();
            if (!known.Contains(name) && NameHint.Nearest(name, known) is { } near)
                message += message.Contains('„') ? $" – może chodzi o „{near}”?" : $" – did you mean '{near}'?";
        }
        return new JsonObject { ["ok"] = false, ["error"] = message }.ToJsonString(Json);
    }
}
