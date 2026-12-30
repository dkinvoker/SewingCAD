using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Editing;

/// <summary>Where a drawn or dragged point lands, and the points it is in line with (for the guide lines).</summary>
/// <param name="AlignedX">A point with the same x.</param>
/// <param name="AlignedY">A point with the same y.</param>
public readonly record struct SnapPlace(Vec2 At, Vec2? AlignedX = null, Vec2? AlignedY = null);

/// <summary>
/// Finds the place meant by a pointer position: in line with other points of the piece, on a round number of centimetres,
/// or at 0, 45 or 90 degrees from the previous point.
/// </summary>
/// <param name="targets">Points to line up with.</param>
/// <param name="reach">How near (cm) a point has to be in x or y.</param>
/// <param name="grid">Step of the round numbers (cm).</param>
/// <param name="origin">Where the steps are counted from.</param>
public sealed class Snapper(IReadOnlyCollection<Vec2> targets, double reach, double grid = Snapper.Grid, Vec2 origin = default)
{
    /// <summary>The usual step, and the fine one used when nothing is snapped or the drawing is magnified.</summary>
    public const double Grid = 0.5, FineGrid = 0.1;

    /// <param name="from">The point the line comes from.</param>
    /// <param name="straight">Keep the line from <paramref name="from"/> level, upright or at 45 degrees.</param>
    /// <param name="free">Do not line up; only round to the millimetre.</param>
    /// <param name="length">Exact length of the line, only its direction is taken from the pointer.</param>
    public SnapPlace Snap(Vec2 at, Vec2? from = null, bool straight = false, bool free = false, double? length = null)
    {
        var place = straight && from is { } f ? Straight(at, f, free)
            : free ? new SnapPlace(new Vec2(Math.Round(at.X, 1), Math.Round(at.Y, 1)))
            : LineUp(at);
        if (length is not { } exact || from is not { } start) return place;
        var direction = (place.At - start).Normalized;
        if (direction.Length < 0.5) direction = new Vec2(1, 0);
        return new SnapPlace(start + direction * exact);
    }

    /// <summary>A place on the line through <paramref name="from"/>: only the way along it is lined up or rounded.</summary>
    public SnapPlace SnapAlong(Vec2 at, Vec2 from, Vec2 direction, bool free = false)
    {
        var there = from + direction * Vec2.Dot(at - from, direction);
        var place = Snap(there, free: free);
        if (Math.Abs(direction.X) < 1e-6) return new SnapPlace(new Vec2(from.X, place.At.Y), null, place.AlignedY);
        if (Math.Abs(direction.Y) < 1e-6) return new SnapPlace(new Vec2(place.At.X, from.Y), place.AlignedX);
        return new SnapPlace(from + direction * Round(Vec2.Dot(at - from, direction), 0, free ? FineGrid : grid));
    }

    private SnapPlace LineUp(Vec2 at)
    {
        var x = Nearest(t => Math.Abs(t.X - at.X), t => Math.Abs(t.Y - at.Y));
        var y = Nearest(t => Math.Abs(t.Y - at.Y), t => Math.Abs(t.X - at.X));
        return new SnapPlace(new Vec2(x?.X ?? Round(at.X, origin.X, grid), y?.Y ?? Round(at.Y, origin.Y, grid)), x, y);
    }

    /// <summary>The target closest in one direction; of several equally good ones the nearest.</summary>
    private Vec2? Nearest(Func<Vec2, double> off, Func<Vec2, double> away)
    {
        Vec2? best = null;
        foreach (var t in targets)
        {
            if (off(t) >= reach) continue;
            if (best is { } b && (off(t) > off(b) + 1e-6 || Math.Abs(off(t) - off(b)) <= 1e-6 && away(t) >= away(b))) continue;
            best = t;
        }
        return best;
    }

    private SnapPlace Straight(Vec2 at, Vec2 from, bool free)
    {
        var d = at - from;
        if (d.Length < 1e-9) return new SnapPlace(from);
        var step = (int)Math.Round(Math.Atan2(d.Y, d.X) / (Math.PI / 4)) & 7;
        var direction = Directions[step];
        var along = Vec2.Dot(d, direction);
        var (length, alignedX, alignedY) = (Round(along, 0, free ? FineGrid : grid), (Vec2?)null, (Vec2?)null);
        var best = reach;
        if (!free)
            foreach (var t in targets)
            {
                // where the line passes above or beside the target
                foreach (var (component, distance, isX) in new[] { (direction.X, t.X - from.X, true), (direction.Y, t.Y - from.Y, false) })
                {
                    if (Math.Abs(component) < 1e-9) continue;
                    var there = distance / component;
                    if (there <= reach || Math.Abs(there - along) >= best) continue;
                    best = Math.Abs(there - along);
                    (length, alignedX, alignedY) = (there, isX ? t : null, isX ? null : t);
                }
            }
        return new SnapPlace(from + direction * Math.Max(0, length), alignedX, alignedY);
    }

    private static readonly Vec2[] Directions = Enumerable.Range(0, 8).Select(i =>
        new Vec2(Math.Round(Math.Cos(i * Math.PI / 4), 9), Math.Round(Math.Sin(i * Math.PI / 4), 9))).ToArray();

    private static double Round(double value, double origin, double step) => Math.Round(origin + Math.Round((value - origin) / step) * step, 4);

    /// <summary>Slope of a line in degrees from the level: 0 = level, 90 = upright.</summary>
    public static double Slope(Vec2 from, Vec2 to) =>
        Vec2.Distance(from, to) < 1e-9 ? 0 : Math.Atan2(Math.Abs(to.Y - from.Y), Math.Abs(to.X - from.X)) * 180 / Math.PI;
}
