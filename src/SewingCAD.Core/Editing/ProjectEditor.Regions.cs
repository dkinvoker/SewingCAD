using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>What part of a garment a drawn piece is.</summary>
public static partial class ProjectEditor
{
    private static readonly (string Word, string Region)[] RegionWords =
    [
        // the first word found wins: a back pocket is a pocket
        ("kiesze", "pocket"), ("pocket", "pocket"), ("kaptur", "hood"), ("hood", "hood"), ("kołnierz", "collar"), ("collar", "collar"), ("stójk", "collar"),
        ("rękaw", "sleeve-left"), ("sleeve", "sleeve-left"), ("mankiet", "cuff-left"), ("cuff", "cuff-left"), ("pasek", "waistband"), ("waistband", "waistband"),
        ("nogawka tył", "leg-back"), ("tył nogawki", "leg-back"), ("tył spodni", "leg-back"), ("trouser back", "leg-back"), ("back leg", "leg-back"),
        ("nogawk", "leg-front"), ("przód spodni", "leg-front"), ("trouser front", "leg-front"), ("front leg", "leg-front"),
        ("tył", "back"), ("plecy", "back"), ("back", "back"), ("przód", "front"), ("front", "front"),
    ];

    /// <summary>The body region a name speaks of ("Tył", "Rękaw lewy"), or null.</summary>
    public static string? RegionOfName(string name)
    {
        var text = name.ToLowerInvariant();
        return RegionWords.FirstOrDefault(w => text.Contains(w.Word, StringComparison.Ordinal)).Region;
    }

    /// <summary>Guesses the region of a closed piece from its name, its shape and what the project has already.</summary>
    public static string SuggestRegion(Project p, string pieceIdOrName)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (p.IsObject || ShapeOf(p, piece) is not { } shape) return piece.Placement.Region;
        if (RegionOfName(piece.Name) is { } named) return named;
        var others = p.Pieces.Where(x => x != piece && x.Outline.Count >= 3 && !x.Placement.Hidden).ToList();
        bool Has(string region) => others.Any(x => x.Placement.Region == region);
        string FrontOrBack(string front, string back, Func<Piece, bool> alike) =>
            others.Any(x => x.Placement.Region == front && alike(x)) && !others.Any(x => x.Placement.Region == back && alike(x)) ? back : front;

