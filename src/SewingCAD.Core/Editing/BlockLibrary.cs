using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>A ready-made, parametric pattern block that can be inserted into any project.</summary>
public sealed record BlockInfo(string Id, string NameEn, string NamePl, string DescriptionEn, string DescriptionPl)
{
    public string Name(string language) => language == "pl" ? NamePl : NameEn;
    public string Description(string language) => language == "pl" ? DescriptionPl : DescriptionEn;
}

/// <summary>
/// Library of basic blocks (bodice, fitted bodice with darts, sleeve, trousers, skirt, rectangle) drafted from body measurements.
/// Inserted pieces are fully parametric: their points are formulas of the project's measurements and of
/// a few block variables (ease, lengths) that are added when missing.
/// </summary>
public static class BlockLibrary
{
    public static readonly BlockInfo[] All =
    [
        new("bodice-front", "Bodice front", "Przód korpusu", "Half front from chest, neck and shoulder; cut on fold.", "Połowa przodu z obwodu klatki, szyi i ramienia; krojona na złożeniu."),
        new("bodice-back", "Bodice back", "Tył korpusu", "Half back with higher neckline; cut on fold.", "Połowa tyłu z wyższym dekoltem; krojona na złożeniu."),
        new("fitted-bodice-front", "Women's bodice front with darts", "Przód korpusu damskiego z zaszewkami", "Half front to the waist with a bust dart at the side and a waist dart, for a fitted dress or blouse; cut on fold.",
            "Połowa przodu do talii z zaszewką piersiową w boku i zaszewką w talii, na dopasowaną sukienkę lub bluzkę; krojona na złożeniu."),
        new("fitted-bodice-back", "Women's bodice back with a dart", "Tył korpusu damskiego z zaszewką", "Half back to the waist with a waist dart; cut on fold, a zip opens the centre.", "Połowa tyłu do talii z zaszewką w talii; krojona na złożeniu, zamek otwiera środek."),
        new("shirt-front", "Shirt front with placket", "Przód koszuli z listwą", "Front with button extension, cut as a pair.", "Przód z zakładką na guziki, krojony w parze."),
        new("sleeve", "Sleeve", "Rękaw", "Set-in sleeve from upper arm and arm length.", "Rękaw wszywany z obwodu ramienia i długości ręki."),
        new("trouser-front", "Trouser front", "Przód spodni", "Front leg from waist, hip, rise and inseam.", "Przód nogawki z talii, bioder, głębokości siedzenia i długości nogi."),
        new("trouser-back", "Trouser back", "Tył spodni", "Back leg with deeper crotch.", "Tył nogawki z głębszym krokiem."),
        new("skirt", "Skirt front", "Przód spódnicy", "Half front of an A-line skirt with a dart; cut on fold.", "Połowa przodu spódnicy w literę A z zaszewką; krojona na złożeniu."),
        new("skirt-back", "Skirt back", "Tył spódnicy", "Half back with a longer dart and a dipped waist; cut on fold.", "Połowa tyłu z dłuższą zaszewką i obniżoną talią; krojona na złożeniu."),
        new("circle-skirt-full", "Full circle skirt", "Spódnica z pełnego koła", "Front and back, cut on the fold; the widest hem.", "Przód i tył na złożeniu; najszerszy dół."),
        new("circle-skirt-three-quarter", "Three-quarter circle skirt", "Spódnica z ¾ koła", "Front and back, cut on the fold.", "Przód i tył na złożeniu."),
        new("circle-skirt-half", "Half circle skirt", "Spódnica z półkola", "Front and back, cut on the fold; a soft flare.", "Przód i tył na złożeniu; miękko rozkloszowana."),
        new("circle-skirt-quarter", "Quarter circle skirt", "Spódnica z ćwiartki koła", "Front and back, cut on the fold; slightly flared. Needs a zip and enough room at the hips.", "Przód i tył na złożeniu; lekko rozkloszowana. Wymaga zamka i sprawdzenia luzu w biodrach."),
        new("rectangle", "Rectangle", "Prostokąt", "Band, cuff, pocket or any rectangular piece.", "Pasek, mankiet, kieszeń lub inny prostokątny element."),
        new("circle", "Circle / round piece", "Koło", "Round piece (bottom of a bag, patch) from a radius.", "Okrągły element (dno torby, łata) z promienia."),
    ];

