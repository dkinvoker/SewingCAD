using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Small fluent helper around <see cref="ProjectEditor"/> used to author pattern blocks and sample projects.</summary>
public sealed class PieceBuilder(Project project, Piece piece)
{
    public Project Project { get; } = project;
    public Piece Piece { get; } = piece;
    public string Id => Piece.Id;

    public PieceBuilder Pt(string name, string x, string y, bool construction = false)
    {
        ProjectEditor.SetPoint(Project, Piece.Id, name, x, y, construction);
        return this;
    }

    public PieceBuilder Outline(params string[] points)
    {
        ProjectEditor.SetOutlineFromPoints(Project, Piece.Id, points);
        return this;
    }

    /// <summary>Makes the outline edge starting at point `from` a quadratic curve.</summary>
    public PieceBuilder Q(string from, string control)
    {
        var i = EdgeFrom(from);
        ProjectEditor.SetEdgeCurve(Project, Piece.Id, i, SegmentKind.Quadratic, control, null);
        return this;
    }

    public PieceBuilder C(string from, string c1, string c2)
    {
        var i = EdgeFrom(from);
        ProjectEditor.SetEdgeCurve(Project, Piece.Id, i, SegmentKind.Cubic, c1, c2);
        return this;
    }

    public PieceBuilder Fold(string from)
    {
        Piece.Outline[EdgeFrom(from)].IsFold = true;
        Piece.CutOnFold = true;
        return this;
    }

    public PieceBuilder Sa(string from, string allowance, string? label = null)
    {
        var e = Piece.Outline[EdgeFrom(from)];
        e.SeamAllowance = allowance;
        if (label != null) e.Label = label;
        return this;
    }

    public PieceBuilder Label(string from, string label)
    {
        Piece.Outline[EdgeFrom(from)].Label = label;
        return this;
    }

    public PieceBuilder Line(string from, string to, string? label = null)
    {
        ProjectEditor.AddSegment(Project, Piece.Id, from, to, isInternal: true, label: label);
        return this;
    }

    public PieceBuilder Grain(string x, string y1, string y2)
    {
        Pt("G1", x, y1, true).Pt("G2", x, y2, true);
        Piece.Grainline = ["G1", "G2"];
        return this;
    }

    public PieceBuilder Notch(params string[] pts)
    {
        Piece.Notches.AddRange(pts);
        return this;
    }

    public PieceBuilder Place(string region, double top = 0, double offset = 0, bool mirror = false)
    {
        // keep the other placement flags (Folded, Hidden) that may have been set before
        var pl = Piece.Placement ??= new Placement();
        pl.Region = region;
        pl.Top = top;
        pl.Offset = offset;
        pl.Mirror = mirror;
        return this;
    }

    public PieceBuilder Cut(int count, bool pair = false)
    {
        Piece.CutCount = count;
        Piece.MirroredPair = pair;
        return this;
    }

    public PieceBuilder Allowance(string sa)
    {
        Piece.SeamAllowance = sa;
        return this;
    }

    public PieceBuilder At(double x, double y)
    {
        Piece.LayoutX = x;
        Piece.LayoutY = y;
        return this;
    }

    public PieceBuilder Note(string text)
    {
        Piece.Notes = text;
        return this;
    }

    public int EdgeFrom(string from)
    {
        var i = Piece.Outline.FindIndex(s => s.From == from);
        if (i < 0) throw new InvalidOperationException($"{Piece.Name}: no edge from {from}");
        return i;
    }
}

public static class Blocks
{
    private static string L(string english) => CoreText.T(english);

    public static PieceBuilder Piece(Project p, string id, string name, string material) =>
        new(p, ProjectEditor.AddPiece(p, name, material, id));

