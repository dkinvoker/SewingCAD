using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>What <see cref="SizeTables.Add"/> did.</summary>
/// <param name="Added">New sizes of the project.</param>
/// <param name="Kept">Sizes the project already had under the same name; their values were not touched.</param>
/// <param name="Unmatched">Measurements of the project the table does not know: they keep the default in the new sizes.</param>
public sealed record SizesAdded(IReadOnlyList<string> Added, IReadOnlyList<string> Kept, IReadOnlyList<string> Unmatched);

/// <summary>
/// Body measurements of the usual sizes: women 34–52, men XS–3XL, children by height 80–164. The samples are graded with the same
/// values, so a size means the same body everywhere.
/// </summary>
public static class SizeTables
{
    public const string Women = "women", Men = "men", Children = "children";
    public static readonly string[] All = [Women, Men, Children];

    private static readonly string[] Columns =
        ["height", "chest", "waist", "hip", "neck", "shoulder", "backWidth", "backLength", "armLength", "upperArm", "wrist", "inseam", "thigh", "rise", "head"];

    private static readonly Dictionary<string, (string Size, double[] Values)[]> Tables = new()
    {
        [Women] =
        [
            ("34", [162, 80, 64, 88, 33, 12.4, 33.3, 40.1, 56.5, 25, 15.1, 75, 50, 24.8, 54.2]),
            ("36", [164, 84, 68, 92, 34, 12.6, 34, 40.4, 57, 26, 15.4, 75.5, 52, 25.2, 54.5]),
            ("38", [166, 88, 72, 96, 35, 12.8, 34.5, 40.7, 57.5, 27, 15.7, 76, 54, 25.6, 54.8]),
            ("40", [168, 92, 76, 100, 36, 13, 35, 41, 58, 28, 16, 76.5, 56, 26, 55]),
            ("42", [170, 96, 80, 104, 37, 13.2, 36, 41.3, 58.5, 29, 16.3, 77, 58, 26.4, 55.3]),
            ("44", [171, 100, 84, 108, 38, 13.4, 37, 41.6, 58.8, 30.2, 16.6, 77.2, 60, 26.9, 55.6]),
            ("46", [171.5, 104, 88.5, 112, 39, 13.6, 38, 41.9, 59, 31.5, 17, 77.3, 62, 27.5, 55.9]),
            ("48", [172, 110, 94.5, 117, 40.3, 13.8, 39.5, 42.2, 59.2, 33.4, 17.5, 77.3, 64.8, 28.3, 56.2]),
            ("50", [172, 116, 101, 122, 41.6, 14, 41, 42.5, 59.4, 35.3, 18, 77.2, 67.5, 29.1, 56.5]),
            ("52", [172, 122, 107.5, 127, 43, 14.2, 42.5, 42.8, 59.5, 37.2, 18.5, 77, 70, 30, 56.8]),
        ],
        [Men] =
        [
            ("XS", [170, 84, 70, 88, 36, 14.5, 37, 43, 61, 28, 17, 79, 50, 25, 56]),
            ("S", [174, 92, 78, 94, 38, 15, 38.5, 44, 62, 30, 17.5, 80, 54, 26, 56.5]),
            ("M", [178, 100, 86, 100, 40, 15.5, 40, 45, 63, 32, 18, 81, 58, 27, 57]),
            ("L", [182, 108, 96, 106, 42, 16, 41.5, 46, 64, 34, 18.5, 82, 62, 28, 57.5]),
            ("XL", [184, 116, 106, 112, 44, 16.5, 43, 47, 65, 36, 19, 82.5, 66, 29, 58]),
            ("XXL", [186, 124, 116, 118.5, 46, 17, 44.5, 48, 65.5, 38.2, 19.6, 82.8, 70, 30, 58.5]),
            ("3XL", [187, 132, 126, 125, 48, 17.5, 46, 48.8, 66, 40.5, 20.2, 83, 74, 31, 59]),
        ],
        [Children] =
        [
            ("80", [80, 49, 48, 51, 23.5, 6.6, 19.5, 20.4, 27, 15.8, 11.2, 29, 28.5, 14.4, 48]),
            ("86", [86, 51, 49.5, 53, 24, 6.9, 20.4, 21.6, 29, 16.2, 11.5, 32.5, 30, 15.1, 48.8]),
            ("92", [92, 53, 51, 55, 24.7, 7.3, 21.3, 22.8, 31, 16.6, 11.8, 36, 31.3, 15.8, 49.5]),
            ("98", [98, 54.5, 52, 57, 25.3, 7.6, 22.1, 23.9, 33, 17, 12, 39.5, 32.6, 16.4, 50]),
            ("104", [104, 56, 53, 59, 26, 8, 23, 25, 35, 17.5, 12.3, 43, 34, 17, 50.5]),
            ("110", [110, 58, 54.3, 61, 26.8, 8.4, 24, 26.3, 37, 18.1, 12.6, 46.5, 35.5, 17.8, 50.9]),
            ("116", [116, 60, 55.5, 63, 27.5, 8.7, 25, 27.5, 39, 18.7, 12.9, 50, 37, 18.5, 51.3]),
            ("122", [122, 62, 56.8, 65.5, 28.3, 9.1, 26, 28.8, 41, 19.4, 13.2, 53, 38.5, 19.3, 51.7]),
            ("128", [128, 64, 58, 68, 29, 9.5, 27, 30, 43, 20, 13.5, 56, 40, 20, 52]),
            ("134", [134, 67, 59.8, 71, 29.8, 9.9, 28.3, 31.5, 45, 20.8, 13.9, 59.3, 41.8, 20.8, 52.5]),
            ("140", [140, 70, 61.5, 74, 30.5, 10.3, 29.5, 33, 47, 21.5, 14.2, 62.5, 43.5, 21.5, 53]),
            ("146", [146, 73.5, 63.5, 78, 31.5, 10.8, 31, 34.7, 49, 22.5, 14.6, 66, 45.5, 22.4, 53.5]),
            ("152", [152, 77, 65.5, 82, 32.4, 11.3, 32.5, 36.4, 51.2, 23.5, 15, 69.5, 47.8, 23.3, 54]),
            ("158", [158, 81, 67.5, 86, 33.3, 11.8, 34, 38, 53.3, 24.5, 15.4, 72.8, 50, 24.2, 54.4]),
            ("164", [164, 85, 70, 90, 34.2, 12.3, 35.5, 39.5, 55.4, 25.5, 15.8, 76, 52, 25, 54.8]),
        ],
    };