    private static readonly (string Name, string Formula, string En, string Pl)[] Variables =
    [
        ("ease", "3", "Ease on a quarter of the chest", "Luz na ćwiartkę obwodu"),
        ("q", "chest/4 + ease", "Quarter chest with ease", "Ćwiartka obwodu z luzem"),
        ("length", "height*0.42", "Length from the neck point", "Długość od podstawy szyi"),
        ("neckW", "neck/6 + 1", "Half neck width", "Połowa szerokości dekoltu"),
        ("armDepth", "chest/8 + 13*min(1; height/160)", "Armhole depth", "Głębokość pachy"),
        ("sw", "upperArm + 6", "Sleeve width", "Szerokość rękawa"),
        ("capX", "sw/2", "Top of the sleeve cap from the back underarm", "Szczyt główki od tylnej pachy"),
        ("capH", "sw*0.3", "Sleeve cap height", "Wysokość główki rękawa"),
        ("sleeveLen", "armLength", "Sleeve length", "Długość rękawa"),
        ("hemW", "wrist + 10", "Sleeve hem width", "Szerokość dołu rękawa"),
        ("pantLen", "inseam + rise", "Trouser length", "Długość spodni"),
        ("kneeHalf", "thigh*0.2", "Half knee width", "Połowa szerokości kolana"),
        ("hemHalf", "thigh*0.175", "Half hem width", "Połowa szerokości dołu"),
        ("skirtLen", "min(58; height*0.35)", "Skirt length from waist", "Długość spódnicy od talii"),
        ("flare", "6", "Hem flare per side", "Poszerzenie dołu na bok"),
        ("dart", "clamp((hip - waist)/10; 0.5; 2)", "Dart width", "Szerokość zaszewki"),
        ("backDart", "clamp((hip - waist)/6; 0.5; 2.5)", "Width of the back dart", "Szerokość zaszewki tyłu"),
        ("hipDepth", "20*min(1; height/160)", "Distance from the waist to the hips", "Odległość od talii do bioder"),
        ("bustEase", "6", "Ease round the bust", "Luz w obwodzie biustu"),
        ("bustQ", "(chest + bustEase)/4", "Quarter of the bust with ease", "Ćwiartka obwodu biustu z luzem"),
        ("waistEase", "2", "Ease round the waist", "Luz w obwodzie talii"),
        ("bustDart", "clamp(chest*0.06 - 2.5; 2; 5)", "Width of the bust dart: more for a fuller bust", "Szerokość zaszewki piersiowej: większa przy pełniejszym biuście"),
        ("waistDart", "clamp(bustQ - (waist + waistEase)/4 - 1.5; 0.5; 4)", "Width of each waist dart; the sides take in the rest", "Szerokość każdej zaszewki w talii; resztę zbierają boki"),
        ("bodiceDepth", "chest/10 + 13.7*min(1; height/160)", "Armhole depth of the fitted bodice", "Głębokość pachy dopasowanego korpusu"),
        ("hipEase", "4", "Ease round the hips", "Luz w obwodzie bioder"),
    ];

    private static readonly Dictionary<string, string> CircleParts = new()
    {
        ["circle-skirt-full"] = "1", ["circle-skirt-three-quarter"] = "0.75", ["circle-skirt-half"] = "0.5", ["circle-skirt-quarter"] = "0.25",
    };