    public sealed class BodiceOptions
    {
        public string Q { get; init; } = "q";               // quarter chest incl. ease
        public string Length { get; init; } = "length";
        public string NeckW { get; init; } = "neckW";
        public string NeckDepth { get; init; } = "neckW + 1";
        /// <summary>Slope of the shoulder in degrees; the front shoulder slopes more than the back one.</summary>
        public string ShoulderAngle { get; init; } = "";
        public string ShoulderLen { get; init; } = "shoulder";
        /// <summary>Flat part of the armhole at the underarm, as a part of the distance from shoulder to side; more for narrow straps.</summary>
        public string ArmholeWidth { get; init; } = "0.2";
        public string ArmDepth { get; init; } = "armDepth";
        public string HemFlare { get; init; } = "1";
        public string Tail { get; init; } = "0";
        /// <summary>Button extension beyond the centre front (0 = cut on fold).</summary>
        public string? Extension { get; init; }
        public string? WaistIn { get; init; }
        /// <summary>Half width of the half piece at the hip line (20 cm below the waist); the hem flares from there.</summary>
        public string? Hip { get; init; }
        /// <summary>The neckline is one straight line from the shoulder to the centre front.</summary>
        public bool VNeck { get; init; }
        public bool Back { get; init; }
        /// <summary>Centre edge is a seam / opening (zip, cut as a pair) instead of a fold.</summary>
        public bool OpenCentre { get; init; }
        /// <summary>Extra length of the side seam, taken up again by a bust dart.</summary>
        public string SideDrop { get; init; } = "0";
    }

    public const string FrontShoulderAngle = "21";
    public const string BackShoulderAngle = "15";

    /// <summary>
    /// Half bodice: centre line at x = 0, side seam at x ≈ q. Edges (from): CN neck, NS shoulder, SH armhole, AP side
    /// (then WS and HP when the waist or hip is shaped), HS hem, then centre (fold) or extension. Neckline and armhole meet the
    /// shoulder at right angles and the hem meets the side at one, so that front and back continue each other without a corner.
    /// </summary>
    public static PieceBuilder Bodice(Project p, string id, string name, string material, BodiceOptions o)
    {
        var angle = o.ShoulderAngle.Length > 0 ? o.ShoulderAngle : o.Back ? BackShoulderAngle : FrontShoulderAngle;
        var drop = o.SideDrop == "0" ? "" : $" + {o.SideDrop}";
        var wide = o.Hip ?? o.Q;
        var b = Piece(p, id, name, material)
            .Pt("CN", "0", o.NeckDepth)
            .Pt("NS", o.NeckW, "0")
            .Pt("SH", $"NS.x + {Term(o.ShoulderLen)}*cos({angle})", $"{Term(o.ShoulderLen)}*sin({angle})")
            .Pt("AP", o.Q, o.ArmDepth);
        var outline = new List<string> { "CN", "NS", "SH", "AP" };
        if (o.WaistIn != null)
        {
            b.Pt("WS", $"{o.Q} - {o.WaistIn}", (o.Hip != null ? "backLength" : $"armDepth + (({o.Length}) - armDepth) * 0.45") + drop);
            outline.Add("WS");
        }
        if (o.Hip != null)
        {
            b.Pt("HP", o.Hip, "backLength + 20" + drop);
            outline.Add("HP");
        }
        var above = outline[^1]; // the side seam ends in the line from here to the hem
        // a flared side is longer than the centre, so the hem rises towards it
        b.Pt("HS", Plus(wide, o.HemFlare), LessHemRise($"{o.Length}{drop}", o.HemFlare, "HS", $"{Term(o.Length)} - {(o.Hip != null ? "HP.y" : "AP.y")}"))
            .Pt("CH", "0", Plus(o.Length, o.Tail));
        outline.AddRange(["HS", "CH"]);
        if (o.Extension != null)
        {
            b.Pt("EH", $"-{o.Extension}", "CH.y").Pt("EN", $"-{o.Extension}", "CN.y");
            outline.AddRange(["EH", "EN"]);
        }
        b.Outline([.. outline]);
        if (!o.VNeck) b.Neckline(angle);
        b.Armhole("SH", angle, o.Back, o.ArmholeWidth).Hem("HS", above, "CH");
        if (o.OpenCentre) b.Label("CH", o.Back ? L("centre back") : L("centre front")).Cut(2, pair: true);
        else if (o.Extension == null) b.Fold("CH");
        else b.Label("EH", o.Back ? "" : L("front edge")).Cut(2, pair: true);
        b.Label("CN", L("neckline")).Label("NS", L("shoulder")).Label("SH", L("armhole")).Label("HS", L("hem"));
        for (var i = 3; outline[i] != "HS"; i++) b.Label(outline[i], L("side"));
        b.Sa("HS", "2", L("hem"));
        b.Grain($"{o.Q} * 0.45", "armDepth", $"{o.Length} - 8");
        b.Notch("AP");
        b.Place(o.Back ? "back" : "front");
        return b;
    }

