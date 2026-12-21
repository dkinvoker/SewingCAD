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
        public string ShoulderSlope { get; init; } = "4.5";
        public string ShoulderLen { get; init; } = "shoulder";
        public string ArmDepth { get; init; } = "armDepth";
        public string HemFlare { get; init; } = "1";
        public string Tail { get; init; } = "0";
        /// <summary>Button extension beyond the centre front (0 = cut on fold).</summary>
        public string? Extension { get; init; }
        public string? WaistIn { get; init; }
        public bool Back { get; init; }
        /// <summary>Centre edge is a seam / opening (zip, cut as a pair) instead of a fold.</summary>
        public bool OpenCentre { get; init; }
        /// <summary>Extra length of the side seam, taken up again by a bust dart.</summary>
        public string SideDrop { get; init; } = "0";
    }

    /// <summary>
    /// Half bodice: centre line at x = 0, side seam at x ≈ q. Edges (from): CN neck, NS shoulder, SH armhole, AP side,
    /// HS hem, then centre (fold) or extension.
    /// </summary>
    public static PieceBuilder Bodice(Project p, string id, string name, string material, BodiceOptions o)
    {
        var b = Piece(p, id, name, material)
            .Pt("CN", "0", o.NeckDepth)
            .Pt("NS", o.NeckW, "0")
            .Pt("SH", $"NS.x + {o.ShoulderLen}", o.ShoulderSlope)
            .Pt("AP", o.Q, o.ArmDepth)
            .Pt("HS", $"{o.Q} + {o.HemFlare}", o.SideDrop == "0" ? o.Length : $"{o.Length} + {o.SideDrop}")
            .Pt("CH", "0", $"{o.Length} + {o.Tail}")
            .Pt("nc", "NS.x", "CN.y", true)
            .Pt("a1", "SH.x - 0.6", "SH.y + (AP.y - SH.y) * 0.45", true)
            .Pt("a2", "AP.x - (AP.x - SH.x) * 0.9 - 0.5", "AP.y", true)
            .Pt("hc", $"{o.Q} * 0.55", $"{o.Length} + {o.Tail}", true);
        var outline = new List<string> { "CN", "NS", "SH", "AP" };
        if (o.WaistIn != null)
        {
            b.Pt("WS", $"{o.Q} - {o.WaistIn}", $"armDepth + (({o.Length}) - armDepth) * 0.45" + (o.SideDrop == "0" ? "" : $" + {o.SideDrop}"));
            outline.Add("WS");
        }
        outline.AddRange(["HS", "CH"]);
        if (o.Extension != null)
        {
            b.Pt("EH", $"-{o.Extension}", "CH.y").Pt("EN", $"-{o.Extension}", "CN.y");
            outline.AddRange(["EH", "EN"]);
        }
        b.Outline([.. outline]);
        b.Q("CN", "nc").C("SH", "a1", "a2").Q("HS", "hc");
        if (o.OpenCentre) b.Label("CH", o.Back ? L("centre back") : L("centre front")).Cut(2, pair: true);
        else if (o.Extension == null) b.Fold("CH");
        else b.Label("EH", o.Back ? "" : L("front edge")).Cut(2, pair: true);
        b.Label("CN", L("neckline")).Label("NS", L("shoulder")).Label("SH", L("armhole")).Label("AP", L("side")).Label("HS", L("hem"));
        b.Sa("HS", "2", L("hem"));
        b.Grain($"{o.Q} * 0.45", "armDepth", $"{o.Length} - 8");
        b.Notch("AP");
        b.Place(o.Back ? "back" : "front");
        return b;
    }

    /// <summary>
    /// Cap height at which each half of a <see cref="Sleeve"/> cap is as long as the armhole (times <paramref name="ease"/>).
    /// The cap curve is 1.6 % longer than its chord, so the height follows from Pythagoras.
    /// </summary>
    public static string CapHeight(string width, string armhole, string ease = "1") =>
        $"sqrt(max(({armhole}{(ease == "1" ? "" : "*" + ease)}/1.016)^2 - ({width}/2)^2; 16))";

    /// <summary>Set-in sleeve: cap top centre, underarm points L/R, hem at `length`. Edges: L→CT cap, CT→R cap, R→WR seam, WR→WL hem, WL→L seam.</summary>
    public static PieceBuilder Sleeve(Project p, string id, string name, string material, string width = "sw", string capH = "capH",
        string length = "sleeveLen", string hemW = "hemW", string region = "sleeve-right")
    {
        var b = Piece(p, id, name, material)
            .Pt("L", "0", capH)
            .Pt("CT", $"{width}/2", "0")
            .Pt("R", width, capH)
            .Pt("WR", $"{width}/2 + {hemW}/2", length)
            .Pt("WL", $"{width}/2 - {hemW}/2", length)
            .Pt("l1", $"{width}*0.2", $"{capH}*0.8", true)
            .Pt("l2", $"{width}*0.3", "0", true)
            .Pt("r1", $"{width}*0.7", "0", true)
            .Pt("r2", $"{width}*0.8", $"{capH}*0.8", true)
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
    /// Trouser half (front or back): x = 0 at the centre front/back waist, side seam at x ≈ hip/4. Crotch extension goes to
    /// negative x. A pull-on waist (elastic, no fly) is as wide as the hips. Edges from: W0 waist, WS side hip, H side leg, HO hem, HI inseam, CX crotch, C0 centre.
    /// </summary>
    public static PieceBuilder Trouser(Project p, string id, string name, string material, bool back, string length = "pantLen",
        string hemHalf = "hemHalf", string kneeHalf = "kneeHalf", bool pullOn = false, string crotchDrop = "1.2")
    {
        var crotchExt = back ? "hip/8 + 0.5" : "hip/16 + 0.5";
        var cbRise = back ? "-2.5" : "0";
        var cbIn = back ? "2" : "0";
        var b = Piece(p, id, name, material)
            .Pt("W0", cbIn, cbRise)
            .Pt("WS", pullOn ? (back ? "hip/4 + 2.5" : "hip/4 + 1") : back ? "waist/4 + 3.5" : "waist/4 + 1", "0")
            .Pt("H", back ? "hip/4 + 2.5" : "hip/4 + 1", "20")
            .Pt("CR", $"(H.x - ({crotchExt}))/2", "rise", true)
            .Pt("KO", $"CR.x + {kneeHalf}", $"rise + ({length} - rise)*0.48")
            .Pt("HO", $"CR.x + {hemHalf}", length)
            .Pt("HI", $"CR.x - {hemHalf}", length)
            .Pt("KI", $"CR.x - {kneeHalf}", $"rise + ({length} - rise)*0.48")
            .Pt("CX", $"-({crotchExt})", back ? $"rise + {crotchDrop}" : "rise") // the longer back inseam starts lower
            .Pt("C0", back ? "0.6" : "0", "rise - 6")
            .Pt("hs", back ? "hip/4 + 2.8" : "hip/4 + 1.2", "9", true)
            .Pt("cc", back ? "-1" : "0", back ? $"rise + {crotchDrop}" : "rise", true)
            .Pt("ki", $"CR.x - {kneeHalf}*1.15", "rise + 8", true)
            .Outline("W0", "WS", "H", "KO", "HO", "HI", "KI", "CX", "C0")
            .Q("WS", "hs").Q("KI", "ki").Q("CX", "cc")
            .Label("W0", L("waist")).Label("WS", L("side")).Label("H", L("side")).Label("KO", L("side"))
            .Label("HO", L("hem")).Label("HI", L("inseam")).Label("KI", L("inseam")).Label("CX", back ? L("back crotch") : L("front crotch"))
            .Label("C0", back ? L("centre back") : L("centre front"))
            .Sa("HO", "3", L("hem"))
            .Notch("H", "KI")
            .Grain("CR.x", "rise + 5", $"{length} - 10")
            .Place(back ? "leg-back" : "leg-front", top: 45)
            .Cut(2, pair: true);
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
