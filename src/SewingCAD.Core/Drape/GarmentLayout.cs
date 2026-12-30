using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Drape;

/// <summary>One copy of a piece on the body (mirrored pieces and halves cut on the fold give two copies).</summary>
public sealed class PieceInstance
{
    public required EvaluatedPiece Piece { get; init; }
    /// <summary>+1 = primary side (mannequin's left / viewer's right), -1 = mirrored copy.</summary>
    public required int Side { get; init; }
    public bool Primary { get; init; }
    public required string Region { get; init; }
    /// <summary>Initial wrap of piece coordinates (cm) onto the body; the cloth simulation starts from it.</summary>
    public required Func<double, double, (Vec3 P, Vec3 N)?> Map { get; init; }
    public Material? Material { get; init; }
    public int Index { get; set; }
}

/// <summary>
/// Initial placement of the pieces on the mannequin: each piece is wrapped around the body region it belongs to
/// (torso by arc length from the centre line, sleeves around the arms, legs, collars, cuffs, waistbands, hoods, pockets).
/// The cloth simulation starts from this shape and then sews, drapes and collides the pieces.
/// </summary>
public sealed class GarmentLayout
{
    private readonly Project _project;
    private readonly EvaluatedProject _ev;
    private readonly BodyModel _body;
    private readonly Dictionary<string, double[]> _groupCircumference = [];
    private readonly Dictionary<string, double[]> _reach = [];

    public GarmentLayout(Project project, EvaluatedProject ev, BodyModel body)
    {
        _project = project;
        _ev = ev;
        _body = body;
    }

    public static readonly string[] Regions =
        ["front", "back", "sleeve-left", "sleeve-right", "collar", "cuff-left", "cuff-right", "waistband", "hood", "leg-front", "leg-back", "pocket", "neck", "flat", "strap"];

    public static bool IsHalf(Piece p) => p.CutOnFold || p.MirroredPair;

    private static string Group(string region) => region switch
    {
        "front" or "back" => "torso",
        "leg-front" or "leg-back" => "legs",
        _ => region,
    };