    // ---------------------------------------------------------------- curves shared by the blocks

    private const string HemHandle = "0.3"; // length of the straight start of a hem curve, as a part of the hem width

    /// <summary>"a + b" without the noise: "a + 0" is "a", "a + -1" is "a - 1".</summary>
    private static string Plus(string a, string b) => b == "0" ? a : b.StartsWith('-') && IsAtom(b[1..]) ? $"{a} - {b[1..]}" : $"{a} + {b}";

    /// <summary>A formula as a factor of a product: in parentheses only when it needs them.</summary>
    private static string Term(string formula) => IsAtom(formula) ? formula : $"({formula})";

    private static bool IsAtom(string formula) => formula.Length > 0 && formula.All(c => char.IsLetterOrDigit(c) || c is '_' or '.');

    /// <summary>The height of a hem point at the side: <paramref name="y"/> less the rise that keeps the hem square to a flared side.</summary>
    private static string LessHemRise(string y, string flare, string side, string height)
    {
        if (flare == "0") return y;
        var inwards = flare.StartsWith('-') && IsAtom(flare[1..]);
        var amount = inwards ? flare[1..] : flare;
        var factor = amount == "1" ? "" : Term(amount) + "*";
        return $"{y} {(inwards ? "+" : "-")} {factor}{side}.x*{HemHandle}/({height})";
    }

    /// <summary>Neckline curve CN → NS: horizontal at the centre and square to a shoulder that slopes by <paramref name="angle"/>.</summary>
    public static PieceBuilder Neckline(this PieceBuilder b, string angle) =>
        b.Pt("nc", "NS.x*0.6", "CN.y", true).Pt("ns", $"NS.x - CN.y*0.6*tan({angle})", "CN.y*0.6", true).C("CN", "nc", "ns");

    /// <summary>Armhole curve from the shoulder point to AP: square to the shoulder and to the side. The front is scooped deeper than the back.</summary>
    public static PieceBuilder Armhole(this PieceBuilder b, string from, string angle, bool back, string width = "0.2") =>
        b.Pt("a1", $"{from}.x - (AP.y - {from}.y)*0.35*tan({angle})", $"{from}.y + (AP.y - {from}.y)*0.35", true)
            .Pt("a2", $"AP.x - (AP.x - {from}.x)*{width} - (AP.y - {from}.y)*{(back ? "0.2" : "0.35")}", "AP.y", true)
            .C(from, "a1", "a2");

    /// <summary>Hem curve from the side point to the centre: square to the side seam (the line from <paramref name="above"/>) and to the centre.</summary>
    public static PieceBuilder Hem(this PieceBuilder b, string side, string above, string centre) =>
        b.Pt("hs", $"{side}.x*(1 - {HemHandle})", $"{side}.y + {side}.x*{HemHandle}*({side}.x - {above}.x)/({side}.y - {above}.y)", true)
            .Pt("hc", $"{side}.x*0.35", $"{centre}.y", true).C(side, "hs", "hc");

    /// <summary>Side point HM and centre point C0 of the hem of a flared skirt; the longer slanted side ends higher.</summary>
    public static PieceBuilder SkirtHem(this PieceBuilder b, string length, string flare) =>
        b.Pt("HM", Plus("H.x", flare), LessHemRise(length, flare, "HM", $"{length} - H.y")).Pt("C0", "0", length);

    // the curves of the two cap halves are longer than their chords by these factors
    private const string BackCap = "1.027";
    private const string FrontCap = "1.04";

    /// <summary>
    /// Position of the top of a <see cref="Sleeve"/> cap, measured from the back underarm: the longer half of the armhole gets the
    /// wider half of the cap. The arguments are formulas of the sleeve width and the armhole lengths.
    /// </summary>
    public static string CapTop(string width, string front, string back) =>
        $"{width}/2 + (({back}/{BackCap})^2 - ({front}/{FrontCap})^2)/(2*{width})";

    /// <summary>
    /// Cap height at which both halves of a <see cref="Sleeve"/> cap are as long as their half of the armhole (times
    /// <paramref name="ease"/>), when the top of the cap is at <see cref="CapTop"/>. Follows from Pythagoras.
    /// </summary>
    public static string CapHeight(string back, string top = "capX", string ease = "1") =>
        $"sqrt(max(({back}{(ease == "1" ? "" : "*" + ease)}/{BackCap})^2 - {top}^2; 16))";

