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

    private void ComputeCircumferences(List<EvaluatedPiece> pieces)
    {
        const int rows = 220; // cm below the neck base
        foreach (var g in new[] { "torso", "legs" })
        {
            var arr = new double[rows];
            foreach (var p in pieces.Where(p => Group(p.Source.Placement.Region) == g))
            {
                var b = p.Bounds;
                var mult = g == "torso" ? (IsHalf(p.Source) ? 2 : 1) : 1;
                for (var r = 0; r < rows; r++)
                {
                    var y = b.Y + (r - p.Source.Placement.Top);
                    if (y < b.Y || y > b.Bottom) continue;
                    if (RowExtent(p, y) is { } e) arr[r] += (e.Max - e.Min) * mult;
                }
            }
            _groupCircumference[g] = arr;
        }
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
            foreach (var p in _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && p.Source.Placement.Region == region && IsHalf(p.Source)))
            {
                var centre = CentreLine(p);
                for (var r = 0; r < arr.Length; r++)
                    if (RowExtent(p, p.Bounds.Y + r - p.Source.Placement.Top) is { } e)
                        arr[r] = Math.Max(arr[r], Math.Max(Math.Abs(e.Max - centre), Math.Abs(e.Min - centre)));
            }
            _reach[region] = arr;
        }
        return arr[Math.Clamp((int)Math.Round(depth), 0, arr.Length - 1)];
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
        return Math.Clamp(c <= 0 ? 1.04 : c / perim, 1.035, 3.6);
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

    public Func<double, double, (Vec3 P, Vec3 N)?>? BuildMapper(EvaluatedPiece piece, string region, int side)
    {
        var src = piece.Source;
        var b = piece.Bounds;
        var top = src.Placement.Top;
        var extent = ExtentFunc(piece);
        var fy = src.Placement.Folded ? 0.5 : 1.0;
        double Depth(double y) => top + (y - b.Y) * fy;

        switch (region)
        {
            case "front":
            case "back":
            {
                var isBack = region == "back";
                var centre = CentreLine(piece);
                // half pieces drafted with the centre on the right (x decreasing towards the side) are flipped
                var dir = b.X + b.Width / 2 >= centre ? 1.0 : -1.0;
                return (x, y) =>
                {
                    var depth = Depth(y);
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
                const double hx = 10;
                return (x, y) =>
                {
                    var sPos = len - (along ? y - b.Y : x - b.X);
                    var w = (along ? x - (b.X + b.Width / 2) : y - (b.Y + b.Height / 2)) / Math.Max(1, wid);
                    if (sPos < hang || sPos > hang + arcLen)
                    {
                        var left = sPos < hang;
                        var down = left ? hang - sPos : sPos - hang - arcLen;
                        var yy = yn - down;
                        var xs = (hx + w * wid * 0.3) * (left ? 1 : -1);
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
                return (x, y) =>
                {
                    var depth = Depth(y);
                    var by = _body.NeckBaseY - depth;
                    var s = TorsoScale(depth);
                    var ang = _body.ArcToAngle(by, src.Placement.Offset + (x - b.X), s) * side;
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
                return (x, y) =>
                {
                    var (mn, mx) = extent(y);
                    var w = Math.Max(1, mx - mn);
                    var t = (x - mn) / w;
                    var s = y - capRow - 2;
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
                return (x, y) =>
                {
                    var depth = Depth(y);
                    var by = _body.NeckBaseY - depth;
                    (Vec3 P, Vec3 N) Upper()
                    {
                        var (a, bb, _) = _body.TorsoSection(by);
                        var perim = BodyModel.EllipsePerimeter(a, bb);
                        var c = GroupCirc("legs", depth) * 2;
                        var s = Math.Clamp(c <= 0 ? 1.04 : c / perim, 1.035, by < crotch + 8 ? 1.25 : 1.8);
                        var ang = _body.ArcToAngle(by, x - Math.Max(0, extent(y).Min), s);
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
                        return _body.LegPoint(side, sLeg, ang, scale, 0.35);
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