    /// <summary>Inserts the block as a new piece. Names follow the project (Polish names when it uses them).</summary>
    public static Piece Insert(Project target, string blockId, string? name = null, string? materialId = null)
    {
        var info = All.FirstOrDefault(b => b.Id == blockId) ?? throw new EditException(CoreText.F("Unknown block '{0}'", blockId));
        var polishNames = UsesPolishNames(target);
        var lang = CoreText.Language;
        var scratch = new Project();
        ProjectTemplates.AddStandardMeasurements(scratch, polish: false, female: false, localizedNames: false);
        foreach (var v in Variables)
            scratch.Variables.Add(new Variable { Name = v.Name, Formula = v.Formula, Description = lang == "pl" ? v.Pl : v.En });
        var (front, backBody) = blockId == "sleeve" ? (BodiceOf(target, "front"), BodiceOf(target, "back")) : (null, null);
        if ((front ?? backBody) is { } either)
        {
            var frontArmhole = $"{(front ?? either).Id}.SH.len";
            var backArmhole = $"{(backBody ?? either).Id}.SH.len";
            scratch.Variables.First(v => v.Name == "capX").Formula = Blocks.CapTop("sw", frontArmhole, backArmhole);
            scratch.Variables.First(v => v.Name == "capH").Formula = Blocks.CapHeight(backArmhole);
        }
        var pieceName = name ?? info.Name(lang);
        var circle = CircleParts.TryGetValue(blockId, out var part);
        if (circle)
        {
            // a second skirt gets a fraction of its own, the first one keeps its shape
            var variable = new[] { "circlePart" }.Concat(Enumerable.Range(2, 100).Select(i => $"circlePart{i}"))
                .First(n => !Exists(target, n) && !Exists(target, NameLocalizer.Translate(n, "pl")));
            scratch.Variables.Add(new Variable { Name = variable, Formula = part!, Description = CoreText.T("How much of a full circle the skirt is (1, 0.75, 0.5 or 0.25)") });
        }
        var material = materialId ?? target.Materials.FirstOrDefault()?.Id ?? "";
        var b = Build(scratch, info.Id, pieceName, null!);
        if (polishNames) NameLocalizer.Localize(scratch, "pl");

        var piece = b.Piece;
        piece.MaterialId = material;
        piece.Id = UniqueId(target, circle ? "circleskirt" : blockId.Replace("-", ""));
        piece.Name = UniqueName(target, pieceName);
        if (circle || blockId.StartsWith("skirt", StringComparison.Ordinal) || blockId.StartsWith("trouser", StringComparison.Ordinal))
            piece.Placement.Top = WaistOf(target);
        // place to the right of the existing pieces
        piece.LayoutX = target.Pieces.Count == 0 ? 0 : target.Pieces.Max(p => p.LayoutX) + 70;
        piece.LayoutY = 0;

        // copy what the formulas need and the project lacks
        var used = string.Join(" ", piece.Points.SelectMany(pt => new[] { pt.X, pt.Y })
            .Concat(piece.Outline.Select(s => s.SeamAllowance ?? "")).Append(piece.SeamAllowance));
        var needed = new HashSet<string>();
        void Need(string formula)
        {
            foreach (var id in Identifiers(formula))
                if (needed.Add(id) && scratch.Variables.FirstOrDefault(v => v.Name == id) is { } v) Need(v.Formula);
        }
        Need(used);
        foreach (var m in scratch.Measurements.Where(m => needed.Contains(m.Name)))
            if (!Exists(target, m.Name)) target.Measurements.Add(m);
        foreach (var v in scratch.Variables.Where(v => needed.Contains(v.Name)))
            if (!Exists(target, v.Name)) target.Variables.Add(v);
        target.Pieces.Add(piece);
        if (front != null || backBody != null) Blocks.MatchNotches(target, new PieceBuilder(target, piece), front, backBody);
        if (circle)
        {
            var back = ProjectEditor.DuplicatePiece(target, piece.Id, UniqueName(target, $"{pieceName} – {CoreText.T("back")}"));
            piece.Name = UniqueName(target, $"{pieceName} – {CoreText.T("front")}");
            back.Id = UniqueId(target, "circleskirtback");
            back.Placement.Region = "back";
            back.LayoutX = piece.LayoutX + Math.Ceiling(ProjectEvaluator.Evaluate(target).Piece(piece.Id)!.Bounds.Width) + 10;
            ProjectEditor.AddSeam(target, piece.Id, 1, back.Id, 1, name: CoreText.T("Side seams"));
        }
        return piece;
    }