    /// <summary>Set-in sleeve: cap top CT, underarm points L (back) and R (front), hem at `length`. Edges: L→CT cap, CT→R cap, R→WR seam, WR→WL hem, WL→L seam.</summary>
    public static PieceBuilder Sleeve(Project p, string id, string name, string material, string width = "sw", string capH = "capH",
        string length = "sleeveLen", string hemW = "hemW", string region = "sleeve-right", string capX = "capX")
    {
        var b = Piece(p, id, name, material)
            .Pt("L", "0", capH)
            .Pt("CT", capX, "0")
            .Pt("R", width, capH)
            .Pt("WR", $"{width}/2 + {hemW}/2", length)
            .Pt("WL", $"{width}/2 - {hemW}/2", length)
            .Pt("l1", "CT.x*0.4", $"{capH}*0.93", true)
            .Pt("l2", "CT.x*0.6", "0", true)
            .Pt("r1", "CT.x + (R.x - CT.x)*0.42", "0", true)
            .Pt("r2", "CT.x + (R.x - CT.x)*0.52", $"{capH}*0.98", true)
            .Outline("L", "CT", "R", "WR", "WL")
            .C("L", "l1", "l2").C("CT", "r1", "r2")
            .Label("L", L("cap back")).Label("CT", L("cap front")).Label("R", L("underarm seam")).Label("WR", L("hem")).Label("WL", L("underarm seam"))
            .Grain($"{width}/2", $"{capH} + 3", $"{length} - 5")
            .Notch("CT")
            .Place(region)
            .Cut(2, pair: true);
        return b;
    }

    /// <summary>
    /// Matching notches of armhole and sleeve cap: one at the front, two at the back, at the same distance from the underarm. The
    /// back armhole starts at <paramref name="backFrom"/> (below a yoke it is not the shoulder point). The curves of both pieces
    /// grade a little differently, so the notches fit best in the middle sizes and within 4 mm in the others.
    /// </summary>
    public static void ArmholeNotches(Project p, PieceBuilder front, PieceBuilder back, PieceBuilder sleeve, string backFrom = "SH", double fromUnderarm = 6)
    {
        front.ArmholeNotches("SH", back: false, fromUnderarm);
        back.ArmholeNotches(backFrom, back: true, fromUnderarm);
        MatchNotches(p, sleeve, front.Piece, back.Piece);
    }

    /// <summary>Notches of one armhole: N1 at the front, N2 and N3 (1 cm apart) at the back.</summary>
    internal static PieceBuilder ArmholeNotches(this PieceBuilder b, string from, bool back, double fromUnderarm = 6)
    {
        var e = b.Piece.Outline[b.EdgeFrom(from)];
        foreach (var (name, distance) in back ? new[] { ("N2", fromUnderarm), ("N3", fromUnderarm + 1) } : [("N1", fromUnderarm)])
            b.NotchAt(name, e, 1 - CurveAt(b.Project, b.Piece, e, distance, fromEnd: true));
        return b;
    }

    /// <summary>Puts the notches of the given armholes on the cap of a sleeve as well.</summary>
    internal static void MatchNotches(Project p, PieceBuilder sleeve, Piece? front, Piece? back)
    {
        foreach (var (body, edge, name) in new[] { (front, "CT", "N1"), (back, "L", "N2"), (back, "L", "N3") })
        {
            if (body?.FindPoint(name) == null || body.Outline.FirstOrDefault(s => s.To == "AP") is not { } armhole) continue;
            var cap = sleeve.Piece.Outline[sleeve.EdgeFrom(edge)];
            var fromEnd = edge == "CT"; // the cap runs from the back underarm over the top to the front one
            var sizes = Sizes(p).Select(ev => (Cap: ev.Piece(sleeve.Id)!,
                Distance: DistanceFromEnd(ev.Piece(body.Id)!.Edges[body.Outline.IndexOf(armhole)].Points, ev.Piece(body.Id)!.Points[name]))).ToList();
            var places = sizes.Select(x => CurveParameter(x.Cap, cap, x.Distance, fromEnd)).ToList();
            var t = (places.Min() + places.Max()) / 2; // the worst size is off as little as possible
            // over many sizes the caps differ too much in length for that to hold in cm: balance the longest and the shortest miss
            for (var i = 0; i < 3; i++)
            {
                var misses = sizes.Select(x => CurveLength(x.Cap, cap, t, fromEnd) - x.Distance).ToList();
                if (Math.Max(misses.Max(), -misses.Min()) <= 0.4) break;
                t -= (misses.Max() + misses.Min()) / 2 / sizes.Average(x => CurveLength(x.Cap, cap, 1, fromEnd));
            }
            sleeve.NotchAt(name, cap, fromEnd ? 1 - t : t);
        }
    }

