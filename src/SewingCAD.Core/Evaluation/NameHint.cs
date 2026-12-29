using SewingCAD.Core.Editing;

namespace SewingCAD.Core.Evaluation;

/// <summary>Finds what a mistyped or untranslated name was probably meant to be.</summary>
public static class NameHint
{
    /// <summary>The candidate the name most likely stands for: its Polish or English twin, another letter case or a small typo.</summary>
    public static string? Nearest(string name, IEnumerable<string> candidates)
    {
        var list = candidates.Where(c => c.Length > 0 && c != name).Distinct().ToList();
        foreach (var twin in new[] { NameLocalizer.Translate(name, "pl"), NameLocalizer.Translate(name, "en") })
            if (list.Contains(twin)) return twin;
        if (list.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } sameLetters) return sameLetters;
        var best = list.Select(c => (Name: c, Distance: Distance(name.ToLowerInvariant(), c.ToLowerInvariant()))).OrderBy(c => c.Distance).FirstOrDefault();
        return best.Name != null && best.Distance <= name.Length / 3 ? best.Name : null;
    }

    /// <summary>Number of single-letter edits between two names.</summary>
    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = row[j];
                row[j] = cost;
            }
        }
        return row[^1];
    }
}
