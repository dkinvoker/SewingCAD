using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>
/// The table "how much fabric to buy" in the description of a project lists the sizes it was written for. In the booklet of one
/// person or size its column (or row, in a table with a size per row) is added when it is missing, holds the lengths of the cutting
/// plan of this booklet and is marked.
/// </summary>
internal static class FabricTable
{
    /// <summary>Mark of a whole row, see <see cref="BookletExporter.Line.Marked"/>.</summary>
    public const int WholeRow = -1;

    public static List<BookletExporter.Line> ForProfile(List<BookletExporter.Line> lines, Project project, IReadOnlyList<MaterialLayout> layouts, string? profile, bool pl)
    {
        if (string.IsNullOrEmpty(profile) || project.FindProfile(profile) == null) return lines;
        var result = new List<BookletExporter.Line>();
        for (var i = 0; i < lines.Count;)
        {
            var rows = lines.Skip(i).TakeWhile(l => l.Cells != null).ToList();
            if (rows.Count == 0)
            {
                result.Add(lines[i++]);
                continue;
            }
            i += rows.Count;
            result.AddRange(Edit(rows, project, layouts, profile, pl) ?? rows);
        }
        return result;
    }

    private static List<BookletExporter.Line>? Edit(List<BookletExporter.Line> rows, Project project, IReadOnlyList<MaterialLayout> layouts, string profile, bool pl)
    {
        var cells = rows.Select(r => r.Cells!.ToList()).ToList();
        if (cells.Count < 2 || cells[0].Count < 2 || cells.Any(r => r.Count != cells[0].Count)) return null;
        // "Jersey (150 cm)"
        string? Length(string cell) => layouts.FirstOrDefault(l => cell == l.Material.Name || cell.StartsWith(l.Material.Name + " (", StringComparison.Ordinal)) is { } layout
            ? BookletExporter.Number(layout.BuyLength / 100, pl, "0.0") + " m" : null;
        bool IsSize(string cell) => project.FindProfile(cell) != null;
        int column = 0, row = 0;
        if (cells[0].Skip(1).Any(IsSize) && cells.Skip(1).All(r => Length(r[0]) != null))
        {
            column = cells[0].IndexOf(profile, 1);
            if (column < 0)
            {
                column = cells[0].Count;
                cells[0].Add(profile);
                foreach (var r in cells.Skip(1)) r.Add("");
            }
            foreach (var r in cells.Skip(1)) r[column] = Length(r[0])!;
        }
        else if (cells.Skip(1).Any(r => IsSize(r[0])) && cells[0].Skip(1).All(c => Length(c) != null))
        {
            row = cells.FindIndex(1, r => r[0] == profile);
            if (row < 0)
            {
                row = cells.Count;
                cells.Add([profile]);
            }
            cells[row] = [profile, .. cells[0].Skip(1).Select(c => Length(c)!)];
        }
        else return null;
        var table = BookletExporter.TableLines(cells.Select(r => r.ToArray()).ToList());
        return table.Select((l, i) => column > 0 ? l with { Marked = column } : i == row ? l with { Marked = WholeRow } : l).ToList();
    }
}