    /// <summary>Distance from the neck base to the waist, where skirts and trousers hang (cm).</summary>
    internal static double WaistOf(Project p)
    {
        var name = p.Measurements.FirstOrDefault(m => NameLocalizer.Translate(m.Name, "en") == "backLength")?.Name;
        if (name != null && ProjectEvaluator.Evaluate(p).Values.GetValueOrDefault(name) is > 0 and var length) return length;
        return p.Audience == "women" ? 41 : 45;
    }

    /// <summary>The bodice block of the project whose armhole a sleeve is drafted for.</summary>
    private static Piece? BodiceOf(Project p, string region) => p.Pieces.FirstOrDefault(x =>
        x.Placement.Region == region && x.FindPoint("AP") != null && x.Outline.Any(s => s.From == "SH" && s.To == "AP"));

    private static PieceBuilder Build(Project p, string id, string name, string material)
    {
        switch (id)
        {
            case "bodice-front":
                return Blocks.Bodice(p, "piece", name, material, new Blocks.BodiceOptions { NeckDepth = "neckW + 1.5" }).ArmholeNotches("SH", back: false).Allowance("1");
            case "bodice-back":
                return Blocks.Bodice(p, "piece", name, material, new Blocks.BodiceOptions { NeckDepth = "2", Back = true }).ArmholeNotches("SH", back: true).Allowance("1");
            case "fitted-bodice-front":
                return FittedBodice(p, name, material, back: false);
            case "fitted-bodice-back":
                return FittedBodice(p, name, material, back: true);
            case "shirt-front":
                p.Variables.Add(new Variable { Name = "stand", Formula = "1.8", Description = CoreText.T("Button extension") });
                return Blocks.Bodice(p, "piece", name, material, new Blocks.BodiceOptions { NeckDepth = "neckW + 1", Extension = "stand" }).ArmholeNotches("SH", back: false).Allowance("1");
            case "sleeve":
                return Blocks.Sleeve(p, "piece", name, material).Allowance("1").Cut(2, pair: true);
            case "trouser-front":
                return TrouserBlock(p, name, material, back: false);
            case "trouser-back":
                return TrouserBlock(p, name, material, back: true);
            case "skirt":
            case "skirt-back":
            {
                var back = id == "skirt-back";
                var skirt = Blocks.Piece(p, "piece", name, material)
                    .Pt("W0", "0", back ? "0.7" : "0").Pt("WS", "waist/4 + dart + 0.5", "-0.8").Pt("H", "hip/4 + hipEase/4", "hipDepth")
                    .SkirtHem("skirtLen", "flare")
                    // the side runs through the hip point without a bend, and the waist meets the fold and the side squarely
                    .Pt("h1", "H.x - (HM.x - H.x)*H.y*0.55/(HM.y - H.y)", "H.y*0.45", true)
                    .Pt("w1", "WS.x*0.4", "W0.y", true).Pt("w2", "WS.x*0.7", "WS.y + (h1.x - WS.x)/(h1.y - WS.y)*WS.x*0.3", true)
                    .Outline("W0", "WS", "H", "HM", "C0").C("W0", "w1", "w2").Q("WS", "h1").Hem("HM", "H", "C0").Fold("C0")
                    .Label("W0", CoreText.T("waist")).Label("WS", CoreText.T("side")).Label("H", CoreText.T("side")).Label("HM", CoreText.T("hem")).Sa("HM", "3")
                    .Grain("hip/8", "10", "skirtLen - 8").Place(back ? "back" : "front").Allowance("1.5");
                ProjectEditor.AddDart(p, "piece", new OutlineSpot(0, 0.45), "dart", back ? "hipDepth*0.65" : "hipDepth/2");
                return skirt;
            }
            case var _ when CircleParts.ContainsKey(id):
            {
                // the two halves of the ring are cut on the fold, so each half piece spans a quarter of the whole angle
                var part = p.Variables[^1].Name;
                var handle = $"tan(90*{part}/4)*4/3"; // a cubic with handles this long (times the radius) follows the arc
                void Arc(PieceBuilder b, string to, string r, string c1, string c2) => b
                    .Pt(c1, $"{r}*{handle}", r, true)
                    .Pt(c2, $"{to}.x - {to}.y*{handle}", $"{to}.y + {to}.x*{handle}", true);
                var ring = Blocks.Piece(p, "piece", name, material)
                    .Pt("W0", "0", $"(waist + 1)/(2*pi*{part})").Pt("WS", $"W0.y*sin(90*{part})", $"W0.y*cos(90*{part})")
                    .Pt("C0", "0", "W0.y + skirtLen").Pt("HM", $"C0.y*sin(90*{part})", $"C0.y*cos(90*{part})");
                Arc(ring, "WS", "W0.y", "w1", "w2");
                Arc(ring, "HM", "C0.y", "h1", "h2");
                return ring.Outline("W0", "WS", "HM", "C0").C("W0", "w1", "w2").C("HM", "h2", "h1").Fold("C0")
                    .Label("W0", CoreText.T("waist")).Label("WS", CoreText.T("side")).Label("HM", CoreText.T("hem")).Sa("HM", "1.5")
                    .Grain("W0.y*0.15", "W0.y + skirtLen*0.2", "W0.y + skirtLen*0.85").Place("front").Allowance("1.5");
            }
            case "rectangle":
                return Blocks.Rect(p, "piece", name, material, "30", "10").Allowance("1");
            case "circle":
            {
                // four cubic arcs approximate a circle (k = 0.5523 · r)
                p.Variables.Add(new Variable { Name = "radius", Formula = "10", Description = CoreText.T("Radius") });
                var b = Blocks.Piece(p, "piece", name, material)
                    .Pt("N", "0", "-radius").Pt("E", "radius", "0").Pt("S", "0", "radius").Pt("W", "-radius", "0")
                    .Pt("n1", "radius*0.5523", "-radius", true).Pt("e1", "radius", "-radius*0.5523", true)
                    .Pt("e2", "radius", "radius*0.5523", true).Pt("s1", "radius*0.5523", "radius", true)
                    .Pt("s2", "-radius*0.5523", "radius", true).Pt("w1", "-radius", "radius*0.5523", true)
                    .Pt("w2", "-radius", "-radius*0.5523", true).Pt("n2", "-radius*0.5523", "-radius", true)
                    .Outline("N", "E", "S", "W")
                    .C("N", "n1", "e1").C("E", "e2", "s1").C("S", "s2", "w1").C("W", "w2", "n2")
                    .Grain("0", "-radius*0.6", "radius*0.6").Place("flat").Allowance("1");
                return b;
            }
            default:
                throw new EditException(CoreText.F("Unknown block '{0}'", id));
        }
    }