    /// <summary>All visible piece copies (optionally only the pieces of one instruction step).</summary>
    public List<PieceInstance> BuildInstances(IReadOnlyCollection<string>? onlyPieces = null)
    {
        var pieces = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && p.Source.Placement.Region != "flat").ToList();
        if (onlyPieces is { Count: > 0 }) pieces = pieces.Where(p => onlyPieces.Contains(p.Source.Id)).ToList();
        ComputeCircumferences(_ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden).ToList());

        var result = new List<PieceInstance>();
        foreach (var piece in pieces)
        {
            var src = piece.Source;
            var region = src.Placement.Region;
            var mirroredPlacement = src.Placement.Mirror;
            var sides = new List<int>();
            if (region is "sleeve-left" or "cuff-left") sides.Add(-1);
            else if (region is "sleeve-right" or "cuff-right") sides.Add(1);
            else
            {
                sides.Add(mirroredPlacement ? -1 : 1);
                if (IsHalf(src) && (region is not "pocket" || src.MirroredPair)) sides.Add(mirroredPlacement ? 1 : -1);
            }
            // a sleeve cut as a mirrored pair but placed on one arm: also show the other arm
            if (region.StartsWith("sleeve", StringComparison.Ordinal) && src.CutCount >= 2 || region.StartsWith("cuff", StringComparison.Ordinal) && src.CutCount >= 2)
                if (!sides.Contains(-sides[0])) sides.Add(-sides[0]);

            var material = _project.FindMaterial(src.MaterialId);
            var first = true;
            foreach (var side in sides)
            {
                var map = BuildMapper(piece, region, side);
                if (map == null) continue;
                result.Add(new PieceInstance { Piece = piece, Side = side, Primary = first, Region = region, Map = map, Material = material, Index = result.Count });
                first = false;
            }
        }
        return result;
    }

    /// <summary>Horizontal extent of the seam polygon at piece row y.</summary>
    private static (double Min, double Max)? RowExtent(EvaluatedPiece piece, double y)
    {
        var poly = piece.SeamLine;
        double min = double.MaxValue, max = double.MinValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > y) == (poly[j].Y > y)) continue;
            var x = poly[i].X + (y - poly[i].Y) / (poly[j].Y - poly[i].Y) * (poly[j].X - poly[i].X);
            min = Math.Min(min, x);
            max = Math.Max(max, x);
        }
        return min <= max ? (min, max) : null;
    }

    private static Func<double, (double Min, double Max)> ExtentFunc(EvaluatedPiece piece)
    {
        var b = piece.Bounds;
        var rows = Math.Max(2, (int)Math.Ceiling(b.Height / 0.5) + 1);
        var table = new (double, double)[rows];
        (double, double) last = (b.X, b.Right);
        for (var i = 0; i < rows; i++)
        {
            var y = Math.Clamp(b.Y + i * 0.5, b.Y + 0.01, b.Bottom - 0.01);
            var e = RowExtent(piece, y);
            if (e != null) last = e.Value;
            table[i] = last;
        }
        // fill leading rows that had no extent
        return y =>
        {
            var i = Math.Clamp((int)Math.Round((y - b.Y) / 0.5), 0, rows - 1);
            return table[i];
        };
    }

    /// <summary>
    /// Extent of a piece at a depth below the neck. A curved hem (or a front longer than the back) does not make the
    /// garment narrower: near the lowest hem the width from just above it is kept, otherwise the sides would wrap past
    /// each other there and start crumpled.
    /// </summary>
    private (double Min, double Max)? RowAtDepth(EvaluatedPiece p, double depth, double hem)
    {
        const double zone = 12;
        var b = p.Bounds;
        var y = b.Y + depth - p.Source.Placement.Top;
        if (y < b.Y) return null;
        if (p.Source.Placement.Top + b.Height < hem - zone) return y > b.Bottom ? null : LevelExtent(p, y);
        if (depth > hem + 2) return null;
        var hemEdge = p.Edges.MaxBy(e => e.Points.Average(q => q.Y))!.Points;
        var rise = hemEdge.Max(q => q.Y) - hemEdge.Min(q => q.Y);
        // a circle skirt is a cone, not a tube with a curved end
        if (rise > zone) return y > b.Bottom ? null : LevelExtent(p, y);
        var from = p.SeamLine.Max(q => q.Y) - rise - 1;
        if (y <= from) return LevelExtent(p, y);
        var above = LevelExtent(p, from);
        var here = y <= b.Bottom ? LevelExtent(p, y) : null;
        if (above is not { } a) return here;
        return here is { } h ? (Math.Min(a.Min, h.Min), Math.Max(a.Max, h.Max)) : a;
    }

    private void ComputeCircumferences(List<EvaluatedPiece> pieces)
    {
        const int rows = 220; // cm below the neck base
        foreach (var g in new[] { "torso", "legs" })
        {
            var arr = new double[rows];
            var group = pieces.Where(p => Group(p.Source.Placement.Region) == g).ToList();
            var hem = group.Select(p => p.Source.Placement.Top + p.Bounds.Height).DefaultIfEmpty(0).Max();
            foreach (var p in group)
            {
                var mult = g == "torso" ? (IsHalf(p.Source) ? 2 : 1) : 1;
                for (var r = 0; r < rows; r++)
                    if (RowAtDepth(p, r, hem) is { } e) arr[r] += (e.Max - e.Min) * mult;
            }
            _groupCircumference[g] = arr;
        }
    }

    /// <summary>Depth below the neck of the corner between armhole and side seam (mean of front and back), null without one.</summary>
    private double? ArmholeBottom()
    {
        var least = (_body.NeckBaseY - _body.WaistY) * 0.25;
        var found = new List<double>();
        foreach (var p in _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && Group(p.Source.Placement.Region) == "torso"))
        {
            double centre = CentreLine(p), top = p.Source.Placement.Top - p.Bounds.Y;
            // a neckline ends on the centre line: that corner is no armhole
            var below = p.Edges.Select(e => (Depth: top + e.Points[0].Y, Out: Math.Abs(e.Points[0].X - centre)))
                .Where(c => c.Depth > least && c.Out > 1).ToList();
            var corners = below.Where(c => c.Depth < 2.6 * least).ToList();
            // the armholes of children's clothes reach further down in proportion
            if (corners.Count == 0) corners = below.Where(c => c.Depth < 3.4 * least).ToList();
            if (corners.Count == 0) continue;
            var widest = corners.Max(c => c.Out);
            found.Add(corners.Where(c => c.Out > 0.9 * widest).Min(c => c.Depth));
        }
        return found.Count == 0 ? null : found.Average();
    }

    /// <summary>x of the body's centre line in the coordinates of a front or back piece.</summary>
    private static double CentreLine(EvaluatedPiece piece)
    {
        // centre line: x of the fold edge if present, otherwise x = 0 (drafting convention), or the piece centre for full pieces
        var src = piece.Source;
        var b = piece.Bounds;
        var centre = 0.0;
        var fold = piece.Edges.FirstOrDefault(e => e.Source.IsFold);
        if (fold != null) centre = fold.Points.Average(p => p.X);
        else if (!IsHalf(src)) centre = b.X + b.Width / 2 + src.Placement.Offset;
        else if (b.X > 0.5 || b.Right < -0.5)
            // a half that does not reach the centre line (a side panel) stands Offset cm away from it
            centre = Math.Abs(b.X) < Math.Abs(b.Right)
                ? (src.Placement.Offset == 0 ? b.X : piece.SeamLine.Min(q => q.X) - src.Placement.Offset)
                : (src.Placement.Offset == 0 ? b.Right : piece.SeamLine.Max(q => q.X) + src.Placement.Offset);
        else if (src.MirroredPair) centre = -src.Placement.Offset;
        return centre;
    }

    /// <summary>
    /// How far (cm from the centre line) the front or the back reaches at a depth, 0 when no half piece is there. Used to
    /// keep the side edges of front and back from crossing at the start: crossed panels jam against each other.
    /// </summary>
    private double Reach(string region, double depth)
    {
        if (!_reach.TryGetValue(region, out var arr))
        {
            arr = new double[220];
            var torso = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && Group(p.Source.Placement.Region) == "torso").ToList();
            var hem = torso.Select(p => p.Source.Placement.Top + p.Bounds.Height).DefaultIfEmpty(0).Max();
            foreach (var p in torso.Where(p => p.Source.Placement.Region == region && IsHalf(p.Source)))
            {
                var centre = CentreLine(p);
                for (var r = 0; r < arr.Length; r++)
                    if (RowAtDepth(p, r, hem) is { } e)
                        arr[r] = Math.Max(arr[r], Math.Max(Math.Abs(e.Max - centre), Math.Abs(e.Min - centre)));
            }
            _reach[region] = arr;
        }
        return arr[Math.Clamp((int)Math.Round(depth), 0, arr.Length - 1)];
    }

    /// <summary>
    /// Angle of the arms that keeps the hands outside a flared skirt (the skirt would otherwise lie on them): measured
    /// from the width of the skirt at the height of the wrists and the finger tips. Garments with sleeves keep the usual pose.
    /// </summary>
    public double ArmsClearOfSkirt()
    {
        var worn = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden).ToList();
        if (worn.Any(p => p.Source.Placement.Region.StartsWith("sleeve", StringComparison.Ordinal))) return BodyModel.RestArmAngle;
        ComputeCircumferences(worn);
        double Reaches(double depth, string region) => worn.Where(p => p.Source.Placement.Region == region)
            .Select(p => p.Source.Placement.Top + p.Bounds.Height - depth).DefaultIfEmpty(-1).Max();
        var joint = _body.ShoulderJoint(1);
        var angle = BodyModel.RestArmAngle;
        // the arms rise a little with the angle: two rounds settle it
        for (var round = 0; round < 2; round++)
            foreach (var along in new[] { _body.ArmLength, _body.ArmLength + 15 })
            {
                var y = joint.Y - along * Math.Cos(angle * Math.PI / 180);
                var depth = _body.NeckBaseY - y;
                // a skirt goes all the way round; a cape or an apron does not get in the way
                if (Reaches(depth, "front") < 0 || Reaches(depth, "back") < 0) continue;
                var (a, b, _) = _body.TorsoSection(y);
                var halfWidth = a * Math.Max(1, GroupCirc("torso", depth) / BodyModel.EllipsePerimeter(a, b));
                var sin = (halfWidth + 6 - joint.X) / along;
                angle = Math.Max(angle, Math.Asin(Math.Clamp(sin, 0, 1)) * 180 / Math.PI);
            }
        return Math.Round(Math.Min(angle, 38));
    }

    private double GroupCirc(string group, double depth)
    {
        if (!_groupCircumference.TryGetValue(group, out var arr)) return 0;
        var i = Math.Clamp((int)Math.Round(depth), 0, arr.Length - 1);
        // small smoothing window
        double sum = 0;
        var n = 0;
        for (var k = Math.Max(0, i - 2); k <= Math.Min(arr.Length - 1, i + 2); k++)
        {
            if (arr[k] <= 0) continue;
            sum += arr[k];
            n++;
        }
        return n == 0 ? 0 : sum / n;
    }

    private double TorsoScale(double depth)
    {
        var y = _body.NeckBaseY - depth;
        var (a, b, _) = _body.TorsoSection(y);
        var perim = BodyModel.EllipsePerimeter(a, b);
        var c = GroupCirc("torso", depth);
        // a wide flared skirt starts as a cone, otherwise its panels would wrap past each other
        return Math.Clamp(c <= 0 ? 1.04 : c / perim, 1.035, 3.1);
    }

    /// <summary>Maps the shoulder zone (above the shoulder line) over the top of the shoulders.</summary>
    private (Vec3 P, Vec3 N) TorsoWrap(double y, double angle, double scale, double lift)
    {
        if (y <= _body.ShoulderY) return _body.TorsoPoint(y, angle, scale, lift);
        var (p0, n0) = _body.TorsoPoint(_body.ShoulderY, angle, scale, lift);
        var d = y - _body.ShoulderY;
        var (_, _, zc) = _body.TorsoSection(_body.ShoulderY);
        var rz = p0.Z - zc;
        var radius = Math.Max(3, Math.Abs(rz));
        var phi = Math.Min(d / radius, Math.PI / 2 * 0.98);
        var p = new Vec3(p0.X * (1 - 0.15 * phi), _body.ShoulderY + radius * Math.Sin(phi) * 0.75, zc + rz * Math.Cos(phi));
        var n = (new Vec3(n0.X * Math.Cos(phi), Math.Sin(phi), n0.Z * Math.Cos(phi))).Normalized;
        return (p, n);
    }

    /// <summary>
    /// The waist edge of a skirt or trousers is drawn curved (it rises over the hips), but worn it runs level round the
    /// body. Converts between the drawn y and the y with the edge at one height; the shape below is kept.
    /// </summary>
    private sealed class WaistCurve(double x0, double width, double highest, double fade, double[] drop)
    {
        private double Drop(double x)
        {
            var t = Math.Clamp((x - x0) / width, 0, 1) * (drop.Length - 1);
            var i = Math.Min(drop.Length - 2, (int)t);
            return drop[i] + (drop[i + 1] - drop[i]) * (t - i);
        }

        private double Shift(double d, double y)
        {
            var below = Math.Clamp((y - highest - d) / fade, 0, 1);
            return d * (1 - below * below * (3 - 2 * below));
        }

        public double Level(double x, double y) => y - Shift(Drop(x), y);

        public double Drawn(double x, double level)
        {
            var d = Drop(x);
            var y = level + d;
            for (var k = 0; k < 6; k++) y = level + Shift(d, y);
            return y;
        }
    }

    private readonly Dictionary<EvaluatedPiece, WaistCurve?> _waists = [];

    private WaistCurve? WaistOf(EvaluatedPiece piece)
    {
        if (!_waists.TryGetValue(piece, out var curve)) _waists[piece] = curve = BuildWaist(piece);
        return curve;
    }

    private WaistCurve? BuildWaist(EvaluatedPiece piece)
    {
        const int columns = 64;
        var place = piece.Source.Placement;
        if (place.Region is not ("front" or "back" or "leg-front" or "leg-back") || place.Top < _body.NeckBaseY - _body.WaistY - 10) return null;
        var first = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && Group(p.Source.Placement.Region) == Group(place.Region)).Min(p => p.Source.Placement.Top);
        if (place.Top > first + 0.5) return null;
        var poly = piece.SeamLine;
        double x0 = poly.Min(p => p.X), width = Math.Max(1, poly.Max(p => p.X) - x0), highest = poly.Min(p => p.Y), height = poly.Max(p => p.Y) - highest;
        var drop = new double[columns + 1];
        for (var k = 0; k <= columns; k++)
        {
            var x = x0 + width * Math.Clamp(k / (double)columns, 0.001, 0.999);
            var best = double.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (poly[i].X > x != poly[j].X > x)
                    best = Math.Min(best, poly[i].Y + (x - poly[i].X) / (poly[j].X - poly[i].X) * (poly[j].Y - poly[i].Y));
            drop[k] = best == double.MaxValue ? 0 : best - highest;
        }
        // the waist edge ends where the outline turns down steeply (the side seam, the crotch curve)
        var steep = 1.2 * width / columns;
        var top = Array.IndexOf(drop, drop.Min());
        for (var k = top + 1; k <= columns; k++) if (drop[k] - drop[k - 1] > steep) drop[k] = drop[k - 1];
        for (var k = top - 1; k >= 0; k--) if (drop[k] - drop[k + 1] > steep) drop[k] = drop[k + 1];
        // (the quarter ring of a circle skirt is laid out as a cone, by its rows)
        return drop.Max() is < 0.2 or > 6 ? null : new WaistCurve(x0, width, highest, Math.Min(18, height * 0.9), drop);
    }

    /// <summary>The ring sector of a circle skirt cut on the fold or as a pair: its centre, waist radius and angle (radians).</summary>
    /// <param name="curved">How far the hem must curve (cm).</param>
    internal static (Vec2 Centre, double Radius, double Angle)? ConeOf(EvaluatedPiece piece, double curved = 12)
    {
        if (piece.Source.Placement.Region is not ("front" or "back") || !IsHalf(piece.Source)) return null;
        // the straight sides of a quarter ring lie level with its centre
        var curves = piece.Edges.Where(e => e.Source.Kind != SegmentKind.Line).ToList();
        if (curves.Count < 2) return null;
        var hem = curves.MaxBy(e => e.Points.Average(q => q.Y))!.Points;
        var waist = curves.MinBy(e => e.Points.Average(q => q.Y))!.Points;
        if (hem == waist || waist.Count < 3 || hem.Max(q => q.Y) - hem.Min(q => q.Y) < curved) return null;
        // the centre lies on the vertical through the lowest point of the waist edge (the centre front or back)
        var low = waist.MaxBy(q => q.Y);
        var end = waist.MaxBy(q => Vec2.Distance(q, low));
        double dx = end.X - low.X, dy = low.Y - end.Y;
        if (dy < 1 || Math.Abs(dx) < 1) return null;
        var radius = (dx * dx + dy * dy) / (2 * dy);
        var centre = new Vec2(low.X, low.Y - radius);
        bool Round(IReadOnlyList<Vec2> edge)
        {
            var d = edge.Select(q => Vec2.Distance(q, centre)).ToList();
            return d.Max() - d.Min() < 0.06 * d.Max() + 0.5;
        }
        if (!Round(waist) || !Round(hem)) return null;
        double Angle(IReadOnlyList<Vec2> edge) => edge.Max(q => Math.Atan2(Math.Abs(q.X - centre.X), Math.Max(1e-6, q.Y - centre.Y)));
        // the sides run from the waist to the hem straight away from the centre; those of a cape do not
        return Math.Abs(Angle(waist) - Angle(hem)) < 0.12 ? (centre, radius, Angle(hem)) : null;
    }

    /// <summary>Extent of a piece at a row after its waist edge has been levelled.</summary>
    private (double Min, double Max)? LevelExtent(EvaluatedPiece piece, double y)
    {
        if (WaistOf(piece) is not { } waist || y > piece.Bounds.Y + 26) return RowExtent(piece, y);
        const int columns = 80;
        double min = double.MaxValue, max = double.MinValue;
        double x0 = piece.Bounds.X, w = piece.Bounds.Width;
        for (var k = 0; k <= columns; k++)
        {
            var x = x0 + w * k / columns;
            if (!Polygon.Contains(piece.SeamLine, new Vec2(x, waist.Drawn(x, y)))) continue;
            min = Math.Min(min, x - w / columns / 2);
            max = Math.Max(max, x + w / columns / 2);
        }
        return min <= max ? (min, max) : null;
    }

    public Func<double, double, (Vec3 P, Vec3 N)?>? BuildMapper(EvaluatedPiece piece, string region, int side)
    {
        var src = piece.Source;
        var b = piece.Bounds;
        var top = src.Placement.Top;
        var extent = ExtentFunc(piece);
        var fy = src.Placement.Folded ? 0.5 : 1.0;
        double Depth(double y) => top + (y - b.Y) * fy;
        var waistCurve = WaistOf(piece);
        double Level(double x, double y) => waistCurve?.Level(x, y) ?? y;

        switch (region)
        {
            case "front":
            case "back":
            {
                var isBack = region == "back";
                var centre = CentreLine(piece);
                // half pieces drafted with the centre on the right (x decreasing towards the side) are flipped
                var dir = b.X + b.Width / 2 >= centre ? 1.0 : -1.0;
                if (ConeOf(piece) is { } cone)
                {
                    // a circle skirt: rings round the waist, spreading out as a cone
                    var around = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && Group(p.Source.Placement.Region) == "torso" && IsHalf(p.Source))
                        .Sum(p => ConeOf(p)?.Angle ?? 0);
                    // the fullest skirts start in folds: spread out flat they would catch on the arms
                    var steepness = Math.Sqrt(Math.Max(0.65, 1 - Math.Pow(around / Math.PI, 2)));
                    return (x, y) =>
                    {
                        var r = Vec2.Distance(new Vec2(x, y), cone.Centre);
                        var theta = Math.Atan2(Math.Abs(x - cone.Centre.X), Math.Max(1e-6, y - cone.Centre.Y));
                        var by = _body.NeckBaseY - top - (r - cone.Radius) * steepness;
                        var (a, bb, _) = _body.TorsoSection(by);
                        var s = Math.Clamp(2 * around * r / BodyModel.EllipsePerimeter(a, bb), 1.035, 3.1);
                        var ang = theta / Math.Max(around, 1e-6) * 180;
                        return TorsoWrap(by, (isBack ? 180 - ang : ang) * side, s, 0.35);
                    };
                }
                return (x, y) =>
                {
                    var depth = Depth(Level(x, y));
                    var by = _body.NeckBaseY - depth;
                    var s = TorsoScale(depth);
                    var arc = (x - centre) * dir;
                    var ang = _body.ArcToAngle(Math.Min(by, _body.ShoulderY), arc, s);
                    double front = Reach("front", depth), rear = Reach("back", depth);
                    if (front > 0 && rear > 0)
                    {
                        var ry = Math.Min(by, _body.ShoulderY);
                        var sum = _body.ArcToAngle(ry, front, s) + _body.ArcToAngle(ry, rear, s);
                        if (sum > 178) ang *= 178 / sum;
                    }
                    else if (isBack && rear > 0)
                    {
                        // a cape: it starts spread out, with its free sides behind the arms instead of squeezed into the armpits
                        var ry = Math.Min(by, _body.ShoulderY);
                        var wide = _body.ArcToAngle(ry, rear, s) / 70;
                        s *= 1 + Math.Max(0, wide - 1) * Math.Clamp((depth - 8) / 15, 0, 1);
                        ang = _body.ArcToAngle(ry, arc, s);
                    }
                    if (isBack) ang = 180 - ang;
                    ang *= side;
                    return TorsoWrap(by, ang, s, 0.35);
                };
            }
            case "neck":
            {
                // a scarf: around the back of the neck, both ends hanging down the front
                var along = b.Height >= b.Width;
                var len = along ? b.Height : b.Width;
                var wid = along ? b.Width : b.Height;
                var yn = _body.NeckBaseY - 1.5;
                var r = _body.NeckRadius + 2.5;
                const double a0 = 65 * Math.PI / 180;
                var arcLen = r * (2 * Math.PI - 2 * a0);
                var hang = Math.Max(0, (len - arcLen) / 2);
                // the ends hang nearly at their full width, side by side in front
                const double spread = 0.75;
                var hx = wid * spread / 2 + 2;
                return (x, y) =>
                {
                    var sPos = len - (along ? y - b.Y : x - b.X);
                    var w = (along ? x - (b.X + b.Width / 2) : y - (b.Y + b.Height / 2)) / Math.Max(1, wid);
                    if (sPos < hang || sPos > hang + arcLen)
                    {
                        var left = sPos < hang;
                        var down = left ? hang - sPos : sPos - hang - arcLen;
                        var yy = yn - down;
                        var xs = (hx + w * wid * spread) * (left ? 1 : -1);
                        var ang = _body.ArcToAngle(Math.Min(yy, _body.ShoulderY), xs, 1);
                        return TorsoWrap(yy, ang, 1, 1.2);
                    }
                    var t = (sPos - hang) / arcLen;
                    var th = a0 + t * (2 * Math.PI - 2 * a0);
                    var rr = r + (w + 0.5) * wid * 0.25;
                    var p = new Vec3(rr * Math.Sin(th), yn + w * wid * 0.25, rr * Math.Cos(th) - 1);
                    return (p, new Vec3(Math.Sin(th), 0.3, Math.Cos(th)).Normalized);
                };
            }
            case "pocket":
            {
                // a pair of back pockets keeps apart at the centre back, also on a smaller seat than the pattern was placed for
                var offset = src.Placement.Offset;
                if (src.MirroredPair && offset > 0)
                {
                    var depth = Depth(b.Y + b.Height / 2);
                    var (a, d, _) = _body.TorsoSection(_body.NeckBaseY - depth);
                    var half = BodyModel.EllipsePerimeter(a, d) * TorsoScale(depth) / 2;
                    if (offset < half) offset = Math.Max(Math.Min(offset, half - 2.5 - b.Width), 0);
                }
                return (x, y) =>
                {
                    var depth = Depth(y);
                    var by = _body.NeckBaseY - depth;
                    var s = TorsoScale(depth);
                    var ang = _body.ArcToAngle(by, offset + (x - b.X), s) * side;
                    return TorsoWrap(by, ang, s, 0.75);
                };
            }
            case "sleeve-left":
            case "sleeve-right":
            {
                // find the underarm row (widest row in the top half) to separate cap and tube
                var capRow = b.Y;
                double maxW = 0;
                for (var yy = b.Y; yy < b.Y + b.Height * 0.5; yy += 0.5)
                {
                    var (mn, mx) = extent(yy);
                    if (mx - mn > maxW + 0.01)
                    {
                        maxW = mx - mn;
                        capRow = yy;
                    }
                }
                // the underarm of the sleeve starts level with the bottom of the armhole it is sewn into
                var underarm = -2.0;
                if (ArmholeBottom() is { } hole)
                {
                    var lower = (_body.ShoulderJoint(side).Y - (_body.NeckBaseY - hole)) / Math.Cos(_body.ArmAngle * Math.PI / 180)
                                - _body.UpperArmRadius * Math.Tan(_body.ArmAngle * Math.PI / 180);
                    underarm = Math.Max(underarm, Math.Min(lower, capRow - b.Y));
                }
                return (x, y) =>
                {
                    var (mn, mx) = extent(y);
                    var w = Math.Max(1, mx - mn);
                    var t = (x - mn) / w;
                    var s = y - capRow + underarm;
                    var armC = 2 * Math.PI * _body.ArmRadius(Math.Max(0, s));
                    var scale = Math.Clamp(w / armC, 1.05, 2.2);
                    var ang = (t - 0.5) * 360 * side;
                    return _body.ArmPoint(side, s, ang, scale, 0.3);
                };
            }
            case "cuff-left":
            case "cuff-right":
            {
                return (x, y) =>
                {
                    var t = (x - b.X) / Math.Max(1, b.Width);
                    var s = _body.ArmLength - b.Height * fy + (y - b.Y) * fy - 1;
                    var armC = 2 * Math.PI * _body.ArmRadius(s);
                    var w = IsHalf(src) ? b.Width * 2 : b.Width;
                    var scale = Math.Clamp(w / armC, 1.1, 2.5);
                    var ang = (t - 0.5) * 360 * side;
                    return _body.ArmPoint(side, s, ang, scale, 0.6);
                };
            }
            case "collar":
            {
                return (x, y) =>
                {
                    var t = (x - b.X) / Math.Max(1, b.Width);
                    var hc = (b.Bottom - y) * fy; // height above the neck seam
                    var circumference = IsHalf(src) ? b.Width * 2 : b.Width;
                    var r = Math.Max(_body.NeckRadius * 1.1, circumference / (2 * Math.PI)) + 0.4;
                    var ang = (IsHalf(src) ? 180 - t * 180 : 180 - t * 360) * side;
                    var rad = ang * Math.PI / 180;
                    var yy = _body.NeckBaseY - 1.5 + hc * 0.92;
                    var flare = 1 + hc * 0.012;
                    // a tall (shirt / polo) collar stands up to the roll line and then falls down over the stand
                    const double stand = 3.2;
                    if (b.Height * fy > 5 && hc > stand)
                    {
                        var fall = hc - stand;
                        yy = _body.NeckBaseY - 1.5 + stand * 0.92 + 0.3 - fall * 0.95;
                        flare = 1 + stand * 0.012 + 0.08 + fall * 0.06;
                        r += 0.35;
                    }
                    // the neckline is lower at the front: the collar follows it
                    var front = Math.Max(0, Math.Cos(rad));
                    yy -= 4 * front * front * front;
                    var rr = r * flare;
                    if (yy < _body.NeckBaseY)
                    {
                        // below the neck base the collar must sit on the chest, not inside it
                        var tp = _body.TorsoPoint(yy, ang, 1, 0.9).P;
                        rr = Math.Max(rr, Math.Sqrt(tp.X * tp.X + (tp.Z + 0.5) * (tp.Z + 0.5)));
                    }
                    var n = new Vec3(Math.Sin(rad), 0.15, Math.Cos(rad)).Normalized;
                    return (new Vec3(Math.Sin(rad) * rr, yy, -0.5 + Math.Cos(rad) * rr), n);
                };
            }
            case "waistband":
            {
                return (x, y) =>
                {
                    var depth = Depth(y);
                    var by = _body.NeckBaseY - depth;
                    var (a, bb, _) = _body.TorsoSection(by);
                    var perim = BodyModel.EllipsePerimeter(a, bb);
                    var w = IsHalf(src) ? b.Width * 2 : b.Width;
                    var scale = Math.Clamp(w / perim, 1.04, 1.6);
                    var t = (x - b.X) / Math.Max(1, b.Width);
                    var ang = (IsHalf(src) ? t * 180 : -180 + t * 360) * side;
                    return _body.TorsoPoint(by, ang, scale, 0.6);
                };
            }
            case "leg-front":
            case "leg-back":
            {
                var isBack = region == "leg-back";
                // the garment's own crotch point (leftmost outline point) decides where the legs split
                var crotchPt = piece.SeamLine.MinBy(q => q.X);
                var garmentCrotch = _body.NeckBaseY - Depth(crotchPt.Y);
                // pieces that end above the hips (yokes, waistband extensions) never split into legs
                var crotch = garmentCrotch < _body.HipY ? garmentCrotch : _body.CrotchY - 1000;
                // a part that does not reach the centre (the facing in a pocket opening) stands Offset cm away from it
                double? aside = src.Placement.Offset > 0 ? piece.SeamLine.Min(q => q.X) - src.Placement.Offset : null;
                return (x, y) =>
                {
                    var depth = Depth(Level(x, y));
                    var by = _body.NeckBaseY - depth;
                    (Vec3 P, Vec3 N) Upper()
                    {
                        var (a, bb, _) = _body.TorsoSection(by);
                        var perim = BodyModel.EllipsePerimeter(a, bb);
                        var c = GroupCirc("legs", depth) * 2;
                        var s = Math.Clamp(c <= 0 ? 1.04 : c / perim, 1.035, by < crotch + 8 ? 1.25 : 1.8);
                        var ang = _body.ArcToAngle(by, x - (aside ?? Math.Max(0, extent(y).Min)), s);
                        if (isBack) ang = 180 - ang;
                        return _body.TorsoPoint(by, ang * side, s, 0.35);
                    }
                    (Vec3 P, Vec3 N) Lower()
                    {
                        var (mn, mx) = extent(y);
                        var w = Math.Max(1, mx - mn);
                        var t = (x - mn) / w;
                        var sLeg = _body.HipJoint(side).Y - by;
                        var c = GroupCirc("legs", depth);
                        var legC = 2 * Math.PI * _body.LegRadius(Math.Max(0, sLeg));
                        var scale = Math.Clamp(c <= 0 ? 1.1 : c / legC, 1.05, 2.4);
                        var ang = isBack ? -90 - t * 180 : -90 + t * 180;
                        var (p, n) = _body.LegPoint(side, sLeg, ang, scale, 0.35);
                        // the legs start side by side, not one inside the other
                        return (p with { X = side * Math.Max(0.3, p.X * side) }, n);
                    }
                    if (by > crotch + 6) return Upper();
                    if (by < crotch - 3) return Lower();
                    var k = (crotch + 6 - by) / 9;
                    var u = Upper();
                    var l = Lower();
                    var n = Vec3.Lerp(u.N, l.N, k).Normalized;
                    // the blend between the torso wrap and the leg tubes cuts inside the body; push it out
                    return (Vec3.Lerp(u.P, l.P, k) + n * (0.6 * Math.Sin(Math.PI * k)), n);
                };
            }
            case "hood" when _project.Preview.HoodDown:
            {
                // folded down: the neckline stays round the neck, the rest lies on the upper back, its top edge lowest
                var hoodH = b.Height;
                return (x, y) =>
                {
                    var t = (x - b.X) / Math.Max(1, b.Width);
                    var v = (y - b.Y) / Math.Max(1, b.Height);
                    var neckAng = t * 180;
                    var backAng = 110 + t * 70;
                    var k = 1 - v; // 0 at the neckline, 1 at the top of the hood
                    var ang = (neckAng + (backAng - neckAng) * Math.Min(1, k * 3)) * side;
                    var depth = 2 + k * hoodH * 0.75;
                    var (p, n) = _body.TorsoPoint(_body.NeckBaseY - depth, ang, 1.0, 0.6);
                    var lift = 2.0 + 2.5 * Math.Sin(Math.PI * Math.Min(1, k * 1.2));
                    return (p + n * lift, n);
                };
            }
            case "hood" when HoodShape(piece, side) is { } worn:
                return worn;
            case "hood":
            {
                return (x, y) =>
                {
                    var t = (x - b.X) / Math.Max(1, b.Width);
                    var v = (y - b.Y) / Math.Max(1, b.Height);
                    var theta = (40 + t * 140) * side * Math.PI / 180;
                    var elev = (75 - v * 120) * Math.PI / 180;
                    var r = _body.HeadRadius * 1.35;
                    var c = _body.HeadCenter;
                    var n = new Vec3(Math.Sin(theta) * Math.Cos(elev), Math.Sin(elev), Math.Cos(theta) * Math.Cos(elev));
                    return (c + n * r, n);
                };
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// Half a hood is drawn as it is seen from the side: the neck edge below, the face edge in front, the seam behind and
    /// over the top. It starts as that profile, rounded over the head from the seam to the side, so that the cloth has its
    /// real size from the beginning and does not crumple.
    /// </summary>
    private Func<double, double, (Vec3 P, Vec3 N)?>? HoodShape(EvaluatedPiece piece, int side)
    {
        if (!IsHalf(piece.Source) || piece.Edges.Count < 3) return null;
        double High(EvaluatedSegment e) => e.Points.Average(q => q.Y);
        double Far(EvaluatedSegment e) => e.Points.Average(q => q.X);
        var neck = piece.Edges.MaxBy(High)!;
        var face = piece.Edges.Where(e => e != neck).MinBy(Far)!;
        var seam = piece.Edges.Where(e => e != neck && e != face).SelectMany(e => e.Points.Zip(e.Points.Skip(1))).ToList();
        // the lower end of the seam: the centre back of the neckline
        var nape = neck.Points[0].X > neck.Points[^1].X ? neck.Points[0] : neck.Points[^1];
        if (seam.Count == 0 || seam.Min(q => Math.Min(Vec2.Distance(q.First, nape), Vec2.Distance(q.Second, nape))) > 0.5) return null;
        var radius = _body.HeadRadius * 0.8 + 2;
        var back = _body.TorsoSection(_body.NeckBaseY).Z - _body.NeckRadius - 2;
        return (x, y) =>
        {
            var p = new Vec2(x, y);
            var near = seam.Select(l =>
            {
                var d = l.Second - l.First;
                var q = l.First + d * Math.Clamp(Vec2.Dot(p - l.First, d) / Math.Max(1e-9, Vec2.Dot(d, d)), 0, 1);
                return (At: q, Dist: Vec2.Distance(p, q));
            }).ToList();
            var best = near.Min(q => q.Dist);
            // half way between the back and the top seam both pull the cloth: a mean of the two, without a break
            var (way, sum) = (new Vec2(0, 0), 0.0);
            foreach (var (at, dist) in near)
            {
                var w = Math.Exp((best - dist) / 2);
                if (dist > 1e-6) way += (p - at) * (w / dist);
                sum += w;
            }
            way *= 1 / sum;
            var turn = Math.Min(best / radius, Math.PI / 2);
            var along = radius * (1 - Math.Cos(turn)) + Math.Max(0, best - radius * Math.PI / 2);
            var to = p + way * (along - best);
            var place = new Vec3(side * (radius * Math.Sin(turn) + 0.05), _body.NeckBaseY + 1 + nape.Y - to.Y, back + nape.X - to.X);
            var normal = new Vec3(side * Math.Sin(turn) + side * 1e-3, way.Y * Math.Cos(turn), way.X * Math.Cos(turn));
            return (place, normal.Normalized);
        };
    }

    public static Vec3 Rotate(Vec3 v, PieceTransform t)
    {
        double rx = t.RotX * Math.PI / 180, ry = t.RotY * Math.PI / 180, rz = t.RotZ * Math.PI / 180;
        var (c, s) = (Math.Cos(rx), Math.Sin(rx));
        v = new Vec3(v.X, v.Y * c - v.Z * s, v.Y * s + v.Z * c);
        (c, s) = (Math.Cos(ry), Math.Sin(ry));
        v = new Vec3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
        (c, s) = (Math.Cos(rz), Math.Sin(rz));
        return new Vec3(v.X * c - v.Y * s, v.X * s + v.Y * c, v.Z);
    }
}
