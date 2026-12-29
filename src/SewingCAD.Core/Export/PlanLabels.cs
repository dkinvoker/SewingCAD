using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>
/// Names on a cutting plan: written inside their pieces without overlapping (upright in tall narrow ones); a piece too
/// small for its name gets a number, explained in a legend.
/// </summary>
internal static class PlanLabels
{
    public sealed record Label(string Text, Vec2 At, double Size, double Rotation);

    public static (List<Label> Labels, List<string> Legend) Place(IReadOnlyList<(string Name, Vec2 At, Rect Box)> pieces, double size)
    {
        var labels = new List<Label>();
        var taken = new List<Rect>();
        var numbers = new Dictionary<string, int>();
        foreach (var (name, at, box) in pieces.OrderByDescending(p => p.Box.Width * p.Box.Height))
        {
            var fits = false;
            foreach (var (s, upright) in new[] { (size, false), (size, true), (size * 0.8, false), (size * 0.8, true) })
            {
                var w = PdfText.MeasureWidth(name, s);
                var (rw, rh) = upright ? (s, w) : (w, s);
                var area = new Rect(at.X - rw / 2, at.Y - rh / 2, rw, rh);
                if (rw > box.Width * 0.95 || rh > box.Height * 0.95 || taken.Any(t => Overlap(t, area))) continue;
                taken.Add(area);
                // the text is anchored in the middle of its baseline
                labels.Add(new Label(name, at + (upright ? new Vec2(s * 0.35, 0) : new Vec2(0, s * 0.35)), s, upright ? -90 : 0));
                fits = true;
                break;
            }
            if (fits) continue;
            if (!numbers.TryGetValue(name, out var n)) numbers[name] = n = numbers.Count + 1;
            var spot = at;
            var half = size * 0.45;
            while (taken.Any(t => Overlap(t, new Rect(spot.X - half, spot.Y - half, 2 * half, 2 * half))) && spot.Y < at.Y + 4 * size)
                spot += new Vec2(0, size * 0.5);
            taken.Add(new Rect(spot.X - half, spot.Y - half, 2 * half, 2 * half));
            labels.Add(new Label(n.ToString(), spot + new Vec2(0, size * 0.3), size * 0.85, 0));
        }
        return (labels, numbers.OrderBy(kv => kv.Value).Select(kv => $"{kv.Value} – {kv.Key}").ToList());
    }

    private static bool Overlap(Rect a, Rect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}