    /// <summary>
    /// A bodice that ends in the waist. y = 0 is the neck at the shoulder, 2 cm above the nape, so the waist lies at backLength + 2. The front
    /// is longer by the bust dart, which the side seam takes up again; the waist is as wide as that of the skirt blocks.
    /// </summary>
    private static PieceBuilder FittedBodice(Project p, string name, string material, bool back)
    {
        const string bustLine = "chest*0.2 + 8.5"; // the fullest place, down from the neck at the shoulder
        var waist = back ? "backLength + 2" : "backLength + 2 + bustDart";
        var b = Blocks.Bodice(p, "piece", name, material, new Blocks.BodiceOptions
            {
                Q = "bustQ", Length = waist, HemFlare = "0", ArmDepth = "bodiceDepth", NeckDepth = back ? "2" : "neckW + 1.5", Back = back,
            })
            // the sides slant in to the waist, and the waist meets them squarely
            .Pt("HS", "(waist + waistEase)/4 + waistDart", $"{waist} + (AP.x - HS.x)*HS.x*0.3/({waist} - AP.y)").Hem("HS", "AP", "CH")
            .Label("HS", CoreText.T("waist")).Sa("HS", "1.5", CoreText.T("waist"))
            .Grain("bustQ*0.2", "bodiceDepth", "backLength - 4")
            .ArmholeNotches("SH", back).Allowance("1");
        if (!back)
        {
            // both legs lie on the side seam; the tip points at the bust and ends 2.5 cm before it
            string OnSide(string y) => $"AP.x + (HS.x - AP.x)*({y} - AP.y)/(HS.y - AP.y)";
            b.Pt("B1", OnSide("B1.y"), bustLine).Pt("B2", OnSide("B2.y"), "B1.y + bustDart")
                .Pt("BT", "chest/10 + 2.8", "(B1.y + B2.y)/2 + ((B1.x + B2.x)/2 - BT.x)*(HS.x - AP.x)/(HS.y - AP.y)")
                .Line("B1", "BT", CoreText.T("dart")).Line("BT", "B2", CoreText.T("dart"));
        }
        // under the bust point, 41% of the way from the centre to the side
        ProjectEditor.AddDart(p, "piece", new OutlineSpot(b.EdgeFrom("HS"), 0.605), "waistDart", back ? "backLength - bodiceDepth" : $"max(backLength + bustDart - ({bustLine}) - 0.5; 6)");
        return b;
    }

