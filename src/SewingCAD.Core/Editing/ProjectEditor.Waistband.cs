using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Where a waistband opens. <see cref="None"/>: a closed ring, pulled on.</summary>
public enum WaistbandOpening { Front, Back, Side, None }

/// <param name="Height">Finished height (formula, cm); the band is cut twice as high and folded.</param>
/// <param name="Overlap">How far one end reaches under the other for the button (formula, cm).</param>
public sealed record WaistbandSpec(string Height = "4", string Overlap = "3")
{
    /// <summary>Null = where the garment opens, see <see cref="ProjectEditor.OpeningOf"/>.</summary>
    public WaistbandOpening? Opening { get; init; }
    /// <summary>Add a step to the instructions.</summary>
    public bool Step { get; init; } = true;
    /// <summary>Add a piece of interfacing for a band that opens. Null = together with the step, which asks for it.</summary>
    public bool? Interfacing { get; init; }
}

public static partial class ProjectEditor
{
    /// <summary>
    /// Drafts a straight, folded waistband for the given waist edges (one half of the garment, as drawn) and sews it on. Its length
    /// follows the edges with their darts closed; notches mark the centres and the sides.
    /// </summary>
    public static Piece AddWaistband(Project p, IReadOnlyList<(string Piece, int Edge)> edges, WaistbandSpec spec, string? name = null, string? materialId = null)
    {
        if (edges.Count == 0) throw new EditException(CoreText.T("Choose the waist edges"));
        var opening = spec.Opening ?? OpeningOf(p, edges) ?? WaistbandOpening.Side;
        var closed = opening == WaistbandOpening.None;
        RequireFormula(spec.Height, "height");
        if (!closed) RequireFormula(spec.Overlap, "overlap");
        if (!(ProjectEvaluator.EvaluateFormula(p, spec.Height) > 0)) throw new EditException(CoreText.F("{0} must be greater than zero", CoreText.T("height")));
        if (!closed && !(ProjectEvaluator.EvaluateFormula(p, spec.Overlap) >= 0)) throw new EditException(CoreText.F("{0} must be greater than zero", CoreText.T("overlap")));

        // sewn length of each edge for the whole garment
        var sums = new Dictionary<bool, List<string>> { [false] = [], [true] = [] };
        var ev = ProjectEvaluator.Evaluate(p);
        var back = false;
        var top = double.MaxValue;
        Piece? first = null;
        foreach (var (id, edge) in edges.Distinct())
        {
            var piece = GetPiece(p, id);
            RequireEdge(piece, edge);
            var made = RequireEvaluated(p, piece);
            if (piece.Outline[edge].IsFold) throw new EditException(CoreText.T("The fold is not a waist edge"));
            // the backing of a pocket belongs to the panel named before it
            if (piece.Placement.Region.EndsWith("back", StringComparison.Ordinal) || piece.Placement.Region.EndsWith("front", StringComparison.Ordinal))
                back = piece.Placement.Region.EndsWith("back", StringComparison.Ordinal);
            var of = NameInFormulas(piece);
            var length = $"{of}.{piece.Outline[edge].From}.len" + string.Concat(Darts.Find(made).Where(d => d.Edge == edge)
                .Select(d => $" - hypot({of}.{d.LegA}.x - {of}.{d.LegB}.x; {of}.{d.LegA}.y - {of}.{d.LegB}.y)"));
            var copies = piece.MirroredPair || piece.CutOnFold || piece.Outline.Any(s => s.IsFold) ? 2 : Math.Max(1, piece.CutCount);
            sums[back].Add(copies switch { 2 => length, 1 => $"({length})/2", _ => $"({length})*{copies}/2" });
            top = Math.Min(top, piece.Placement.Top);
            first ??= piece;
        }

        name = string.IsNullOrWhiteSpace(name) ? CoreText.T("Waistband") : name;
        var band = AddPiece(p, name, materialId ?? (first!.MaterialId.Length > 0 ? first.MaterialId : null));
        var polish = BlockLibrary.UsesPolishNames(p);
        var height = Named(p, band, spec.Height, polish ? "_wys" : "_height", CoreText.T(BandHeight));
        var overlap = closed ? "0" : Named(p, band, spec.Overlap, polish ? "_zakładka" : "_overlap", CoreText.T(BandOverlap));

        // half of the front and half of the back; hidden points, so that the formulas below stay short
        var all = string.Join(" + ", sums[false].Concat(sums[true]));
        var known = sums.Values.All(s => s.Count > 0);
        var half = AddHidden(band, "k", known ? string.Join(" + ", sums[false]) : $"({all})/2", known ? string.Join(" + ", sums[true]) : $"({all})/2");
        var (f, b) = ($"{half}.x", $"{half}.y");
        var parts = opening switch
        {
            WaistbandOpening.Front => new[] { f, b, b, f },
            WaistbandOpening.Side => [f, f, b, b],
            _ => [b, f, f, b],
        };
        void Point(string n, string x, string y, bool construction = false) => SetPoint(p, band.Id, n, x, y, construction ? true : null);
        Point("A", "0", "0");
        Point("B", $"{overlap} + 2*{half}.x + 2*{half}.y", "0");
        if (closed) band.FindPoint("B")!.X = $"2*{half}.x + 2*{half}.y";
        Point("C", "B.x", $"2*{height}");
        Point("D", "0", "C.y");
        foreach (var (from, to) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "A") }) AddSegment(p, band.Id, from, to);
        band.Outline[2].Label = CoreText.T("waist");
        // cut edges must match when the band is sewn on
        var waist = GetPiece(p, edges[0].Piece);
        band.Outline[2].SeamAllowance = ProjectEvaluator.EvaluateFormula(p, waist.Outline[edges[0].Edge].SeamAllowance ?? waist.SeamAllowance, waist).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        Point("E", "0", $"C.y/2", true);
        Point("F", "B.x", "E.y", true);
        AddSegment(p, band.Id, "E", "F", isInternal: true, label: CoreText.T("fold line"));
        // where the centres and side seams meet the band, on the edge that is sewn
        var at = overlap;
        if (!closed)
        {
            Point("N0", overlap, "C.y", true);
            band.Notches.Add("N0");
        }
        for (var i = 0; i < 3; i++)
        {
            at = i == 0 && closed ? parts[0] : i == 0 ? $"N0.x + {parts[0]}" : $"N{i}.x + {parts[i]}";
            Point($"N{i + 1}", at, "C.y", true);
            band.Notches.Add($"N{i + 1}");
        }
        // cut along the selvedge: a waistband must not stretch
        Point("G1", "B.x*0.35", "C.y*0.75", true);
        Point("G2", "B.x*0.65", "C.y*0.75", true);
        band.Grainline.AddRange(["G1", "G2"]);
        band.Placement.Region = "waistband";
        band.Placement.Folded = true;
        band.Placement.Top = Math.Max(0, top - 1);
        band.Notes = closed
            ? CoreText.T("Sew the short ends together, then the band to the waist. Fold it in half.")
            : CoreText.T("Interface the whole length, fold in half. The notches mark the overlap, the centres and the side seams.");

        var seam = AddSeam(p, band.Id, 2, edges[0].Piece, edges[0].Edge, null, 1, name);
        foreach (var (piece, edge) in edges.Distinct().Skip(1)) AddSeamEdge(p, seam.Id, false, piece, edge);
        RequireUnsewnEdges(p, seam);
        if (closed) AddSeam(p, band.Id, 1, band.Id, 3, name: CoreText.F("{0} – ends", name));
        else
        {
            SetSeamEase(p, seam.Id, overlap);
            AddAccessory(p, AccessoryTypes.Button, band.Id, $"{overlap}/2", $"{height}/2", size: 1.8, name: CoreText.T("Waistband button"));
        }
        RequireSound(p, band);
        if (!closed && (spec.Interfacing ?? spec.Step)) AddWaistbandInterfacing(p, band);
        if (spec.Step) AddWaistbandStep(p, band, seam, opening, height, overlap);
        return band;
    }

    private const string BandHeight = "Finished height of the waistband", BandOverlap = "Overlap of the waistband for the button";

    /// <summary>The height and overlap named for a waistband that is gone, unless something else uses them.</summary>
    private static void RemoveWaistbandVariables(Project p)
    {
        var texts = new HashSet<string>();
        foreach (var language in new[] { "en", "pl" })
        {
            using var _ = CoreText.Use(language);
            texts.UnionWith([CoreText.T(BandHeight), CoreText.T(BandOverlap)]);
        }
        foreach (var variable in p.Variables.Where(v => texts.Contains(v.Description)).ToList())
        {
            var used = false;
            Renaming.RewriteFormulas(p, f =>
            {
                used |= Renaming.ReplaceIdentifier(f, variable.Name, "") != f;
                return f;
            });
            if (!used) p.Variables.Remove(variable);
        }
    }

    /// <summary>Interfacing for the outer half of a folded waistband, with its fabric, so that it is on the shopping list.</summary>
    private static Piece AddWaistbandInterfacing(Project p, Piece band)
    {
        var piece = AddPiece(p, CoreText.F("{0} – interfacing", band.Name), InterfacingMaterial(p).Id);
        var of = NameInFormulas(band);
        foreach (var (name, x, y) in new[] { ("A", "0", "0"), ("B", $"{of}.B.x", "0"), ("C", "B.x", $"{of}.C.y/2"), ("D", "0", "C.y") }) SetPoint(p, piece.Id, name, x, y);
        SetOutlineFromPoints(p, piece.Id, ["A", "B", "C", "D"]);
        // it stretches as little as the band: along the selvedge as well
        SetPoint(p, piece.Id, "G1", "B.x*0.4", "C.y/2", true);
        SetPoint(p, piece.Id, "G2", "B.x*0.6", "C.y/2", true);
        piece.Grainline = ["G1", "G2"];
        piece.SeamAllowance = "0";
        piece.Placement.Region = "flat";
        piece.Placement.Hidden = true;
        piece.Notes = CoreText.T("Fuse it to the outer half of the waistband, up to the fold line. It has no seam allowance.");
        (piece.LayoutX, piece.LayoutY) = (band.LayoutX, band.LayoutY + ProjectEvaluator.Evaluate(p).Piece(band.Id)!.Bounds.Height + 5);
        RequireSound(p, piece);
        return piece;
    }

    /// <summary>
    /// The waist of the whole garment for a waistband: the given edges and what follows them over the sewn sides (see <see cref="EdgesAround"/>).
    /// <paramref name="missing"/> names panels with a waist that is not joined to them, for which the band would be too short.
    /// </summary>
    public static List<(string Piece, int Edge)> WholeWaist(Project p, IReadOnlyList<(string Piece, int Edge)> edges, out IReadOnlyList<string> missing)
    {
        var result = edges.Distinct().ToList();
        foreach (var (piece, edge) in edges)
            foreach (var next in EdgesAround(p, piece, edge))
                if (!result.Contains(next)) result.Add(next);
        // the way round is the order for the seam
        if (edges.Count > 0 && EdgesAround(p, edges[0].Piece, edges[0].Edge) is var around && result.All(around.Contains)) result = around;
        var ev = ProjectEvaluator.Evaluate(p);
        // another garment, or a lining, has a waist of its own; a front without a back (or the other way round) has not
        bool Has(string side) => result.Any(e => GetPiece(p, e.Piece).Placement.Region.EndsWith(side, StringComparison.Ordinal));
        missing = [.. ev.Pieces.Where(x => result.All(e => e.Piece != x.Source.Id) && WaistEdge.Of(x).Count > 0)
            .Where(x => !Has(x.Source.Placement.Region.EndsWith("back", StringComparison.Ordinal) ? "back" : "front")).Select(x => x.Source.Name)];
        return result;
    }

    /// <summary>Where the zip or fly of the panels below a waistband is; null when they have none.</summary>
    public static WaistbandOpening? OpeningOf(Project p, IReadOnlyList<(string Piece, int Edge)> edges)
    {
        var ev = ProjectEvaluator.Evaluate(p);
        foreach (var id in edges.Select(e => e.Piece).Distinct())
        {
            if (ev.Piece(id) is not { IsValid: true } piece) continue;
            foreach (var zip in p.Accessories.Where(a => a.PieceId == id && a.Type == AccessoryTypes.Zipper))
            {
                if (ZipLine(p, zip) is not var (a, b)) continue;
                var top = WaistEdge.Depth(piece, a) < WaistEdge.Depth(piece, b) ? a : b;
                if (WaistEdge.Depth(piece, top) > 6) continue; // a pocket
                if (!WaistEdge.IsNearCentre(piece, top)) return WaistbandOpening.Side;
                return piece.Source.Placement.Region.EndsWith("back", StringComparison.Ordinal) ? WaistbandOpening.Back : WaistbandOpening.Front;
            }
        }
        return null;
    }

    /// <summary>What does not go together when a waistband opens at a place where the garment does not; null when all is well.</summary>
    public static string? OpeningWarning(Project p, IReadOnlyList<(string Piece, int Edge)> edges, WaistbandOpening opening)
    {
        if (opening == WaistbandOpening.None) return null;
        var zip = OpeningOf(p, edges);
        if (zip == opening) return null;
        if (zip is { } at) return CoreText.F("The waistband opens {0}, but the zip is {1}", PlaceOf(opening), PlaceOf(at));
        var side = opening == WaistbandOpening.Back ? "back" : "front";
        if (opening != WaistbandOpening.Side && edges.Select(e => GetPiece(p, e.Piece)).Any(x => x.Placement.Region.EndsWith(side, StringComparison.Ordinal) && x.Outline.Any(s => s.IsFold)))
            return CoreText.F("The waistband opens {0}, but {1} is cut on the fold and does not open there. Add a zip to that edge: it becomes a seam", PlaceOf(opening), edges.Select(e => GetPiece(p, e.Piece)).First(x => x.Placement.Region.EndsWith(side, StringComparison.Ordinal)).Name);
        return CoreText.F("The waistband opens {0}, but there is no zip yet: without one it does not go over the hips", PlaceOf(opening));
    }

    private static string PlaceOf(WaistbandOpening opening) => CoreText.T(opening switch
    {
        WaistbandOpening.Front => "at the centre front",
        WaistbandOpening.Back => "at the centre back",
        _ => "at the side",
    });

    /// <summary>
    /// The waist all the way round, starting from one of its edges: from panel to panel over the seams that end there. An edge
    /// whose neighbours are not sewn yet is returned alone.
    /// </summary>
    public static List<(string Piece, int Edge)> EdgesAround(Project p, string pieceIdOrName, int edge)
    {
        var start = GetPiece(p, pieceIdOrName);
        RequireEdge(start, edge);
        var ev = ProjectEvaluator.Evaluate(p);
        var result = new List<(string Piece, int Edge)> { (start.Id, edge) };
        foreach (var forward in new[] { true, false })
        {
            var (at, onward) = (result[0], forward);
            if (!forward) at = (start.Id, edge);
            while (Next(at, onward) is var (next, direction) && !result.Contains(next))
            {
                if (forward) result.Add(next);
                else result.Insert(0, next);
                (at, onward) = (next, direction);
            }
        }
        return result;

        ((string Piece, int Edge) Edge, bool Forward)? Next((string Piece, int Edge) from, bool forward)
        {
            if (ev.Piece(from.Piece) is not { IsValid: true } piece) return null;
            var n = piece.Edges.Count;
            var line = piece.Edges[from.Edge].Points;
            var corner = forward ? line[^1] : line[0];
            var heading = (forward ? line[^1] - line[^2] : line[0] - line[1]).Normalized;
            // behind a slanted pocket the waist goes on in a piece drawn in the same place
            foreach (var other in ev.Pieces.Where(x => x != piece && x.IsValid && x.Source.Placement.Region == piece.Source.Placement.Region && x.Source.Placement.Region != "flat"))
                for (var i = 0; i < other.Edges.Count; i++)
                {
                    var points = other.Edges[i].Points;
                    if (Vec2.Distance(points[0], corner) < 0.05 && Vec2.Dot((points[1] - points[0]).Normalized, heading) > 0.9 && i != from.Edge) return ((other.Source.Id, i), true);
                    if (Vec2.Distance(points[^1], corner) < 0.05 && Vec2.Dot((points[^2] - points[^1]).Normalized, heading) > 0.9 && i != from.Edge) return ((other.Source.Id, i), false);
                }
            var neighbour = ((from.Edge + (forward ? 1 : -1)) % n + n) % n;
            if (piece.Edges[neighbour].Source.IsFold) return null;
            if (p.Seams.FirstOrDefault(s => !s.IsSelfSeam() && s.AllEdges().Contains((from.Piece, neighbour))) is not { } seam) return null;
            var (mine, others) = seam.SideA().Contains((from.Piece, neighbour)) ? (seam.SideA(), seam.SideB()) : (seam.SideB(), seam.SideA());
            double Height((string Piece, int Edge) e, bool atEnd)
            {
                if (ev.Piece(e.Piece) is not { IsValid: true } x || e.Edge >= x.Edges.Count) return double.NaN;
                return WaistEdge.Depth(x, atEnd ? x.Edges[e.Edge].Points[^1] : x.Edges[e.Edge].Points[0]) + x.Source.Placement.Top;
            }
            // the same end of the seam on its other side
            var ends = others.SelectMany(e => new[] { (Edge: e, AtEnd: false), (Edge: e, AtEnd: true) }).Where(e => !double.IsNaN(Height(e.Edge, e.AtEnd))).ToList();
            if (ends.Count == 0) return null;
            var here = Height((from.Piece, neighbour), !forward);
            var upper = mine.SelectMany(e => new[] { Height(e, false), Height(e, true) }).Where(h => !double.IsNaN(h)).All(h => h > here - 0.5);
            var end = upper ? ends.MinBy(e => Height(e.Edge, e.AtEnd)) : ends.MaxBy(e => Height(e.Edge, e.AtEnd));
            var count = ev.Piece(end.Edge.Piece)!.Edges.Count;
            var found = ((end.Edge.Edge + (end.AtEnd ? 1 : -1)) % count + count) % count;
            return ev.Piece(end.Edge.Piece)!.Edges[found].Source.IsFold ? null : ((end.Edge.Piece, found), end.AtEnd);
        }
    }
}