        if (shape.IsBodice) return FrontOrBack("front", "back", x => x.Placement.Top <= 15);
        var (narrow, wide) = (Math.Min(shape.Width, shape.Height), Math.Max(shape.Width, shape.Height));
        if (narrow <= 16 && wide > 4 * narrow)
        {
            if (shape.Height > shape.Width) return "flat";
            // longer than any collar: it goes round the waist, also when it is the first piece drawn
            var neck = MeasurementNamed(p, "neck") is { } measured ? ProjectEvaluator.EvaluateFormula(p, measured) : 38;
            if (wide > 1.4 * neck) return "waistband";
            var lower = others.Any(x => x.Placement.Region is "leg-front" or "leg-back" || x.Placement is { Top: > 15, Region: "front" or "back" });
            return lower ? "waistband" : wide < 30 && Has("sleeve-left") ? "cuff-left" : "collar";
        }
        if (wide < 28 && !HangsFromWaist(shape)) return "pocket";
        if (IsLeg(shape)) return FrontOrBack("leg-front", "leg-back", _ => true);
        if (HangsFromWaist(shape)) return FrontOrBack("front", "back", x => x.Placement.Top > 15);
        // a cap: highest in the middle, both undersleeve corners lower
        if (!Has("sleeve-left") && (Has("front") || Has("back")) && shape.SpanAt(shape.Top + 1) is var (a, b) && Math.Abs((a + b) / 2 - (shape.Left + shape.Right) / 2) < 0.2 * shape.Width
            && shape.WidthAt(shape.Top + 1) < 0.6 * shape.Width) return "sleeve-left";
        return FrontOrBack("front", "back", x => x.Placement.Top <= 15);
    }

    /// <summary>
    /// Says what part of the garment a piece is. Skirts, trousers and waistbands go down to the waist in the 3D view, sleeves, cuffs
    /// and legs are cut as a pair.
    /// </summary>
    public static void SetRegion(Project p, string pieceIdOrName, string region)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (!Drape.GarmentLayout.Regions.Contains(region)) throw new EditException(CoreText.F("Unknown region '{0}'. Known: {1}", region, string.Join(", ", Drape.GarmentLayout.Regions)));
        var shape = ShapeOf(p, piece);
        piece.Placement.Region = region;
        if (p.IsObject) return;
        var low = region is "leg-front" or "leg-back" or "waistband" || region is "front" or "back" && shape is { IsBodice: false } && HangsFromWaist(shape);
        if (low && piece.Placement.Top <= 15) piece.Placement.Top = BlockLibrary.WaistOf(p);
        else if (!low && region != "pocket") piece.Placement.Top = 0;
        if (region.Split('-')[0] is "sleeve" or "cuff" or "leg" && piece.CutCount == 1) (piece.CutCount, piece.MirroredPair) = (2, !piece.CutOnFold);
        else if (region is "front" or "back" && piece.CutOnFold) (piece.CutCount, piece.MirroredPair) = (1, false);
    }

    /// <summary>Puts the centre edge of a half on the fold, or takes it off.</summary>
    public static void SetHalfOnFold(Project p, string pieceIdOrName, bool onFold)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (!onFold)
        {
            foreach (var s in piece.Outline) s.IsFold = false;
            piece.CutOnFold = false;
            return;
        }
        if (piece.Outline.Any(s => s.IsFold))
        {
            piece.CutOnFold = true;
            return;
        }
        if (ShapeOf(p, piece) is not { CentreEdge: >= 0 and var centre }) throw new EditException(CoreText.T("The piece has no straight upright edge at its side that could lie on the fold"));
        if (!MakeUpright(p, piece, piece.Outline[centre])) throw new EditException(CoreText.T("The edge would have to be made upright first, but both its ends are tied to other points by formulas"));
        piece.Outline[centre].IsFold = piece.CutOnFold = true;
        (piece.CutCount, piece.MirroredPair) = (1, false);
    }

    /// <summary>
    /// Straightens an edge that leans a little, so that the opened piece has a straight middle: the end drawn as a number goes over the other
    /// one, preferably that farther from x = 0. False when both ends are formulas.
    /// </summary>
    private static bool MakeUpright(Project p, Piece piece, Segment edge)
    {
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        if (Math.Abs(at[edge.From].X - at[edge.To].X) < 0.005) return true;
        var ends = new[] { edge.From, edge.To }.OrderByDescending(n => Math.Abs(at[n].X)).Select(n => piece.FindPoint(n)!).ToList();
        if (ends.FirstOrDefault(x => FormulaMath.IsNumber(x.X)) is not { } moved) return false;
        moved.X = ends.First(x => x != moved).X;
        return true;
    }

    /// <summary>The piece has an edge that can lie on the fold, or one that does.</summary>
    public static bool CanBeOnFold(Project p, EvaluatedPiece piece) => piece.Source.Outline.Any(s => s.IsFold) || PieceShape.Of(piece, Chest(p)) is { CentreEdge: >= 0 };

    /// <summary>
    /// What a freshly closed outline still needs: the region of the body, half of a front or back on the fold, and a grain line. What the
    /// piece has already stays.
    /// </summary>
    public static void FinishOutline(Project p, string pieceIdOrName)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (ShapeOf(p, piece) is not { } shape) return;
        if (!p.IsObject && piece.Placement.Region == "front" && piece.Placement.Top == 0)
        {
            var region = SuggestRegion(p, piece.Id);
            if (region is "front" or "back" && (shape.IsBodice || HangsFromWaist(shape)) && shape.CentreEdge >= 0 && !piece.MirroredPair && MakeUpright(p, piece, piece.Outline[shape.CentreEdge])) SetHalfOnFold(p, piece.Id, true);
            SetRegion(p, piece.Id, region);
        }
        if (piece.Grainline.Count == 0) SetGrain(p, piece.Id);
    }

    internal static PieceShape? ShapeOf(Project p, Piece piece) => ProjectEvaluator.Evaluate(p).Piece(piece.Id) is { } made ? PieceShape.Of(made, Chest(p)) : null;

    private static double Chest(Project p) => MeasurementNamed(p, "chest") is { } name ? ProjectEvaluator.EvaluateFormula(p, name) : 92;

    /// <summary>What the project calls a standard measurement, or null when it does not have it.</summary>
    private static string? MeasurementNamed(Project p, string english) => p.Measurements.FirstOrDefault(m => NameLocalizer.Translate(m.Name, "en") == english)?.Name;

    /// <summary>A skirt panel: wide at once from the top, without a neckline.</summary>
    private static bool HangsFromWaist(PieceShape shape) =>
        !shape.IsBodice && shape.IsHalf && shape.Height > 25 && shape.WidthAt(shape.Top + 1.5) > 0.45 * shape.WidthAt(shape.Top + Math.Min(20, 0.4 * shape.Height));

    /// <summary>A trouser leg: long, widest at the crotch and clearly narrower at the hem.</summary>
    private static bool IsLeg(PieceShape shape)
    {
        if (shape.IsBodice || shape.Height < 30 || shape.SpanAt(shape.Top + 2) is not var (left, right)) return false;
        var widest = Enumerable.Range(3, 10).Select(i => shape.Top + i * 0.04 * shape.Height).MaxBy(shape.WidthAt);
        // the crotch sticks out past the centre of the waist, the hem comes back in
        return shape.SpanAt(widest) is var (l, r) && Math.Max(left - l, r - right) > 2.5 && shape.WidthAt(shape.Bottom - 1) < 0.85 * (r - l) && shape.WidthAt(shape.Top + 2) > 0.45 * (r - l);
    }
}