    /// <summary>The table that suits the audience of a project.</summary>
    public static string For(Project p) => p.Audience switch { "women" => Women, "kids" => Children, _ => Men };

    public static IReadOnlyList<string> SizesOf(string table) => Table(table).Select(s => s.Size).ToList();

    /// <summary>Values of a size under the English measurement names.</summary>
    public static IReadOnlyDictionary<string, double> Values(string table, string size) =>
        Columns.Zip(Table(table).First(s => s.Size == Known(table, size)).Values).ToDictionary(x => x.First, x => x.Second);

    /// <summary>
    /// Adds sizes of a table as measurement profiles, matched by the standard measurement names (Polish or English). A size the
    /// project already has keeps its values. Null adds the whole table.
    /// </summary>
    public static SizesAdded Add(Project p, string table, IReadOnlyCollection<string>? sizes = null)
    {
        if (p.IsObject) throw new EditException(CoreText.T("This project is not clothing, so body measurements do not change it"));
        var wanted = sizes == null ? SizesOf(table) : sizes.Select(s => Known(table, s)).Distinct().ToList();
        // in the order of the table, so that the list of sizes grows from small to large
        wanted = SizesOf(table).Where(wanted.Contains).ToList();
        if (wanted.Count == 0) throw new EditException(CoreText.T("Choose at least one size"));
        var names = p.Measurements.Select(m => (m.Name, En: NameLocalizer.Translate(m.Name, "en"))).ToList();
        var known = names.Where(m => Columns.Contains(m.En)).ToList();
        if (known.Count == 0) throw new EditException(CoreText.T("The project has none of the standard body measurements"));
        List<string> added = [], kept = [];
        foreach (var size in wanted)
        {
            if (p.FindProfile(size) != null)
            {
                kept.Add(size);
                continue;
            }
            var values = Values(table, size);
            ProjectEditor.SetProfile(p, size, known.ToDictionary(m => m.Name, m => values[m.En]));
            added.Add(size);
        }
        SortSizes(p, table);
        return new SizesAdded(added, kept, names.Except(known).Select(m => m.Name).ToList());
    }

    /// <summary>Puts the sizes of the table in order; people and other profiles keep their places.</summary>
    private static void SortSizes(Project p, string table)
    {
        var order = SizesOf(table).ToList();
        var places = Enumerable.Range(0, p.Profiles.Count).Where(i => order.Contains(p.Profiles[i].Name)).ToList();
        var sorted = places.Select(i => p.Profiles[i]).OrderBy(x => order.IndexOf(x.Name)).ToList();
        for (var i = 0; i < places.Count; i++) p.Profiles[places[i]] = sorted[i];
    }

    private static (string Size, double[] Values)[] Table(string table) =>
        Tables.TryGetValue(table == "kids" ? Children : table, out var t) ? t : throw new EditException(CoreText.F("Unknown size table '{0}'. Known: {1}", table, string.Join(", ", All)));

    private static string Known(string table, string size)
    {
        size = size.Trim().ToUpperInvariant();
        if (size == "2XL") size = "XXL";
        if (size == "XXXL") size = "3XL";
        return Table(table).Any(s => s.Size == size) ? size
            : throw new EditException(CoreText.F("No size '{0}' in the table. Known: {1}", size, string.Join(", ", SizesOf(table))));
    }
}