    /// <summary>Length of a curve from the place nearest to <paramref name="q"/> to its end.</summary>
    private static double DistanceFromEnd(List<Vec2> curve, Vec2 q)
    {
        var (best, nearest, rest) = (0.0, double.MaxValue, 0.0);
        for (var i = curve.Count - 1; i > 0; i--)
        {
            var (a, b) = (curve[i], curve[i - 1]);
            var length = Vec2.Distance(a, b);
            var t = length < 1e-9 ? 0 : Math.Clamp(Vec2.Dot(q - a, b - a) / (length * length), 0, 1);
            var away = Vec2.Distance(q, a + (b - a) * t);
            if (away < nearest) (nearest, best) = (away, rest + length * t);
            rest += length;
        }
        return best;
    }

    private static IEnumerable<EvaluatedProject> Sizes(Project p) =>
        p.Profiles.Count == 0 ? [ProjectEvaluator.Evaluate(p)] : p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x));

    private static double CurveAt(Project p, Piece piece, Segment e, double distance, bool fromEnd) =>
        Sizes(p).Average(ev => CurveParameter(ev.Piece(piece.Id)!, e, distance, fromEnd));

    /// <summary>Bézier parameter, counted from the chosen end, of the point that lies <paramref name="distance"/> cm along the curve.</summary>
    private static double CurveParameter(EvaluatedPiece piece, Segment e, double distance, bool fromEnd)
    {
        var pts = new[] { e.From, e.Control1!, e.Control2!, e.To }.Select(n => piece.Points[n]).ToArray();
        if (fromEnd) Array.Reverse(pts);
        const int steps = 1000;
        var (length, last) = (0.0, pts[0]);
        for (var i = 1; i <= steps; i++)
        {
            var w = Bernstein((double)i / steps);
            var q = pts[0] * w[0] + pts[1] * w[1] + pts[2] * w[2] + pts[3] * w[3];
            length += Vec2.Distance(last, q);
            last = q;
            if (length >= distance) return (double)i / steps;
        }
        return 1;
    }

    /// <summary>Length of the curve from the chosen end up to the Bézier parameter <paramref name="t"/>.</summary>
    private static double CurveLength(EvaluatedPiece piece, Segment e, double t, bool fromEnd)
    {
        var pts = new[] { e.From, e.Control1!, e.Control2!, e.To }.Select(n => piece.Points[n]).ToArray();
        if (fromEnd) Array.Reverse(pts);
        const int steps = 1000;
        var (length, last) = (0.0, pts[0]);
        for (var i = 1; i <= steps; i++)
        {
            var w = Bernstein(t * i / steps);
            var q = pts[0] * w[0] + pts[1] * w[1] + pts[2] * w[2] + pts[3] * w[3];
            length += Vec2.Distance(last, q);
            last = q;
        }
        return length;
    }

    private static double[] Bernstein(double t) => [Math.Pow(1 - t, 3), 3 * t * Math.Pow(1 - t, 2), 3 * t * t * (1 - t), t * t * t];

    /// <summary>A notch point that stays on a cubic edge in every size: the four points of the curve, weighted.</summary>
    private static PieceBuilder NotchAt(this PieceBuilder b, string name, Segment e, double t)
    {
        var w = Bernstein(t).Select(x => x.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        string Mix(string axis) => $"{e.From}.{axis}*{w[0]} + {e.Control1}.{axis}*{w[1]} + {e.Control2}.{axis}*{w[2]} + {e.To}.{axis}*{w[3]}";
        return b.Pt(name, Mix("x"), Mix("y"), true).Notch(name);
    }

    /// <summary>
    /// Trouser half (front or back): x = 0 at the centre front/back waist, side seam at x ≈ hip/4. Crotch extension goes to
    /// negative x. A pull-on waist (elastic, no fly) is as wide as the hips. Edges from: W0 waist, WS side hip, H side leg, KO side
    /// below the knee, HO hem, HI inseam, KI inseam above the knee, CX crotch, C0 centre. Shorts have no knee points KO and KI.
    /// The back leg is wider than the front one by twice <paramref name="backWider"/>.
    /// </summary>
    public static PieceBuilder Trouser(Project p, string id, string name, string material, bool back, string length = "pantLen",
        string hemHalf = "hemHalf", string kneeHalf = "kneeHalf", bool pullOn = false, string crotchDrop = "1.2", bool shorts = false, string backWider = "0.75")
    {
        var crotchExt = back ? "hip/8 + 0.5" : "hip/16 + 0.5";
        var cbRise = back ? "-2.5" : "0";
        var cbIn = back ? "2" : "0";
        if (back) (hemHalf, kneeHalf) = ($"({hemHalf} + {backWider})", $"({kneeHalf} + {backWider})");
        var above = shorts ? "HI" : "KI"; // the inseam runs up from here in one curve
        var b = Piece(p, id, name, material)
            .Pt("W0", cbIn, cbRise)
            .Pt("WS", pullOn ? (back ? "hip/4 + 2.5" : "hip/4 + 1") : back ? "waist/4 + 3.5" : "waist/4 + 1", "0")
            .Pt("H", back ? "hip/4 + 2.5" : "hip/4 + 1", "20")
            .Pt("CR", $"(H.x - ({crotchExt}))/2", "rise", true);
        if (!shorts) b.Pt("KO", $"CR.x + {kneeHalf}", $"rise + ({length} - rise)*0.48");
        b.Pt("HO", $"CR.x + {hemHalf}", length)
            .Pt("HI", $"CR.x - {hemHalf}", length);
        if (!shorts) b.Pt("KI", $"CR.x - {kneeHalf}", $"rise + ({length} - rise)*0.48");
        b.Pt("CX", $"-({crotchExt})", back ? $"rise + {crotchDrop}" : "rise") // the longer back inseam starts lower
            .Pt("C0", back ? "0.6" : "0", "rise - 6")
            .Pt("hs", back ? "hip/4 + 2.8" : "hip/4 + 1.2", "9", true)
            .Pt("cc", back ? "-1" : "0", back ? $"rise + {crotchDrop}" : "rise", true)
            // nearly square to the crotch curve, so that the four legs meet without a point; smooth at the knee
            .Pt("kc", $"CX.x + ({above}.y - CX.y)*0.2*tan({(back ? "10" : "2")})", $"CX.y + ({above}.y - CX.y)*0.2", true)
            .Pt("ki", shorts ? "HI.x" : "KI.x + (KI.x - HI.x)*0.35", shorts ? "HI.y - (HI.y - CX.y)*0.45" : "KI.y - (HI.y - KI.y)*0.35", true)
            .Outline(shorts ? ["W0", "WS", "H", "HO", "HI", "CX", "C0"] : ["W0", "WS", "H", "KO", "HO", "HI", "KI", "CX", "C0"])
            .Q("WS", "hs").C(above, "ki", "kc").Q("CX", "cc")
            .Label("W0", L("waist")).Label("WS", L("side")).Label("H", L("side"))
            .Label("HO", L("hem")).Label("HI", L("inseam")).Label("CX", back ? L("back crotch") : L("front crotch"))
            .Label("C0", back ? L("centre back") : L("centre front"))
            .Sa("HO", "3", L("hem"))
            .Notch("H")
            .Grain("CR.x", "rise + 5", $"{length} - 10")
            .Place(back ? "leg-back" : "leg-front", top: 45)
            .Cut(2, pair: true);
        if (!shorts) b.Label("KO", L("side")).Label("KI", L("inseam")).Notch("KI");
        return b;
    }

    public static PieceBuilder Rect(Project p, string id, string name, string material, string w, string h, string region = "flat")
    {
        var b = Piece(p, id, name, material)
            .Pt("A", "0", "0").Pt("B", w, "0").Pt("C", "B.x", h).Pt("D", "0", "C.y")
            .Outline("A", "B", "C", "D")
            .Grain("B.x/2", "C.y*0.2", "C.y*0.8")
            .Place(region);
        return b;
    }
}
