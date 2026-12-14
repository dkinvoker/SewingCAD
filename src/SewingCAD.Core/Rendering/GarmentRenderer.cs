using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

/// <summary>Options for the 3D garment preview.</summary>
public sealed class GarmentRenderOptions
{
    public int Width { get; set; } = 900;
    public int Height { get; set; } = 1100;
    /// <summary>Orbit angle around the body in degrees (0 = front view, 90 = mannequin's left side, 180 = back).</summary>
    public double Angle { get; set; } = 20;
    /// <summary>Camera elevation in degrees.</summary>
    public double Elevation { get; set; } = 6;
    /// <summary>Extra zoom factor (1 = frame the garment).</summary>
    public double Zoom { get; set; } = 1;
    /// <summary>Instruction step to visualise (null = finished garment). Only pieces of the step (if listed) are shown, with their poses.</summary>
    public int? Step { get; set; }
    public bool ShowMannequin { get; set; } = true;
    public bool ShowSeams { get; set; } = true;
    public bool ShowAccessories { get; set; } = true;
    public bool ShowEmbroidery { get; set; } = true;
    /// <summary>Lower quality for interactive rotation.</summary>
    public bool Draft { get; set; }
}

/// <summary>
/// Software renderer drawing the garment on a parametric mannequin: fabric textures, seams and topstitching in thread
/// colour, notions and embroidery. Pieces are wrapped onto body surfaces according to <see cref="Placement"/>.
/// It is an approximation for visual feedback, not a physical cloth simulation.
/// </summary>
public sealed class GarmentRenderer
{
    private readonly Project _project;
    private readonly EvaluatedProject _ev;
    private readonly GarmentRenderOptions _o;
    private readonly BodyModel _body;
    private readonly RasterImage _img;
    private readonly Dictionary<string, double[]> _groupCircumference = [];

    // camera
    private double _cosA, _sinA, _cosE, _sinE, _scale, _cx, _cy, _yCenter;
    private const double CameraDistance = 420;

    public GarmentRenderer(Project project, GarmentRenderOptions options)
    {
        _project = project;
        _o = options;
        _ev = ProjectEvaluator.Evaluate(project);
        _body = new BodyModel(_ev.Values, project.Preview.Mannequin == "female" || project.Audience == "women");
        _img = new RasterImage(options.Width, options.Height);
    }

    public static byte[] RenderPng(Project project, int width, int height, double angle, int? step = null) =>
        Render(project, new GarmentRenderOptions { Width = width, Height = height, Angle = angle, Step = step }).ToPng();

    public static RasterImage Render(Project project, GarmentRenderOptions options) => new GarmentRenderer(project, options).Run();

    // ================================================================== pipeline

    private RasterImage Run()
    {
        var bg = Rgb.FromHex(_project.Preview.Background);
        _img.Clear(bg * 1.03f, bg * 0.9f);

        var instances = BuildInstances();
        SetupCamera(instances);

        if (_o.ShowMannequin) DrawMannequin();
        foreach (var inst in instances) DrawPiece(inst);
        if (_o.ShowSeams) foreach (var inst in instances) DrawSeamLines(inst);
        if (_o.ShowEmbroidery) DrawEmbroidery(instances);
        if (_o.ShowAccessories) DrawAccessories(instances);
        return _img;
    }

    // ================================================================== piece instances & mapping

    private sealed class Instance
    {
        public required EvaluatedPiece Piece { get; init; }
        public required int Side { get; init; } // +1 primary, -1 mirrored copy
        public bool Primary { get; init; }
        public required Func<double, double, (Vec3 P, Vec3 N)?> Map { get; init; }
        public PieceTransform? Pose { get; set; }
        public Vec3 PoseCenter { get; set; }
        public required bool[] Mask { get; init; }
        public int MaskW { get; init; }
        public int MaskH { get; init; }
        public Rect Bounds { get; init; }
        public required FabricTexture Texture { get; init; }
        public Rgb InsideColor { get; init; }

        public bool Inside(double x, double y)
        {
            var mx = (int)((x - Bounds.X) / MaskCell);
            var my = (int)((y - Bounds.Y) / MaskCell);
            return (uint)mx < (uint)MaskW && (uint)my < (uint)MaskH && Mask[my * MaskW + mx];
        }
    }

    private const double MaskCell = 0.2;

    public static readonly string[] Regions =
        ["front", "back", "sleeve-left", "sleeve-right", "collar", "cuff-left", "cuff-right", "waistband", "hood", "leg-front", "leg-back", "pocket", "flat"];

    private static bool IsHalf(Piece p) => p.CutOnFold || p.MirroredPair;

    private static string Group(string region) => region switch
    {
        "front" or "back" => "torso",
        "leg-front" or "leg-back" => "legs",
        _ => region,
    };

    private List<Instance> BuildInstances()
    {
        var step = _o.Step is { } si && si >= 0 && si < _project.Instructions.Count ? _project.Instructions[si] : null;
        var pieces = _ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && p.Source.Placement.Region != "flat").ToList();
        if (step is { Pieces.Count: > 0 }) pieces = pieces.Where(p => step.Pieces.Contains(p.Source.Id)).ToList();

        ComputeCircumferences(pieces);

        var result = new List<Instance>();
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

