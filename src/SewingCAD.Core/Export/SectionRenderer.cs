using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Export;

/// <summary>
/// Schematic cross-sections of seams and hems (as in sewing books): every fabric layer is a band whose right side is
/// coloured and wrong side white; stitches are red. Units are printed centimetres.
/// </summary>
internal static class SectionRenderer
{
    private const string Ink = "#1F2430";
    private const string Stitch = "#B4232A";
    private const string Muted = "#6B7280";
    private const double Thick = 0.15; // layer thickness on paper (cm)

    public static Drawing Render(Project project, string type, FigureStyle style)
    {
        var baseColor = project.Materials.FirstOrDefault()?.Color ?? "#7FA7C9";
        var color = Tint(baseColor);
        var contrast = Tint(project.Materials.Skip(1).FirstOrDefault()?.Color ?? ColorUtil.Mix(baseColor, "#1F2430", 0.35));
        var pl = style.Language == "pl";
        string T(string en, string p) => pl ? p : en;
        var d = new Drawing { PaperScale = 1 };

        // paths are drawn in a 6 cm wide space; the right side of each layer faces the "up" normal of its path
        // (left normal of the travel direction) unless flipped.
        switch (type)
        {
            case SectionTypes.PlainSeamSide:
            case SectionTypes.OverlockedSeam:
            case SectionTypes.TopstitchedSeam:
            {
                Layer(d, [new(-3, 0), new(-0.06, 0), new(-0.06, 0.62), new(1.4, 0.62)], color, up: true);
                Layer(d, [new(3, 0), new(0.06, 0), new(0.06, 0.32), new(1.4, 0.32)], color, up: false);
                StitchV(d, 0.2, 0.2, 0.75);
                if (type == SectionTypes.OverlockedSeam) Overlock(d, 1.4, 0.2, 0.75);
                if (type == SectionTypes.TopstitchedSeam) StitchV(d, 0.75, -0.15, 0.75);
                Label(d, new(-2.2, -0.45), T("right side", "prawa strona"));
                Label(d, new(-2.2, 0.55), T("wrong side", "lewa strona"), Muted);
                Label(d, new(0, 1.45), type switch
                {
                    SectionTypes.OverlockedSeam => T("allowances overlocked together, pressed to one side", "naddatki obrzucone razem, zaprasowane na jedną stronę"),
                    SectionTypes.TopstitchedSeam => T("allowances to one side, topstitched", "naddatki na jedną stronę, przestebnowane"),
                    _ => T("allowances pressed to one side", "naddatki zaprasowane na jedną stronę"),
                }, Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.FlatFelledSeam:
            {
                Layer(d, [new(3, 0), new(0.06, 0), new(0.06, 0.3), new(0.7, 0.3)], color, up: false);
                Layer(d, [new(-3, 0), new(-0.06, 0), new(-0.06, 0.58), new(1.25, 0.58), .. Arc(1.25, 0.37, 0.21, 90, -90), new(1.25, 0.16), new(0.45, 0.16)], color, up: true);
                StitchV(d, 0.15, 0.08, 0.7);
                StitchV(d, 1.0, -0.15, 0.72);
                Label(d, new(-2.2, -0.45), T("right side", "prawa strona"));
                Label(d, new(0, 1.45), T("enclosed raw edges, two rows of stitching", "surowe brzegi schowane, dwa rzędy szycia"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.FrenchSeam:
            {
                Layer(d, [new(-3, 0), new(-0.06, 0), new(-0.06, 0.66), new(0.95, 0.66), .. Arc(0.95, 0.42, 0.24, 90, -90), new(0.95, 0.18), new(0.3, 0.18)], color, up: true);
                Layer(d, [new(3, 0), new(0.06, 0), new(0.06, 0.42), new(0.72, 0.42)], color, up: false);
                StitchV(d, 0.2, 0.08, 0.78);
                Label(d, new(-2.2, -0.45), T("right side", "prawa strona"));
                Label(d, new(0, 1.45), T("raw edges enclosed in the seam", "surowe brzegi zamknięte w szwie"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.DoubleFoldHem:
            {
                Layer(d, [new(-3.2, 0), new(2.3, 0), .. Arc(2.3, 0.18, 0.18, -90, 90), new(2.3, 0.36), new(0.7, 0.36), .. Arc(0.7, 0.27, 0.09, 90, 270), new(0.7, 0.18), new(2.05, 0.18)], color, up: true);
                StitchV(d, 0.95, -0.15, 0.5);
                Label(d, new(-2.4, -0.45), T("right side", "prawa strona"));
                Label(d, new(-2.4, 0.6), T("wrong side", "lewa strona"), Muted);
                Label(d, new(0, 1.45), T("double-fold hem, stitched close to the fold", "podwinięcie podwójne, przeszyte blisko zagięcia"), Muted, TextAnchor.Middle);
                Dim(d, new(2.3, -0.32), new(0.95, -0.32), T("hem", "podłożenie"));
                break;
            }
            case SectionTypes.SingleFoldHem:
            {
                Layer(d, [new(-3.2, 0), new(2.3, 0), .. Arc(2.3, 0.16, 0.16, -90, 90), new(2.3, 0.32), new(0.7, 0.32)], color, up: true);
                Overlock(d, 0.7, 0.2, 0.44, left: true);
                StitchV(d, 1.05, -0.15, 0.45);
                StitchV(d, 1.35, -0.15, 0.45);
                Label(d, new(-2.4, -0.45), T("right side", "prawa strona"));
                Label(d, new(0, 1.45), T("edge overlocked, turned once, twin-needle stitched", "brzeg obrzucony, podwinięty raz, przeszyty podwójną igłą"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.BlindHem:
            {
                Layer(d, [new(-3.2, 0), new(2.3, 0), .. Arc(2.3, 0.16, 0.16, -90, 90), new(2.3, 0.32), new(0.7, 0.32)], color, up: true);
                Overlock(d, 0.7, 0.2, 0.44, left: true);
                // bites into the wrong side of the garment only: nothing comes out on the right side
                d.Line([new(0.25, 0.09), new(0.36, 0.01), new(0.47, 0.09), new(1.0, 0.46), new(1.15, 0.33)], false, Stitch, 0.45);
                Label(d, new(-2.4, -0.45), T("right side: no stitches show", "prawa strona: ściegu nie widać"));
                Label(d, new(-2.4, 0.6), T("wrong side", "lewa strona"), Muted);
                Label(d, new(0, 1.45), T("turned up once; the stitch catches 1–2 threads of the garment", "podwinięte raz; ścieg łapie 1–2 nitki wierzchu"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.InvisibleZip:
            {
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    Layer(d, [new(3 * s, 0), new(0.14 * s, 0), .. Arc(0.14 * s, 0.13, 0.13, -90, s < 0 ? 90 : -270), new(1.4 * s, 0.26)], color, up: s < 0);
                    Tape(d, new(0.12 * s, 0.45), new(1.1 * s, 0.45));
                    d.Circle(new(0.09 * s, 0.38), 0.085, Ink, 0.25, "#D1D5DB");
                    // through the allowance and the tape, not through the garment
                    StitchV(d, 0.3 * s, 0.17, 0.56);
                }
                Label(d, new(-2.4, -0.45), T("right side: looks like a seam", "prawa strona: wygląda jak szew"));
                Label(d, new(0.5, 0.85), T("zip tape", "taśma zamka"), Muted);
                Label(d, new(0, 1.45), T("teeth on the seam line, tape sewn to the allowances close to them", "ząbki na linii szwu, taśma przyszyta do naddatków tuż przy nich"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.TopstitchedZip:
            {
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    Layer(d, [new(3 * s, 0), new(0.35 * s, 0), .. Arc(0.35 * s, 0.13, 0.13, -90, s < 0 ? 90 : -270), new(1.4 * s, 0.26)], color, up: s < 0);
                    Tape(d, new(0.1 * s, 0.45), new(1.1 * s, 0.45));
                    d.Line([new(0.02 * s, 0.33), new(0.16 * s, 0.33), new(0.16 * s, 0.53), new(0.02 * s, 0.53)], true, Ink, 0.25, null, "#D1D5DB");
                    StitchV(d, 0.75 * s, -0.15, 0.56);
                }
                Label(d, new(-2.4, -0.45), T("right side", "prawa strona"));
                Label(d, new(1.0, 0.85), T("zip tape", "taśma zamka"), Muted);
                Label(d, new(0, 1.45), T("folded edges beside the teeth, stitched from the right side", "zagięte brzegi przy ząbkach, przeszyte z prawej strony"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.FoldedBand:
            case SectionTypes.WaistBand:
            case SectionTypes.CuffBand:
            case SectionTypes.PlacketBand:
            {
                Layer(d, [new(-3, 0), new(-0.08, 0), .. Arc(-0.08, 0.12, 0.12, -90, 0), new(0.04, 0.85)], color, up: true);
                Layer(d, [new(2.4, 0), new(0.2, 0), new(0.2, 0.85)], contrast, up: false);
                Layer(d, [new(0.36, 0.85), new(0.36, 0.3), new(2.4, 0.3), .. Arc(2.4, 0.15, 0.15, 90, -90), new(2.4, 0)], contrast, up: false);
                if (type == SectionTypes.FoldedBand) Overlock(d, 0.85, -0.05, 0.45, horizontal: true);
                StitchH(d, 0.55, -0.12, 0.5);
                var (part, partPl) = type switch
                {
                    SectionTypes.WaistBand => ("waistband", "pasek"),
                    SectionTypes.CuffBand => ("cuff", "mankiet"),
                    SectionTypes.PlacketBand => ("placket", "listwa"),
                    _ => ("band", "ściągacz"),
                };
                var female = type == SectionTypes.PlacketBand;
                Label(d, new(-2.2, -0.45), T("garment, right side", "ubranie, prawa strona"));
                Label(d, new(1.5, -0.45), T($"{part} folded in half", $"{partPl} {(female ? "złożona" : "złożony")} na pół"));
                Label(d, new(0, 1.45), T($"{part}, garment edge and stitching together", $"{partPl} i brzeg ubrania zszyte razem"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.Strap:
            {
                // folded in four: the raw edges turned to the middle, then folded again
                Layer(d, [new(-0.6, 0.18), new(1.5, 0.18), .. Arc(1.5, 0.09, 0.09, 90, -90), new(1.5, 0), new(-1.5, 0), .. Arc(-1.5, 0.3, 0.3, 270, 90),
                    new(1.5, 0.6), .. Arc(1.5, 0.51, 0.09, 90, -90), new(-0.6, 0.42)], color, up: true);
                StitchV(d, -1.35, -0.12, 0.72);
                StitchV(d, 1.25, -0.12, 0.72);
                Label(d, new(-2.2, -0.45), T("strap, right side outside", "pasek, prawa strona na wierzchu"));
                Label(d, new(0, 1.45), T("folded in four, stitched along both edges", "złożony na cztery, przeszyty wzdłuż obu brzegów"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.LegInLeg:
            {
                Vec2[] Shape(double k) => [new(-2.2 * k, -1.8), new(-1.2 * k, -0.6), new(-0.5 * k, 0.1), new(0, 0.3), new(0.5 * k, 0.1), new(1.2 * k, -0.7),
                    new(2.2 * k, -2), new(1.4 * k, 1.2), new(0.75 * k, 3 + k / 2), new(-0.75 * k, 3 + k / 2), new(-1.4 * k, 1.2)];
                d.Line([.. Shape(1.25)], true, Ink, 0.4, null, "#FFFFFF");
                d.Line([.. Shape(1)], true, Ink, 0.25, [2, 1.2], color);
                var seam = Shape(1).Take(7).ToList();
                d.Line(seam, false, Stitch, 0.6, [2, 1]);
                Label(d, new(-3, -2.4), T("outer leg: wrong side out", "nogawka zewnętrzna: na lewej stronie"));
                Label(d, new(0, 1.1), T("inner leg:", "nogawka w środku:"), Ink, TextAnchor.Middle);
                Label(d, new(0, 1.5), T("right side out", "na prawej stronie"), Ink, TextAnchor.Middle);
                Label(d, new(0, -0.4), T("crotch seam", "szew kroku"), Stitch, TextAnchor.Middle);
                Label(d, new(0, 4.4), T("right sides meet; sew the whole U from front to back", "prawe strony do siebie; zszyj całe U od przodu do tyłu"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.Facing:
            {
                Layer(d, [new(-3, 0), new(2.4, 0), .. Arc(2.4, 0.2, 0.2, -90, 90), new(2.4, 0.4), new(-3, 0.4)], color, up: true);
                Layer(d, [new(2.2, 0.12), new(1.5, 0.12)], color, up: true);
                Layer(d, [new(2.2, 0.27), new(1.5, 0.27)], color, up: false);
                StitchV(d, 1.75, 0.08, 0.5);
                Label(d, new(-2.0, -0.45), T("garment (outside)", "wierzch"));
                Label(d, new(-2.0, 0.85), T("facing (inside)", "odszycie (wewnątrz)"), Muted);
                Label(d, new(0, 1.45), T("understitching holds allowances to the facing", "podszycie trzyma naddatki przy odszyciu"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.Binding:
            {
                Layer(d, [new(-3, 0), new(1.6, 0)], color, up: true);
                Layer(d, [new(0.4, -0.16), new(1.75, -0.16), .. Arc(1.75, 0, 0.16, -90, 90), new(1.75, 0.16), new(0.4, 0.16)], contrast, up: true);
                StitchV(d, 0.75, -0.32, 0.3);
                Label(d, new(-2.0, -0.45), T("garment", "ubranie"));
                Label(d, new(1.2, -0.6), T("binding", "lamówka"));
                Label(d, new(0, 1.45), T("binding wraps the raw edge", "lamówka obejmuje surowy brzeg"), Muted, TextAnchor.Middle);
                break;
            }
            case SectionTypes.Enclosed:
            case SectionTypes.EnclosedInterfaced:
            {
                Layer(d, [new(-3, 0), new(2.4, 0), .. Arc(2.4, 0.2, 0.2, -90, 90), new(2.4, 0.4), new(-3, 0.4)], color, up: true);
                Layer(d, [new(2.2, 0.14), new(1.7, 0.14)], color, up: false);
                Layer(d, [new(2.2, 0.26), new(1.7, 0.26)], color, up: true);
                d.Line([new(-3, 0.07), new(2.25, 0.07)], false, "#9CA3AF", 0.25, [0.4, 0.4]);
                StitchV(d, 2.05, -0.12, 0.52);
                Label(d, new(-2.0, -0.45), type == SectionTypes.Enclosed ? T("upper side", "wierzch") : T("upper side (interfaced)", "wierzch (z flizeliną)"));
                Label(d, new(-2.0, 0.85), T("under side", "spód"), Muted);
                Label(d, new(0, 1.45), T("turned out, edge stitched", "wywinięte, przestebnowane przy brzegu"), Muted, TextAnchor.Middle);
                break;
            }
            default: // plain seam pressed open
            {
                Layer(d, [new(-3, 0), new(-0.24, 0), .. Arc(-0.24, 0.18, 0.18, -90, 90), new(-1.3, 0.36)], color, up: true);
                Layer(d, [new(3, 0), new(0.24, 0), .. Arc(0.24, 0.18, 0.18, -90, -270), new(1.3, 0.36)], color, up: false);
                StitchV(d, 0, 0.0, 0.36);
                Label(d, new(-2.2, -0.45), T("right side", "prawa strona"));
                Label(d, new(-2.2, 0.75), T("wrong side", "lewa strona"), Muted);
                Label(d, new(0, 1.45), T("allowances pressed open", "naddatki rozprasowane"), Muted, TextAnchor.Middle);
                PressArrows(d);
                break;
            }
        }

        var b = d.ComputeBounds();
        // texts are anchored on their baseline; give them room
        d.Bounds = new Rect(b.X - 0.3, b.Y - 0.4, b.Width + 0.6, b.Height + 0.7);
        return d;
    }

    /// <summary>Points of a circular arc (degrees, y down).</summary>
    private static Vec2[] Arc(double cx, double cy, double r, double fromDeg, double toDeg)
    {
        var pts = new Vec2[11];
        for (var i = 0; i <= 10; i++)
        {
            var ang = (fromDeg + (toDeg - fromDeg) * i / 10) * Math.PI / 180;
            pts[i] = new Vec2(cx + Math.Cos(ang) * r, cy + Math.Sin(ang) * r);
        }
        return pts;
    }

    private static List<Vec2> Expand(IEnumerable<Vec2> pts)
    {
        var clean = new List<Vec2>();
        foreach (var p in pts)
            if (clean.Count == 0 || Vec2.Distance(clean[^1], p) > 1e-4) clean.Add(p);
        return clean;
    }

    private static string Tint(string c) => ColorUtil.Mix(c, "#FFFFFF", ColorUtil.Luminance(c) < 0.35 ? 0.45 : 0.2);

    /// <summary>A fabric layer: dark outline, coloured right side and white wrong side.</summary>
    private static void Layer(Drawing d, List<Vec2> path, string color, bool up)
    {
        var pts = Expand(path);
        var half = Thick / 2;
        var sign = up ? -1.0 : 1.0;
        var right = Offset(pts, sign * half * 0.5);
        var wrong = Offset(pts, -sign * half * 0.5);
        d.Line(pts, false, "#374151", Thick * 10 + 0.3);
        d.Line(right, false, color, Thick * 10 / 2);
        d.Line(wrong, false, "#FFFFFF", Thick * 10 / 2);
    }

    private static List<Vec2> Offset(List<Vec2> pts, double dist)
    {
        var result = new List<Vec2>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            var prev = pts[Math.Max(0, i - 1)];
            var next = pts[Math.Min(pts.Count - 1, i + 1)];
            // left normal in y-down coordinates of the travel direction, pointing "up" for a path going right
            var dir = (next - prev).Normalized;
            var n = new Vec2(dir.Y, -dir.X);
            result.Add(pts[i] + n * dist);
        }
        return result;
    }

    private static void Tape(Drawing d, Vec2 a, Vec2 b)
    {
        d.Line([a, b], false, "#374151", 1.0);
        d.Line([a, b], false, "#9CA3AF", 0.6);
    }

    private static void StitchV(Drawing d, double x, double y0, double y1)
    {
        d.Line([new(x, y0), new(x, y1)], false, Stitch, 0.45);
        d.Circle(new(x, y0), 0.035, Stitch, 0.2, Stitch);
        d.Circle(new(x, y1), 0.035, Stitch, 0.2, Stitch);
    }

    private static void StitchH(Drawing d, double y, double x0, double x1)
    {
        d.Line([new(x0, y), new(x1, y)], false, Stitch, 0.45);
        d.Circle(new(x0, y), 0.035, Stitch, 0.2, Stitch);
        d.Circle(new(x1, y), 0.035, Stitch, 0.2, Stitch);
    }

    private static void Overlock(Drawing d, double at, double from, double to, bool left = false, bool horizontal = false)
    {
        var pts = new List<Vec2>();
        for (var i = 0; i <= 8; i++)
        {
            var t = from + (to - from) * i / 8;
            var off = (i % 2 == 0 ? 0.12 : -0.05) * (left ? -1 : 1);
            pts.Add(horizontal ? new Vec2(t, at + off) : new Vec2(at + off, t));
        }
        d.Line(pts, false, Stitch, 0.3);
    }

    private static void Label(Drawing d, Vec2 at, string text, string color = Ink, TextAnchor anchor = TextAnchor.Start) =>
        d.Text(at, text, 0.27, color, anchor);

    private static void Dim(Drawing d, Vec2 a, Vec2 b, string text)
    {
        d.Line([a, b], false, Muted, 0.2);
        d.Line([a + new Vec2(0, -0.08), a + new Vec2(0, 0.08)], false, Muted, 0.2);
        d.Line([b + new Vec2(0, -0.08), b + new Vec2(0, 0.08)], false, Muted, 0.2);
        d.Text((a + b) / 2 + new Vec2(0, -0.1), text, 0.24, Muted, TextAnchor.Middle);
    }

    private static void PressArrows(Drawing d)
    {
        foreach (var s in new[] { -1.0, 1.0 })
        {
            var a = new Vec2(0.25 * s, 0.62);
            var b = new Vec2(1.0 * s, 0.62);
            d.Line([a, b], false, Ink, 0.3);
            d.Line([b + new Vec2(-0.12 * s, -0.07), b, b + new Vec2(-0.12 * s, 0.07)], false, Ink, 0.3);
        }
    }
}