    /// <summary>
    /// The trouser leg with the hips as high as they are on a child and a waist 1.5 cm wider than the body: the back is taken in by a dart.
    /// </summary>
    private static PieceBuilder TrouserBlock(Project p, string name, string material, bool back)
    {
        var leg = Blocks.Trouser(p, "piece", name, material, back, crotchDrop: "hip*0.015 - 0.6")
            .Pt("WS", back ? "waist/4 + 2.4 + backDart" : "waist/4 + 0.25", "0")
            .Pt("H", back ? "hip/4 + 2.5" : "hip/4 + 1", "hipDepth")
            .Pt("hs", back ? "hip/4 + 2.8" : "hip/4 + 1.2", "hipDepth*0.45", true)
            .Allowance("1").Cut(2, pair: true);
        if (back) ProjectEditor.AddDart(p, "piece", new OutlineSpot(0, 0.45), "backDart", "hipDepth*0.6");
        return leg;
    }

    /// <summary>True when the project names its standard measurements in Polish.</summary>
    public static bool UsesPolishNames(Project p) =>
        p.Measurements.Any(m => NameLocalizer.Translate(m.Name, "en") != m.Name)
        || (p.Measurements.Count == 0 && CoreText.Language == "pl");

    private static bool Exists(Project p, string name) =>
        p.Measurements.Any(m => m.Name == name) || p.Variables.Any(v => v.Name == name);

    private static IEnumerable<string> Identifiers(string formula) =>
        System.Text.RegularExpressions.Regex.Matches(formula, @"[\p{L}_][\p{L}\p{Nd}_]*").Select(m => m.Value);

    private static string UniqueId(Project p, string baseId)
    {
        var id = baseId;
        for (var i = 2; p.Pieces.Any(x => x.Id == id); i++) id = baseId + i;
        return id;
    }

    private static string UniqueName(Project p, string baseName)
    {
        var n = baseName;
        for (var i = 2; p.Pieces.Any(x => x.Name == n); i++) n = $"{baseName} {i}";
        return n;
    }
}