            var (mask, mw, mh) = BuildMask(piece);
            var material = _project.FindMaterial(src.MaterialId);
            var tex = FabricTexture.For(material);
            var first = true;
            foreach (var side in sides)
            {
                var map = BuildMapper(piece, region, side);
                if (map == null) continue;
                var inst = new Instance
                {
                    Piece = piece, Side = side, Primary = first, Map = map, Mask = mask, MaskW = mw, MaskH = mh,
                    Bounds = piece.Bounds, Texture = tex, InsideColor = Rgb.FromHex(material?.Color ?? "#DDDDDD") * 0.55f,
                };
                first = false;
                if (step != null && step.Poses.TryGetValue(src.Id, out var pose))
                {
                    inst.Pose = pose;
                    var c = PatternRenderLabel(piece);
                    inst.PoseCenter = map(c.X, c.Y)?.P ?? new Vec3(0, _body.ChestY, 0);
                }
                result.Add(inst);
            }
        }
        return result;
    }

    private static Vec2 PatternRenderLabel(EvaluatedPiece p) => Export.PatternRenderer.LabelPoint(p);

    private static (bool[] Mask, int W, int H) BuildMask(EvaluatedPiece piece)
    {
        var b = piece.Bounds;
        var w = Math.Max(1, (int)Math.Ceiling(b.Width / MaskCell) + 1);
        var h = Math.Max(1, (int)Math.Ceiling(b.Height / MaskCell) + 1);
        var mask = new bool[w * h];
        var poly = piece.SeamLine;
        var xs = new List<double>();
        for (var y = 0; y < h; y++)
        {
            var sy = b.Y + (y + 0.5) * MaskCell;
            xs.Clear();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > sy) != (poly[j].Y > sy))
                    xs.Add(poly[i].X + (sy - poly[i].Y) / (poly[j].Y - poly[i].Y) * (poly[j].X - poly[i].X));
            xs.Sort();
            for (var k = 0; k + 1 < xs.Count; k += 2)
            {
                var x0 = Math.Max(0, (int)Math.Floor((xs[k] - b.X) / MaskCell));
                var x1 = Math.Min(w - 1, (int)Math.Ceiling((xs[k + 1] - b.X) / MaskCell));
                for (var x = x0; x <= x1; x++) mask[y * w + x] = true;
            }
        }
        return (mask, w, h);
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
        return Math.Clamp(c <= 0 ? 1.04 : c / perim, 1.035, 1.9);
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

    private Func<double, double, (Vec3 P, Vec3 N)?>? BuildMapper(EvaluatedPiece piece, string region, int side)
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
                // centre line: x of the fold edge if present, otherwise x = 0 (drafting convention), or the piece centre for full pieces
                var centre = 0.0;
                var fold = piece.Edges.FirstOrDefault(e => e.Source.IsFold);
                if (fold != null) centre = fold.Points.Average(p => p.X);
                else if (!IsHalf(src)) centre = b.X + b.Width / 2 + src.Placement.Offset;
                else if (b.X > 0.5 || b.Right < -0.5) centre = Math.Abs(b.X) < Math.Abs(b.Right) ? b.X : b.Right;
                // half pieces drafted with the centre on the right (x decreasing towards the side) are flipped
                var dir = b.X + b.Width / 2 >= centre ? 1.0 : -1.0;
                return (x, y) =>
                {
                    var depth = Depth(y);
                    var by = _body.NeckBaseY - depth;
                    var s = TorsoScale(depth);
                    var arc = (x - centre) * dir;
                    var ang = _body.ArcToAngle(Math.Min(by, _body.ShoulderY), arc, s);
                    if (isBack) ang = 180 - ang;
                    ang *= side;
                    return TorsoWrap(by, ang, s, 0.35);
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

    // ================================================================== camera

    private void SetupCamera(List<Instance> instances)
    {
        var a = _o.Angle * Math.PI / 180;
        var e = _o.Elevation * Math.PI / 180;
        _cosA = Math.Cos(a);
        _sinA = Math.Sin(a);
        _cosE = Math.Cos(e);
        _sinE = Math.Sin(e);

        // frame garment (vertical extent) + head
        double minY = double.MaxValue, maxY = double.MinValue;
        foreach (var inst in instances)
        {
            var b = inst.Bounds;
            for (var i = 0; i <= 4; i++)
            for (var j = 0; j <= 4; j++)
                if (inst.Map(b.X + b.Width * i / 4, b.Y + b.Height * j / 4) is { } m)
                {
                    minY = Math.Min(minY, m.P.Y);
                    maxY = Math.Max(maxY, m.P.Y);
                }
        }
        var headTop = _body.HeadCenter.Y + _body.HeadRadius + 4;
        if (minY == double.MaxValue)
        {
            minY = _body.CrotchY - 10;
            maxY = headTop;
        }
        maxY = Math.Max(maxY, headTop);
        minY = Math.Max(0, minY - 12);
        var span = Math.Max(60, maxY - minY);
        _yCenter = (minY + maxY) / 2;
        _scale = Math.Min(_o.Height * 0.92 / span, _o.Width * 0.92 / 110) * _o.Zoom;
        _cx = _o.Width / 2.0;
        _cy = _o.Height / 2.0;
    }

    /// <summary>World → view space (x right, y up, z towards camera).</summary>
    private Vec3 View(Vec3 p)
    {
        var x = p.X * _cosA - p.Z * _sinA;
        var z = p.X * _sinA + p.Z * _cosA;
        var y = p.Y - _yCenter;
        var y2 = y * _cosE - z * _sinE;
        var z2 = y * _sinE + z * _cosE;
        return new Vec3(x, y2, z2);
    }

    private Vec3 ViewDir(Vec3 n)
    {
        var x = n.X * _cosA - n.Z * _sinA;
        var z = n.X * _sinA + n.Z * _cosA;
        var y2 = n.Y * _cosE - z * _sinE;
        var z2 = n.Y * _sinE + z * _cosE;
        return new Vec3(x, y2, z2);
    }

    /// <summary>Projects a world point to screen (x, y) and depth (smaller = closer).</summary>
    private (double X, double Y, double Z) Project(Vec3 p)
    {
        var v = View(p);
        var f = CameraDistance / (CameraDistance - v.Z);
        return (_cx + v.X * f * _scale, _cy - v.Y * f * _scale, -v.Z);
    }

    // ================================================================== lighting

    private static readonly Vec3 KeyLight = new Vec3(-0.45, 0.6, 0.75).Normalized;
    private static readonly Vec3 FillLight = new Vec3(0.7, 0.15, 0.45).Normalized;
    private static readonly Vec3 RimLight = new Vec3(0.2, 0.5, -0.8).Normalized;

    private static Rgb Shade(Rgb albedo, Vec3 nView, float spec, float shininess, float sheen)
    {
        if (nView.Z < 0) nView = -nView * 0.6; // inside surfaces: dimmer
        var key = Math.Max(0, Vec3.Dot(nView, KeyLight));
        var fill = Math.Max(0, Vec3.Dot(nView, FillLight));
        var rim = Math.Max(0, Vec3.Dot(nView, RimLight));
        var diffuse = 0.32 + key * 0.62 + fill * 0.22 + rim * 0.1;
        var h = (KeyLight + new Vec3(0, 0, 1)).Normalized;
        var s = Math.Pow(Math.Max(0, Vec3.Dot(nView, h)), shininess) * spec;
        var grazing = Math.Pow(1 - Math.Abs(nView.Z), 3) * sheen;
        var c = albedo * (float)diffuse;
        return c + new Rgb(1, 1, 1) * (float)(s + grazing * 0.35);
    }

    // ================================================================== triangle rasterisation

    private struct V
    {
        public double X, Y, Z;    // screen + depth
        public double U, W;       // piece coordinates (cm)
        public Vec3 N;            // view-space normal
    }

    private void Raster(V a, V b, V c, Func<double, double, Vec3, Rgb?> shader)
    {
        var minX = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
        var maxX = Math.Min(_img.Width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        var minY = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        var maxY = Math.Min(_img.Height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        if (minX > maxX || minY > maxY) return;
        var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area) < 1e-9) return;
        var inv = 1 / area;
        for (var y = minY; y <= maxY; y++)
        {
            var py = y + 0.5;
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5;
                var w0 = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) * inv;
                var w1 = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) * inv;
                var w2 = 1 - w0 - w1;
                if (w0 < -1e-6 || w1 < -1e-6 || w2 < -1e-6) continue;
                var z = a.Z * w0 + b.Z * w1 + c.Z * w2;
                var i = y * _img.Width + x;
                if (z >= _img.Depth[i]) continue;
                var u = a.U * w0 + b.U * w1 + c.U * w2;
                var v = a.W * w0 + b.W * w1 + c.W * w2;
                var n = new Vec3(a.N.X * w0 + b.N.X * w1 + c.N.X * w2, a.N.Y * w0 + b.N.Y * w1 + c.N.Y * w2, a.N.Z * w0 + b.N.Z * w1 + c.N.Z * w2).Normalized;
                var col = shader(u, v, n);
                if (col == null) continue;
                _img.Depth[i] = (float)z;
                _img.Pixels[i] = col.Value.ToBgra();
            }
        }
    }

    // ================================================================== mannequin

    private static readonly Rgb SkinTone = new(0.86f, 0.83f, 0.79f);

    private void DrawMannequin()
    {
        var seg = _o.Draft ? 24 : 40;
        Rgb? Shader(double u, double v, Vec3 n) => Shade(SkinTone, n, 0.12f, 18, 0.05f);

        // torso as rings
        var rings = new List<(Vec3 P, Vec3 N)[]>();
        for (var y = _body.NeckBaseY + 1; y >= _body.CrotchY + 1.5; y -= _o.Draft ? 3 : 1.5)
        {
            var ring = new (Vec3, Vec3)[seg + 1];
            for (var i = 0; i <= seg; i++) ring[i] = _body.TorsoPoint(y, i * 360.0 / seg, 1);
            rings.Add(ring);
        }
        DrawRings(rings, Shader);

        // neck & head
        var neck = new List<(Vec3 P, Vec3 N)[]>();
        for (var y = _body.NeckBaseY + 9; y >= _body.NeckBaseY - 1; y -= 2)
        {
            var ring = new (Vec3, Vec3)[seg + 1];
            for (var i = 0; i <= seg; i++)
            {
                var r = i * 2 * Math.PI / seg;
                var n = new Vec3(Math.Sin(r), 0, Math.Cos(r));
                ring[i] = (new Vec3(0, y, -0.5) + n * (_body.NeckRadius * 0.92), n);
            }
            neck.Add(ring);
        }
        DrawRings(neck, Shader);
        var head = new List<(Vec3 P, Vec3 N)[]>();
        for (var la = 90; la >= -90; la -= _o.Draft ? 15 : 8)
        {
            var ring = new (Vec3, Vec3)[seg + 1];
            var lat = la * Math.PI / 180;
            for (var i = 0; i <= seg; i++)
            {
                var r = i * 2 * Math.PI / seg;
                var n = new Vec3(Math.Sin(r) * Math.Cos(lat), Math.Sin(lat), Math.Cos(r) * Math.Cos(lat));
                var p = _body.HeadCenter + new Vec3(n.X * _body.HeadRadius * 0.88, n.Y * _body.HeadRadius * 1.12, n.Z * _body.HeadRadius);
                ring[i] = (p, n);
            }
            head.Add(ring);
        }
        DrawRings(head, Shader);

        // arms
        foreach (var side in new[] { -1, 1 })
        {
            var arm = new List<(Vec3 P, Vec3 N)[]>();
            for (var s = -4.0; s <= _body.ArmLength + 16; s += _o.Draft ? 4 : 2)
            {
                var ring = new (Vec3, Vec3)[seg + 1];
                var handScale = s > _body.ArmLength ? 1.15 - (s - _body.ArmLength) / 16 * 0.6 : 1;
                for (var i = 0; i <= seg; i++) ring[i] = _body.ArmPoint(side, Math.Min(s, _body.ArmLength + 15), i * 360.0 / seg, handScale);
                arm.Add(ring);
            }
            DrawRings(arm, Shader);

            var leg = new List<(Vec3 P, Vec3 N)[]>();
            var legLen = _body.HipJoint(side).Y;
            for (var s = 0.0; s <= legLen; s += _o.Draft ? 5 : 2.5)
            {
                var ring = new (Vec3, Vec3)[seg + 1];
                for (var i = 0; i <= seg; i++) ring[i] = _body.LegPoint(side, s, i * 360.0 / seg, 1);
                leg.Add(ring);
            }
            DrawRings(leg, Shader);
        }
    }

    private void DrawRings(List<(Vec3 P, Vec3 N)[]> rings, Func<double, double, Vec3, Rgb?> shader)
    {
        for (var r = 0; r + 1 < rings.Count; r++)
        {
            var a = rings[r];
            var b = rings[r + 1];
            for (var i = 0; i + 1 < a.Length; i++)
            {
                var v00 = Vert(a[i]);
                var v01 = Vert(a[i + 1]);
                var v10 = Vert(b[i]);
                var v11 = Vert(b[i + 1]);
                Raster(v00, v01, v11, shader);
                Raster(v00, v11, v10, shader);
            }
        }

        V Vert((Vec3 P, Vec3 N) pn)
        {
            var (x, y, z) = Project(pn.P);
            return new V { X = x, Y = y, Z = z, N = ViewDir(pn.N) };
        }
    }

    // ================================================================== garment pieces

    private (Vec3 P, Vec3 N)? MapPosed(Instance inst, double x, double y)
    {
        var m = inst.Map(x, y);
        if (m == null || inst.Pose == null) return m;
        var pose = inst.Pose;
        var p = m.Value.P - inst.PoseCenter;
        var n = m.Value.N;
        (p, n) = (Rotate(p, pose), Rotate(n, pose));
        if (pose.Flipped) n = -n;
        return (p + inst.PoseCenter + new Vec3(pose.X, pose.Y, pose.Z), n);
    }

    private static Vec3 Rotate(Vec3 v, PieceTransform t)
    {
        double rx = t.RotX * Math.PI / 180, ry = t.RotY * Math.PI / 180, rz = t.RotZ * Math.PI / 180;
        var (c, s) = (Math.Cos(rx), Math.Sin(rx));
        v = new Vec3(v.X, v.Y * c - v.Z * s, v.Y * s + v.Z * c);
        (c, s) = (Math.Cos(ry), Math.Sin(ry));
        v = new Vec3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
        (c, s) = (Math.Cos(rz), Math.Sin(rz));
        return new Vec3(v.X * c - v.Y * s, v.X * s + v.Y * c, v.Z);
    }

    private void DrawPiece(Instance inst)
    {
        var b = inst.Bounds;
        var cell = _o.Draft ? 2.0 : 1.0;
        var nx = Math.Max(2, (int)Math.Ceiling(b.Width / cell) + 1);
        var ny = Math.Max(2, (int)Math.Ceiling(b.Height / cell) + 1);
        var grid = new V?[nx + 1, ny + 1];
        for (var j = 0; j <= ny; j++)
        for (var i = 0; i <= nx; i++)
        {
            var x = Math.Min(b.Right, b.X + i * cell);
            var y = Math.Min(b.Bottom, b.Y + j * cell);
            var m = MapPosed(inst, x, y);
            if (m == null) continue;
            var (sx, sy, sz) = Project(m.Value.P);
            grid[i, j] = new V { X = sx, Y = sy, Z = sz, U = x, W = y, N = ViewDir(m.Value.N) };
        }

        var tex = inst.Texture;
        var mirror = inst.Side < 0;
        Rgb? Shader(double u, double v, Vec3 n)
        {
            if (!inst.Inside(u, v)) return null;
            var (col, bump) = tex.Sample(mirror ? -u : u, v, PxPerCm);
            var c = Shade(col, n, tex.Specular * (0.6f + bump * 0.8f), tex.Shininess, tex.Sheen);
            if (n.Z < 0) c = c * 0.75f; // inside of the garment
            return c;
        }

        for (var j = 0; j < ny; j++)
        for (var i = 0; i < nx; i++)
        {
            if (grid[i, j] is not { } a || grid[i + 1, j] is not { } bb || grid[i, j + 1] is not { } c || grid[i + 1, j + 1] is not { } d) continue;
            // skip cells entirely outside the piece (fast reject on the mask at the cell's corners and centre)
            if (!AnyInside(inst, a.U, a.W, d.U, d.W)) continue;
            Raster(a, bb, d, Shader);
            Raster(a, d, c, Shader);
        }
    }

    private static bool AnyInside(Instance inst, double x0, double y0, double x1, double y1)
    {
        for (var k = 0; k <= 2; k++)
        for (var l = 0; l <= 2; l++)
            if (inst.Inside(x0 + (x1 - x0) * k / 2, y0 + (y1 - y0) * l / 2)) return true;
        return false;
    }

    // ================================================================== lines in 3D (seams, stitches, embroidery)

    private void Line3D(Vec3 a, Vec3 b, double widthPx, Rgb color, float alpha = 1, double bias = 0.8)
    {
        var (ax, ay, az) = Project(a);
        var (bx, by, bz) = Project(b);
        var len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        var steps = Math.Max(1, (int)Math.Ceiling(len / Math.Max(0.6, widthPx * 0.4)));
        var r = widthPx / 2;
        for (var k = 0; k <= steps; k++)
        {
            var t = k / (double)steps;
            var x = ax + (bx - ax) * t;
            var y = ay + (by - ay) * t;
            var z = az + (bz - az) * t - bias;
            StampDisc(x, y, z, r, color, alpha);
        }
    }

    private void StampDisc(double cx, double cy, double z, double r, Rgb color, float alpha)
    {
        var x0 = Math.Max(0, (int)(cx - r - 1));
        var x1 = Math.Min(_img.Width - 1, (int)(cx + r + 1));
        var y0 = Math.Max(0, (int)(cy - r - 1));
        var y1 = Math.Min(_img.Height - 1, (int)(cy + r + 1));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var i = y * _img.Width + x;
            if (z > _img.Depth[i]) continue;
            var d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
            var cov = Math.Clamp(r + 0.5 - d, 0, 1);
            if (cov > 0) _img.Blend(x, y, color, (float)cov * alpha);
        }
    }

    private double PxPerCm => _scale;

    private void DrawSeamLines(Instance inst)
    {
        var material = _project.FindMaterial(inst.Piece.Source.MaterialId);
        var seamShade = Rgb.FromHex(material?.Color ?? "#DDDDDD") * 0.55f;
        // subtle seam line along every edge
        foreach (var e in inst.Piece.Edges)
        {
            if (e.Source.IsFold) continue;
            DrawPolyline3D(inst, e.Points, 1.1, seamShade, 0.55f, dashCm: 0);
        }

        // topstitching along seams of this piece
        foreach (var seam in _project.Seams)
        {
            foreach (var (pieceId, edge) in new[] { (seam.PieceA, seam.EdgeA), (seam.PieceB, seam.EdgeB) })
            {
                if (pieceId != inst.Piece.Source.Id || seam.TopstitchRows <= 0 || edge >= inst.Piece.Edges.Count) continue;
                var thread = Rgb.FromHex(string.IsNullOrEmpty(seam.ThreadColor) ? _project.ThreadColor : seam.ThreadColor);
                for (var row = 1; row <= seam.TopstitchRows; row++)
                {
                    var off = InsetEdge(inst.Piece, edge, seam.TopstitchDistance * row);
                    DrawPolyline3D(inst, off, Math.Max(1.2, 0.09 * PxPerCm), thread, 1, dashCm: seam.StitchLength / 10);
                }
            }
        }
    }

    /// <summary>Edge polyline moved into the piece by d cm.</summary>
    private static List<Vec2> InsetEdge(EvaluatedPiece piece, int edgeIndex, double d)
    {
        var e = piece.Edges[edgeIndex].Points;
        var sign = Polygon.SignedArea(piece.SeamLine) > 0 ? 1.0 : -1.0;
        var result = new List<Vec2>(e.Count);
        for (var i = 0; i < e.Count; i++)
        {
            var a = e[Math.Max(0, i - 1)];
            var b = e[Math.Min(e.Count - 1, i + 1)];
            var n = (b - a).Normalized.Perp * sign;
            result.Add(e[i] + n * d);
        }
        // shorten slightly at both ends so stitches stay inside corners
        return result;
    }

    private void DrawPolyline3D(Instance inst, IReadOnlyList<Vec2> pts, double widthPx, Rgb color, float alpha, double dashCm)
    {
        // resample at small spacing so lines follow the curved surface
        var dense = Resample(pts, 0.5);
        double acc = 0;
        for (var i = 0; i + 1 < dense.Count; i++)
        {
            var segLen = Vec2.Distance(dense[i], dense[i + 1]);
            var draw = dashCm <= 0 || (int)(acc / dashCm) % 3 != 2;
            acc += segLen;
            if (!draw) continue;
            var a = MapPosed(inst, dense[i].X, dense[i].Y);
            var b = MapPosed(inst, dense[i + 1].X, dense[i + 1].Y);
            if (a == null || b == null) continue;
            Line3D(a.Value.P + a.Value.N * 0.05, b.Value.P + b.Value.N * 0.05, widthPx, color, alpha);
        }
    }

    private static List<Vec2> Resample(IReadOnlyList<Vec2> pts, double step)
    {
        var result = new List<Vec2>();
        if (pts.Count == 0) return result;
        result.Add(pts[0]);
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            var len = Vec2.Distance(pts[i], pts[i + 1]);
            var n = Math.Max(1, (int)Math.Ceiling(len / step));
            for (var k = 1; k <= n; k++) result.Add(Vec2.Lerp(pts[i], pts[i + 1], k / (double)n));
        }
        return result;
    }

    // ================================================================== embroidery

    private void DrawEmbroidery(List<Instance> instances)
    {
        foreach (var emb in _project.Embroideries)
        {
            var inst = instances.FirstOrDefault(i => i.Piece.Source.Id == emb.PieceId && i.Primary);
            if (inst == null) continue;
            foreach (var s in emb.Strokes)
            {
                var pts = new List<Vec2>();
                for (var i = 0; i + 1 < s.Points.Count; i += 2) pts.Add(new Vec2(s.Points[i], s.Points[i + 1]));
                if (pts.Count < 2) continue;
                if (s.Closed) pts.Add(pts[0]);
                var color = Rgb.FromHex(s.Color);
                var w = Math.Max(1.2, s.Width / 10 * PxPerCm);
                switch (s.Stitch)
                {
                    case "running":
                    case "backstitch":
                        DrawPolyline3D(inst, pts, Math.Max(1.2, w * 0.6), color, 1, dashCm: s.Stitch == "running" ? 0.35 : 0.25);
                        break;
                    case "french-knot":
                        foreach (var p in Resample(pts, 0.6))
                            if (MapPosed(inst, p.X, p.Y) is { } m) KnotAt(m.P + m.N * 0.15, w * 0.9, color);
                        break;
                    case "cross":
                        foreach (var p in Resample(pts, 0.45))
                        {
                            var d = 0.16;
                            if (MapPosed(inst, p.X - d, p.Y - d) is { } a1 && MapPosed(inst, p.X + d, p.Y + d) is { } b1)
                                Line3D(a1.P + a1.N * 0.1, b1.P + b1.N * 0.1, w * 0.45, color);
                            if (MapPosed(inst, p.X + d, p.Y - d) is { } a2 && MapPosed(inst, p.X - d, p.Y + d) is { } b2)
                                Line3D(a2.P + a2.N * 0.1, b2.P + b2.N * 0.1, w * 0.45, color);
                        }
                        break;
                    case "fill" when s.Closed:
                    {
                        // satin fill: parallel stitches across the shape
                        var bounds = Rect.FromPoints(pts);
                        for (var y = bounds.Y; y <= bounds.Bottom; y += 0.12)
                        {
                            var xs = new List<double>();
                            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                                if ((pts[i].Y > y) != (pts[j].Y > y))
                                    xs.Add(pts[i].X + (y - pts[i].Y) / (pts[j].Y - pts[i].Y) * (pts[j].X - pts[i].X));
                            xs.Sort();
                            for (var k = 0; k + 1 < xs.Count; k += 2)
                                DrawPolyline3D(inst, [new Vec2(xs[k], y), new Vec2(xs[k + 1], y)], Math.Max(1, 0.1 * PxPerCm), color * (0.92f + (float)((y * 7) % 1) * 0.12f), 1, 0);
                        }
                        DrawPolyline3D(inst, pts, w * 0.5, color * 0.8f, 1, 0);
                        break;
                    }
                    default: // satin, chain, stem
                        DrawPolyline3D(inst, pts, w, color * 0.85f, 1, 0);
                        DrawPolyline3D(inst, pts, Math.Max(1, w * 0.35), Rgb.Lerp(color, new Rgb(1, 1, 1), 0.35f), 0.8f, s.Stitch == "chain" ? 0.2 : 0);
                        break;
                }
            }
        }
    }

    private void KnotAt(Vec3 p, double r, Rgb color)
    {
        var (x, y, z) = Project(p);
        StampDisc(x, y, z - 1, r, color * 0.8f, 1);
        StampDisc(x - r * 0.25, y - r * 0.25, z - 1.1, r * 0.4, Rgb.Lerp(color, new Rgb(1, 1, 1), 0.5f), 0.8f);
    }

    // ================================================================== accessories

    private void DrawAccessories(List<Instance> instances)
    {
        foreach (var acc in _project.Accessories)
        {
            var inst = instances.FirstOrDefault(i => i.Piece.Source.Id == acc.PieceId && i.Primary);
            if (inst == null) continue;
            var color = Rgb.FromHex(acc.Color);
            var metal = acc.Finish == "metal";
            switch (acc.Type)
            {
                case AccessoryTypes.Zipper or AccessoryTypes.Ribbon or AccessoryTypes.Lace or AccessoryTypes.Fringe or AccessoryTypes.Drawstring
                    when AccessoryGeometry.Line(_project, acc) is var (a, b):
                    DrawLinearAccessory(inst, acc, a, b, color, metal);
                    break;
                default:
                    foreach (var pos in AccessoryGeometry.Positions(_project, acc))
                    {
                        if (MapPosed(inst, pos.X, pos.Y) is not { } m) continue;
                        DrawPointAccessory(acc, m.P + m.N * 0.4, m.N, color, metal);
                    }
                    break;
            }
        }
    }

    private void DrawPointAccessory(Accessory acc, Vec3 p, Vec3 n, Rgb color, bool metal)
    {
        var (x, y, z) = Project(p);
        var nv = ViewDir(n);
        if (nv.Z < -0.2) return; // facing away
        var r = acc.Size / 2 * PxPerCm;
        var squash = Math.Clamp(Math.Abs(nv.Z), 0.25, 1);
        var light = (float)(0.75 + 0.25 * Math.Max(0, Vec3.Dot(nv, KeyLight)));
        switch (acc.Type)
        {
            case AccessoryTypes.Button:
            {
                Ellipse(x, y, z, r, r * squash, color * 0.7f * light);
                Ellipse(x, y, z - 0.01, r * 0.82, r * 0.82 * squash, color * light);
                for (var k = 0; k < 4; k++)
                {
                    var hx = x + ((k & 1) * 2 - 1) * r * 0.22;
                    var hy = y + ((k >> 1) * 2 - 1) * r * 0.22 * squash;
                    Ellipse(hx, hy, z - 0.02, r * 0.09, r * 0.09 * squash, color * 0.35f);
                }
                Highlight(x, y, z, r, squash, acc.Finish is "pearl" or "metal" or "horn" ? 0.55f : 0.3f);
                break;
            }
            case AccessoryTypes.Rivet:
            case AccessoryTypes.Snap:
            {
                var c = metal || acc.Type == AccessoryTypes.Rivet ? Rgb.Lerp(color, new Rgb(0.75f, 0.62f, 0.35f), 0.4f) : color;
                Ellipse(x, y, z, r, r * squash, c * 0.6f * light);
                Ellipse(x, y, z - 0.01, r * 0.7, r * 0.7 * squash, c * light);
                Highlight(x, y, z, r, squash, 0.7f);
                break;
            }
            case AccessoryTypes.Patch:
            case AccessoryTypes.Label:
            {
                var w = r * 2;
                var h = acc.Type == AccessoryTypes.Label ? r * 0.8 : r * 1.4;
                RectFill(x - w / 2, y - h * squash / 2, w, h * squash, z, color * light);
                // stitched border
                var thread = Rgb.Lerp(color, new Rgb(0.1f, 0.1f, 0.1f), 0.6f);
                for (var k = 0; k < 40; k += 2)
                {
                    var t0 = k / 40.0;
                    var t1 = (k + 1) / 40.0;
                    var (ax, ay) = RectPerimeter(x, y, w * 0.9, h * 0.9 * squash, t0);
                    var (bx, by) = RectPerimeter(x, y, w * 0.9, h * 0.9 * squash, t1);
                    _img.Line(ax, ay, bx, by, Math.Max(1, PxPerCm * 0.06), thread);
                }
                if (!string.IsNullOrEmpty(acc.Text))
                {
                    var th = Math.Min(h * 0.35, w * 0.9 / Math.Max(1, StrokeFont.MeasureWidth(acc.Text, 1)));
                    var tw = StrokeFont.MeasureWidth(acc.Text, th);
                    var textColor = color.Luminance > 0.5f ? new Rgb(0.12f, 0.12f, 0.14f) : new Rgb(0.96f, 0.96f, 0.94f);
                    foreach (var stroke in StrokeFont.LayoutPoints(acc.Text, x - tw / 2, y - th * squash / 2, th))
                        for (var i = 0; i + 1 < stroke.Count; i++)
                            _img.Line(stroke[i].X, y + (stroke[i].Y - y) * squash, stroke[i + 1].X, y + (stroke[i + 1].Y - y) * squash, Math.Max(1, th * 0.13), textColor);
                }
                break;
            }
            case AccessoryTypes.Buckle:
            {
                var w = r * 2;
                var h = r * 1.4 * squash;
                var c = metal ? new Rgb(0.78f, 0.78f, 0.8f) : color;
                RectFill(x - w / 2, y - h / 2, w, h, z, c * 0.7f * light);
                RectFill(x - w / 2 + w * 0.18, y - h / 2 + h * 0.2, w * 0.64, h * 0.6, z - 0.01, new Rgb(0.2f, 0.2f, 0.22f));
                _img.Line(x, y - h * 0.3, x, y + h * 0.3, Math.Max(1.5, w * 0.06), c * light);
                break;
            }
            case AccessoryTypes.Clip:
            {
                var c = metal ? new Rgb(0.8f, 0.8f, 0.82f) : color;
                RectFill(x - r * 0.35, y - r, r * 0.7, r * 2 * squash, z, c * light);
                Highlight(x, y, z, r * 0.4, squash, 0.6f);
                break;
            }
            default:
                Ellipse(x, y, z, r, r * squash, color * light);
                break;
        }
    }

    private void DrawLinearAccessory(Instance inst, Accessory acc, Vec2 a, Vec2 b, Rgb color, bool metal)
    {
        var pts = Resample([a, b], 0.4);
        var mapped = pts.Select(p => MapPosed(inst, p.X, p.Y)).Where(m => m != null).Select(m => (m!.Value.P + m.Value.N * 0.45, m.Value.N)).ToList();
        if (mapped.Count < 2) return;
        switch (acc.Type)
        {
            case AccessoryTypes.Zipper:
            {
                var tape = color;
                var teeth = metal ? new Rgb(0.82f, 0.74f, 0.5f) : Rgb.Lerp(color, new Rgb(1, 1, 1), 0.15f);
                for (var i = 0; i + 1 < mapped.Count; i++) Line3D(mapped[i].Item1, mapped[i + 1].Item1, 1.6 * PxPerCm, tape, 1, 0.3);
                for (var i = 0; i + 1 < mapped.Count; i++) Line3D(mapped[i].Item1, mapped[i + 1].Item1, 0.45 * PxPerCm, teeth, 1, 0.4);
                for (var i = 0; i < mapped.Count; i += 1)
                {
                    var (px, py, pz) = Project(mapped[i].Item1);
                    StampDisc(px, py, pz - 0.5, Math.Max(0.8, 0.09 * PxPerCm), teeth * 0.6f, 1);
                }
                // puller
                var (sx, sy, sz) = Project(mapped[0].Item1);
                RectFill(sx - 0.35 * PxPerCm, sy, 0.7 * PxPerCm, 2.2 * PxPerCm, sz - 0.6, new Rgb(0.7f, 0.7f, 0.72f));
                break;
            }
            case AccessoryTypes.Ribbon:
                for (var i = 0; i + 1 < mapped.Count; i++)
                {
                    Line3D(mapped[i].Item1, mapped[i + 1].Item1, acc.Size * PxPerCm, color * 0.9f, 1, 0.3);
                    Line3D(mapped[i].Item1, mapped[i + 1].Item1, acc.Size * PxPerCm * 0.3, Rgb.Lerp(color, new Rgb(1, 1, 1), 0.3f), 0.6f, 0.35);
                }
                break;
            case AccessoryTypes.Lace:
                for (var i = 0; i + 1 < mapped.Count; i++) Line3D(mapped[i].Item1, mapped[i + 1].Item1, acc.Size * PxPerCm, color, 0.9f, 0.3);
                for (var i = 0; i < mapped.Count; i += 2)
                {
                    var (px, py, pz) = Project(mapped[i].Item1);
                    StampDisc(px, py, pz - 0.5, acc.Size * PxPerCm * 0.18, color * 0.55f, 0.8f);
                    StampDisc(px, py + acc.Size * PxPerCm * 0.5, pz - 0.5, acc.Size * PxPerCm * 0.25, color, 1);
                }
                break;
            case AccessoryTypes.Fringe:
                for (var i = 0; i < mapped.Count; i++)
                {
                    var (px, py, pz) = Project(mapped[i].Item1);
                    for (var k = 0; k < 3; k++)
                    {
                        var dx = (k - 1) * 0.12 * PxPerCm;
                        _img.Line(px + dx, py, px + dx * 1.4, py + acc.Size * PxPerCm, Math.Max(1, 0.08 * PxPerCm), color * (0.8f + k * 0.08f));
                    }
                    _ = pz;
                }
                break;
            case AccessoryTypes.Drawstring:
                for (var i = 0; i + 1 < mapped.Count; i++)
                {
                    Line3D(mapped[i].Item1, mapped[i + 1].Item1, Math.Max(2, acc.Size * 0.5 * PxPerCm), color * 0.85f, 1, 0.4);
                    Line3D(mapped[i].Item1, mapped[i + 1].Item1, Math.Max(1, acc.Size * 0.15 * PxPerCm), Rgb.Lerp(color, new Rgb(1, 1, 1), 0.4f), 0.7f, 0.45);
                }
                foreach (var end in new[] { mapped[0].Item1, mapped[^1].Item1 })
                {
                    var (px, py, pz) = Project(end);
                    RectFill(px - 0.15 * PxPerCm, py, 0.3 * PxPerCm, 2.5 * PxPerCm, pz - 1, color * 0.8f);
                    RectFill(px - 0.18 * PxPerCm, py + 2.5 * PxPerCm, 0.36 * PxPerCm, 0.9 * PxPerCm, pz - 1, new Rgb(0.75f, 0.75f, 0.78f));
                }
                break;
        }
    }

    private void Ellipse(double cx, double cy, double z, double rx, double ry, Rgb c)
    {
        var x0 = Math.Max(0, (int)(cx - rx - 1));
        var x1 = Math.Min(_img.Width - 1, (int)(cx + rx + 1));
        var y0 = Math.Max(0, (int)(cy - ry - 1));
        var y1 = Math.Min(_img.Height - 1, (int)(cy + ry + 1));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var i = y * _img.Width + x;
            if (z - 1 > _img.Depth[i]) continue;
            var dx = (x + 0.5 - cx) / Math.Max(0.5, rx);
            var dy = (y + 0.5 - cy) / Math.Max(0.5, ry);
            var d = Math.Sqrt(dx * dx + dy * dy);
            var cov = Math.Clamp((1 - d) * Math.Min(rx, ry) + 0.5, 0, 1);
            if (cov > 0) _img.Blend(x, y, c, (float)cov);
        }
    }

    private void Highlight(double x, double y, double z, double r, double squash, float strength) =>
        Ellipse(x - r * 0.3, y - r * 0.3 * squash, z - 0.05, r * 0.25, r * 0.18 * squash, new Rgb(1, 1, 1) * strength + new Rgb(0.5f, 0.5f, 0.5f) * (1 - strength));

    private void RectFill(double x, double y, double w, double h, double z, Rgb c)
    {
        var x0 = Math.Max(0, (int)x);
        var x1 = Math.Min(_img.Width - 1, (int)(x + w));
        var y0 = Math.Max(0, (int)y);
        var y1 = Math.Min(_img.Height - 1, (int)(y + h));
        for (var yy = y0; yy <= y1; yy++)
        for (var xx = x0; xx <= x1; xx++)
        {
            var i = yy * _img.Width + xx;
            if (z - 1 > _img.Depth[i]) continue;
            _img.Pixels[i] = c.ToBgra();
        }
    }

    private static (double X, double Y) RectPerimeter(double cx, double cy, double w, double h, double t)
    {
        var per = 2 * (w + h);
        var d = t * per;
        if (d < w) return (cx - w / 2 + d, cy - h / 2);
        d -= w;
        if (d < h) return (cx + w / 2, cy - h / 2 + d);
        d -= h;
        if (d < w) return (cx + w / 2 - d, cy + h / 2);
        d -= w;
        return (cx - w / 2, cy + h / 2 - d);
    }
}
