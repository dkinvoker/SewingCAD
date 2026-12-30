using System.Text.RegularExpressions;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

public enum FitPoint { Chest, Waist, Hip, Head, WaistOpening }

public enum FitVerdict
{
    TooTight, Fitted, Regular, Loose,
    /// <summary>A pull-on waist wide enough for the hips: elastic or a drawstring takes it in.</summary>
    Gathered,
    /// <summary>The opening goes over the head or hips.</summary>
    GoesOver,
    TooSmall,
    CannotTell,
}

/// <summary>One place of the body compared with the garment (cm).</summary>
/// <param name="Body">Girth of the body there: chest, waist, hips; the head for the neck opening, the hips for the waist opening.</param>
/// <param name="Garment">Sewn girth of the garment (darts closed, overlaps and seam allowances not counted).</param>
/// <param name="Opened">Openings only: the girth with the fabric stretched and the zip or placket open; null when it opens all the way.</param>
/// <param name="Label">The verdict in words.</param>
/// <param name="Note">What it is based on, or why it cannot be told.</param>
public sealed record FitRow(FitPoint Point, string Place, double? Body, double? Garment, double? Opened, FitVerdict Verdict, string Label, string Note)
{
    public double? Ease => IsOpening ? null : Garment - Body;
    public bool IsOpening => Point is FitPoint.Head or FitPoint.WaistOpening;
    public bool IsProblem => Verdict is FitVerdict.TooTight or FitVerdict.TooSmall;
}

/// <param name="Note">Set when the girths of the garment cannot be measured at all.</param>
public sealed record SizeFit(string Size, IReadOnlyList<FitRow> Rows, string Note);

/// <summary>
/// Compares the sewn garment with the body in every size. The girths are measured on the pieces: from matching places of the
/// side seams straight across to the centre. What cannot be measured is said so, never guessed.
/// </summary>
public static class FitReport
{
    /// <summary>The report of every size; of the plain measurements when the project has no sizes.</summary>
    public static List<SizeFit> Run(Project project, string? language = null) =>
        project.Profiles.Count == 0
            ? [Measure(PatternCheck.EvaluateSize(project, null), CoreText.T("Default"), language)]
            : project.Profiles.Select(p => Measure(PatternCheck.EvaluateSize(project, p), p.Name, language)).ToList();

    /// <summary>The report of one evaluated size.</summary>
    /// <param name="language">"pl" or "en"; null = the language of the messages.</param>
    public static SizeFit Measure(EvaluatedProject ev, string size, string? language = null) => new Tape(ev, language == null ? CoreText.IsPolish : language == "pl").Report(size);

    /// <summary>How far a fabric can be stretched to put something on; 1 = not at all.</summary>
    private static double Stretch(string? fabric) => fabric switch
    {
        FabricTypes.Knit => 1.4,
        FabricTypes.Jersey => 1.35,
        FabricTypes.Fleece => 1.3,
        _ => 1,
    };

    private sealed class Tape(EvaluatedProject ev, bool pl)
    {
        private readonly Project _project = ev.Source;
        private readonly List<FitRow> _rows = [];
        private string L(string en, string polish) => pl ? polish : en;

        private static bool IsHalf(EvaluatedPiece p) => p.Source.CutOnFold || p.Source.MirroredPair || p.Source.Outline.Any(s => s.IsFold);
        private double? Body(string name) =>
            _project.Measurements.FirstOrDefault(m => NameLocalizer.Translate(m.Name, "en") == name) is { } m && ev.Values.TryGetValue(m.Name, out var v) && v > 0 ? v : null;
        private double StretchOf(EvaluatedPiece p) => Stretch(_project.FindMaterial(p.Source.MaterialId)?.Fabric);

        public SizeFit Report(string size)
        {
            if (_project.IsObject) return new SizeFit(size, [], L("This project is not clothing.", "Ten projekt nie jest ubraniem."));
            var worn = ev.Pieces.Where(p => p.IsValid && !p.Source.Placement.Hidden && p.Source.Placement.Region is "front" or "back" or "leg-front" or "leg-back").ToList();
            if (worn.Count == 0) return new SizeFit(size, [], L("No piece is placed on the body as a front or a back.", "Żaden element nie jest ułożony na ciele jako przód ani tył."));
            var broken = ev.Pieces.Where(p => !p.IsValid && p.Source.Outline.Count > 0).Select(p => p.Source.Name).ToList();
            if (broken.Count > 0) return new SizeFit(size, [], L("Correct the errors first: ", "Najpierw popraw błędy: ") + string.Join(", ", broken));

            var legs = worn.Where(p => p.Source.Placement.Region.StartsWith("leg", StringComparison.Ordinal)).ToList();
            var torso = worn.Except(legs).ToList();
            var shoulders = Shoulders(torso);
            var notes = new List<string>();
            if (torso.Count > 0)
            {
                // a skirt hangs from the waist
                var skirt = shoulders.Count == 0 && torso.Min(p => p.Source.Placement.Top) >= 0.6 * (Body("backLength") ?? 45);
                if (skirt) Lower(torso, notes);
                else Upper(torso, shoulders, legs.Count > 0, notes);
            }
            if (legs.Count > 0) Lower(legs, notes);
            return new SizeFit(size, _rows.OrderBy(r => r.Point).ToList(), string.Join(" ", notes.Distinct()));
        }

        // ---------------------------------------------------------------- tops and dresses

        private void Upper(List<EvaluatedPiece> pieces, List<(EvaluatedPiece Piece, int Edge)> shoulders, bool withLegs, List<string> notes)
        {
            Head(pieces, shoulders);
            if (SideSeam(pieces) is not { } side)
            {
                notes.Add(NoSides(pieces));
                return;
            }
            // depths are taken on a panel that reaches the shoulder and has no dart in its side
            var reference = new[] { side.Front, side.Back }
                .OrderBy(w => !w.Pieces.Any(p => shoulders.Any(s => s.Piece == p))).ThenBy(w => w.DartWidth).First();
            var first = reference.First;
            var neck = shoulders.Where(s => s.Piece == first).Select(s => Height(first, first.Edges[s.Edge].Points.Min(q => q.Y))).DefaultIfEmpty(0).Min();
            Girth(FitPoint.Chest, "chest", side, pieces, 0.1, false);
            if (Body("backLength") is not { } backLength)
            {
                notes.Add(L("Without the measurement backLength the height of the waist and hips is unknown.", "Bez wymiaru długośćPleców nie wiadomo, na jakiej wysokości są talia i biodra."));
                return;
            }
            if (withLegs) return; // the trousers of a set show the waist and hips
            var lowest = pieces.Max(p => Height(p, p.SeamLine.Max(q => q.Y)));
            foreach (var (point, measurement, height) in new[] { (FitPoint.Waist, "waist", neck + backLength), (FitPoint.Hip, "hip", neck + backLength + HipDepth) })
            {
                if (reference.DepthOf(height) is { } depth) Girth(point, measurement, side, pieces, depth, false);
                // a garment that ends higher has nothing to compare there; one that goes on needs a side seam
                else if (lowest > height + 5) Cannot(point, Body(measurement), L("no side seam joins the front and the back at this height", "na tej wysokości żaden szew boczny nie łączy przodu z tyłem"));
            }
        }

        /// <summary>The fullest place of the hips below the waist: 20 cm for an adult, less for a child.</summary>
        private double HipDepth => 20 * Math.Min(1, (Body("height") ?? 170) / 160);

        // ---------------------------------------------------------------- skirts and trousers

        private void Lower(List<EvaluatedPiece> pieces, List<string> notes)
        {
            if (SideSeam(pieces) is not { } side)
            {
                notes.Add(NoSides(pieces));
                return;
            }
            var legs = pieces[0].Source.Placement.Region.StartsWith("leg", StringComparison.Ordinal);
            var depth = HipDepth;
            var first = side.Front.First;
            // the side rises above the waist at the centre, from which the hips are measured
            if (Ring(first) == null && TopEdges(first, side) is { Count: > 0 } top)
                depth = side.Front.DepthOf(Height(first, top.Max(e => first.Edges[e].Points.Max(q => q.Y))) + depth) ?? depth;
            if (legs)
            {
                // below this the slice would run into the crotch extension
                var last = side.Front.Last;
                var left = side.Front.Parts[^1].Line[0].X > last.SeamLine.Average(q => q.X);
                var crotch = left ? last.SeamLine.MinBy(q => q.X).Y : last.SeamLine.MaxBy(q => q.X).Y;
                depth = Math.Min(depth, side.Front.DepthOf(Height(last, crotch - 5.5)) ?? depth);
            }
            Girth(FitPoint.Hip, "hip", side, pieces, depth, true);

            var (waist, stretch, band) = WaistEdge(side);
            // every panel that reaches the waist may hold the zip, not only those at the side
            var top0 = Height(first, side.Front.Parts.First(x => x.Piece == first).Line[0].Y);
            var reaching = pieces.Where(p => Height(p, p.SeamLine.Min(q => q.Y)) < top0 + 5 || side.Front.Pieces.Concat(side.Back.Pieces).Contains(p)).ToList();
            var slit = Slit(pieces.Concat(band).ToList(), reaching.Select(p => (p, UpperEdges(p).Union(side.Front.Pieces.Concat(side.Back.Pieces).Contains(p) ? TopEdges(p, side) : []).ToList())).ToList());
            var fastened = band.Any(p => Fasteners(p).Any());
            var hips = Body("hip");
            var pullOn = slit == null && !fastened;
            if (waist is not { } w)
            {
                Cannot(FitPoint.Waist, Body("waist"), L("the waist edge was not found", "nie znaleziono krawędzi talii"));
                return;
            }
            if (Body("waist") is { } body)
            {
                var gathered = pullOn && w - body > 8;
                Add(FitPoint.Waist, body, w, null, gathered ? FitVerdict.Gathered : Judge(FitPoint.Waist, w, body, stretch, true),
                    gathered ? L("by elastic or a drawstring", "gumką lub sznurkiem") : Fabric(stretch, w, body));
            }
            else Missing(FitPoint.Waist, "waist");
            if (hips is not { } h) Missing(FitPoint.WaistOpening, "hip");
            else if (slit == null && fastened && w * stretch < h)
                Cannot(FitPoint.WaistOpening, h, L("the waistband fastens, but no zip or slit shows how far it opens", "pasek jest zapinany, ale brak zamka lub rozcięcia, więc nie wiadomo, jak głęboko się otwiera"));
            else Opening(FitPoint.WaistOpening, h, w, stretch, slit);
        }

        /// <summary>Sewn length of the waist edge all the way round, or of a waistband that is shorter (gathers the waist).</summary>
        private (double? Length, double Stretch, List<EvaluatedPiece> Band) WaistEdge((Walk Front, Walk Back) side)
        {
            double sum = 0, stretch = double.MaxValue;
            var band = new List<EvaluatedPiece>();
            double? shorter = null;
            var counted = new HashSet<(EvaluatedPiece, int)>();
            foreach (var walk in new[] { side.Front, side.Back })
            {
                var piece = walk.First;
                var edges = TopEdges(piece, side);
                if (edges.Count == 0) return (null, 1, band);
                var banded = false;
                var all = edges.Select(e => (Piece: piece, Edge: e)).ToList();
                foreach (var seam in _project.Seams)
                foreach (var (mine, other) in Sides(seam))
                {
                    if (!mine.Any(m => m.Piece == piece && edges.Contains(m.Edge)) || other.Count == 0 || other.Any(o => o.Piece.Source.Placement.Region != "waistband")) continue;
                    (all, banded) = (mine, true);
                    band = other.Select(o => o.Piece).Distinct().ToList();
                    shorter = other.Sum(o => Sewn(o.Piece, o.Edge) * (IsHalf(o.Piece) ? 2 : 1));
                }
                // without a waistband the corner behind a slanted pocket is added from the pocket piece
                if (!banded) all.AddRange(walk.Parts.Where(x => x.Cover).SelectMany(x => TopEdges(x.Piece, side).Take(1).Select(e => (x.Piece, e))).Distinct());
                foreach (var e in all)
                    if (counted.Add(e)) (sum, stretch) = (sum + Sewn(e.Piece, e.Edge) * Copies(e.Piece), Math.Min(stretch, StretchOf(e.Piece)));
            }
            return shorter < sum ? (shorter, band.Min(StretchOf), band) : (sum, stretch, band);
        }

        /// <summary>Edges from the top of the side seam along the waist to the centre (or the other side).</summary>
        private static List<int> TopEdges(EvaluatedPiece piece, (Walk Front, Walk Back) side)
        {
            var walk = side.Front.Pieces.Contains(piece) ? side.Front : side.Back;
            var part = walk.Parts.First(x => x.Piece == piece);
            // the front of a slanted pocket goes from the side up its opening to the waist
            var pocket = !part.Cover && walk.Parts.Any(x => x.Cover);
            var top = part.Line[0];
            var n = piece.Edges.Count;
            var forward = Vec2.Distance(piece.Edges[part.Edge].Points[^1], top) < 0.01;
            var result = new List<int>();
            for (var k = 1; k < n; k++)
            {
                var i = ((part.Edge + (forward ? k : -k)) % n + n) % n;
                var d = piece.Edges[i].Points[^1] - piece.Edges[i].Points[0];
                if (pocket && k == 1 && !piece.Edges[i].Source.IsFold && Math.Abs(d.Y) > Math.Abs(d.X) * 1.01) continue;
                if (piece.Edges[i].Source.IsFold || Math.Abs(d.Y) > Math.Abs(d.X) * 1.01) break;
                result.Add(i);
            }
            return result;
        }

        /// <summary>The edges along the top of a panel.</summary>
        private static List<int> UpperEdges(EvaluatedPiece piece)
        {
            var top = piece.SeamLine.Min(q => q.Y);
            return Enumerable.Range(0, piece.Edges.Count).Where(i => !piece.Edges[i].Source.IsFold && !Vertical(piece.Edges[i].Points) && piece.Edges[i].Points.Average(q => q.Y) < top + 5).ToList();
        }

        // ---------------------------------------------------------------- the neck opening

        private void Head(List<EvaluatedPiece> pieces, List<(EvaluatedPiece Piece, int Edge)> shoulders)
        {
            if (shoulders.Count == 0) return;
            if (Body("head") is not { } head)
            {
                Missing(FitPoint.Head, "head");
                return;
            }
            var edges = new HashSet<(EvaluatedPiece Piece, int Edge)>();
            foreach (var (piece, shoulder) in shoulders)
                foreach (var e in Neckline(piece, shoulder, shoulders)) edges.Add((piece, e));
            if (edges.Count == 0)
            {
                Cannot(FitPoint.Head, head, L("the neckline was not found next to the shoulder seam", "przy szwie ramienia nie znaleziono dekoltu"));
                return;
            }
            // a collar, hood or band shows which edges belong to the neckline, and may be shorter than it
            double band = double.MaxValue;
            foreach (var seam in _project.Seams)
            foreach (var (mine, other) in Sides(seam))
            {
                if (!mine.Any(edges.Contains) || other.Count == 0 || other.Any(o => o.Piece.Source.Placement.Region is not ("collar" or "hood" or "neck"))) continue;
                edges.UnionWith(mine);
                band = Math.Min(band, other.Sum(o => o.Piece.Edges[o.Edge].Length * (IsHalf(o.Piece) ? 2 : 1)) * other.Min(o => StretchOf(o.Piece)));
            }
            var neckline = edges.Sum(e => Sewn(e.Piece, e.Edge) * (IsHalf(e.Piece) ? 2 : 1));
            var stretch = edges.Min(e => StretchOf(e.Piece));

            string? unknown = null;
            foreach (var region in new[] { "front", "back" })
            {
                // the centre is open when the panels are cut as a pair and no plain seam joins them
                var group = pieces.Where(p => p.Source.Placement.Region == region).ToList();
                if (group.Count == 0 || group.Any(p => p.Source.Outline.Any(s => s.IsFold) || !p.Source.MirroredPair)) continue;
                var seams = _project.Seams.Where(s => s.IsSelfSeam() && Edges([(s.PieceA, s.EdgeA)]) is [var e] && group.Contains(e.Piece) && Vertical(e.Piece.Edges[e.Edge].Points)).ToList();
                if (seams.Any(s => !ClosingWords.IsMatch(s.Name))) continue;
                var fasteners = group.SelectMany(Fasteners).ToList();
                if (fasteners.Any(a => a.Type == AccessoryTypes.Zipper)) continue; // its length is measured below
                if (seams.Count == 0 && fasteners.Count == 0 && !group.Any(p => p.Source.Outline.Any(s => ClosingWords.IsMatch(s.Label))))
                {
                    unknown = group[0].Source.Name;
                    continue;
                }
                Add(FitPoint.Head, head, neckline, null, FitVerdict.GoesOver,
                    region == "front" ? L("opens all the way down the front", "rozpinany z przodu na całej długości") : L("opens all the way down the back", "rozpinany z tyłu na całej długości"));
                return;
            }
            var slit = Slit(pieces, edges.GroupBy(e => e.Piece).Select(g => (g.Key, g.Select(x => x.Edge).ToList())).ToList());
            if (slit == null && unknown != null && neckline * stretch < head)
                Cannot(FitPoint.Head, head, L($"the centre edge of {unknown} is neither sewn nor fastened", $"środek elementu {unknown} nie jest ani zszyty, ani zapinany"));
            else Opening(FitPoint.Head, head, neckline, stretch, slit, slit == null ? band : double.MaxValue);
        }

        /// <summary>Edges from the inner end of the shoulder to the centre line or the other shoulder.</summary>
        private static List<int> Neckline(EvaluatedPiece piece, int shoulder, List<(EvaluatedPiece Piece, int Edge)> shoulders)
        {
            var whole = !IsHalf(piece);
            var fold = piece.Edges.FirstOrDefault(e => e.Source.IsFold);
            var centre = fold?.Points.Average(q => q.X) ?? (whole ? (piece.SeamLine.Min(q => q.X) + piece.SeamLine.Max(q => q.X)) / 2 : 0);
            var line = piece.Edges[shoulder].Points;
            var forward = Math.Abs(line[^1].X - centre) < Math.Abs(line[0].X - centre);
            var (n, result) = (piece.Edges.Count, new List<int>());
            for (var k = 1; k < n; k++)
            {
                var i = ((shoulder + (forward ? k : -k)) % n + n) % n;
                if (piece.Edges[i].Source.IsFold || shoulders.Contains((piece, i))) break;
                var points = piece.Edges[i].Points;
                if (result.Count > 0 && !whole && Vertical(points)) break; // the front edge below a V
                result.Add(i);
                if (whole ? result.Count > 8 : Math.Abs(points[forward ? ^1 : 0].X - centre) < 0.3 || result.Count >= 2) break;
            }
            return result.Count > 8 ? [] : result;
        }

        /// <summary>The seams at the shoulders: front to back (or yoke), rather across than down, above the side seam.</summary>
        private List<(EvaluatedPiece Piece, int Edge)> Shoulders(List<EvaluatedPiece> torso)
        {
            var result = new List<(EvaluatedPiece, int)>();
            foreach (var seam in _project.Seams)
            {
                var edges = Edges(seam.AllEdges());
                if (edges.Count != 2 || edges.Any(e => !torso.Contains(e.Piece)) || edges[0].Piece.Source.Placement.Region == edges[1].Piece.Source.Placement.Region) continue;
                if (edges.Any(e => Vertical(e.Piece.Edges[e.Edge].Points) || Ring(e.Piece) != null)) continue;
                // in the upper part of both pieces
                if (edges.Any(e => e.Piece.Edges[e.Edge].Points.Average(q => q.Y) > e.Piece.SeamLine.Min(q => q.Y) + 0.5 * e.Piece.Bounds.Height)) continue;
                result.AddRange(edges);
            }
            return result;
        }

        // ---------------------------------------------------------------- openings

        private void Opening(FitPoint point, double over, double girth, double stretch, double? slit, double limit = double.MaxValue)
        {
            var opened = Math.Min(girth * stretch, limit) + 2 * (slit ?? 0);
            var parts = new List<string>();
            if (stretch > 1 || limit < girth) parts.Add(L("stretched", "po rozciągnięciu"));
            if (slit is { } s) parts.Add(string.Create(Culture, $"{L("opening", "otwarcie")} {s:0.#} cm"));
            Add(point, over, girth, opened, opened >= over ? FitVerdict.GoesOver : FitVerdict.TooSmall,
                opened >= over ? string.Join(", ", parts)
                    : string.Join(", ", parts.Append(string.Create(Culture, $"{L("short of", "brakuje")} {over - opened:0.#} cm – {(stretch > 1 ? L("widen it or add an opening", "poszerz lub dodaj rozcięcie") : L("add a zip or a slit", "dodaj zamek lub rozcięcie"))}"))));
        }

        private System.Globalization.CultureInfo Culture => pl ? System.Globalization.CultureInfo.GetCultureInfo("pl-PL") : System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>Length of the longest zip, slit line or button placket that starts at one of the edges.</summary>
        private double? Slit(List<EvaluatedPiece> pieces, List<(EvaluatedPiece Piece, List<int> Edges)> opening)
        {
            double? longest = null;
            void Found(double length) => longest = Math.Max(longest ?? 0, length);
            foreach (var (piece, edges) in opening)
            {
                double Away(Vec2 q) => edges.Count == 0 ? 99 : edges.Min(e => Distance(piece.Edges[e].Points, q));
                foreach (var a in Fasteners(piece).Where(a => a.X2 != null && (a.Type == AccessoryTypes.Zipper || a.Count > 1)))
                {
                    if (At(piece, a.X, a.Y) is not { } from || At(piece, a.X2!, a.Y2 ?? a.Y) is not { } to) continue;
                    if (Away(from) > Away(to)) (from, to) = (to, from);
                    if (Away(from) < 6 && (Vertical([from, to]) || Ring(piece) != null)) Found(Vec2.Distance(from, to));
                }
                var darts = Darts.Find(piece);
                foreach (var line in piece.InternalLines)
                {
                    var (from, to) = (line.Points[0], line.Points[^1]);
                    var (a, b) = (line.Source.From, line.Source.To);
                    if (Away(from) > Away(to)) (from, to) = (to, from);
                    if (Away(from) > 0.1 || !Vertical([from, to]) || darts.Any(d => d.Tip == a || d.Tip == b)) continue;
                    // a line down to the hem is the centre line; a pocket or a pleat has its own place
                    if (to.Y > piece.SeamLine.Max(q => q.Y) - 2 || !SlitWords.IsMatch(line.Source.Label)) continue;
                    Found(Vec2.Distance(from, to));
                }
            }
            return longest;
        }

        private IEnumerable<Accessory> Fasteners(EvaluatedPiece piece) => _project.Accessories.Where(a => a.PieceId == piece.Source.Id
            && a.Type is AccessoryTypes.Button or AccessoryTypes.Zipper or AccessoryTypes.Snap or AccessoryTypes.Clip or AccessoryTypes.Buckle);

        private Vec2? At(EvaluatedPiece piece, string x, string y)
        {
            try
            {
                return new Vec2(ProjectEvaluator.EvaluateFormula(_project, x, piece.Source, ev.Overrides), ProjectEvaluator.EvaluateFormula(_project, y, piece.Source, ev.Overrides));
            }
            catch (Expressions.ExpressionException)
            {
                return null; // listed by the pattern check
            }
        }

        // ---------------------------------------------------------------- girths

        private void Girth(FitPoint point, string measurement, (Walk Front, Walk Back) side, List<EvaluatedPiece> pieces, double depth, bool lower)
        {
            if (Body(measurement) is not { } body)
            {
                Missing(point, measurement);
                return;
            }
            depth = Clear(side, depth, pieces);
            double sum = 0, stretch = double.MaxValue;
            foreach (var walk in new[] { side.Front, side.Back })
            {
                if (walk.At(Math.Min(depth, walk.Length - 0.2)) is not { } at || walk.IsCover(at.Piece))
                {
                    Cannot(point, body, L("no side seam joins the front and the back at this height", "na tej wysokości żaden szew boczny nie łączy przodu z tyłem"));
                    return;
                }
                var seen = new HashSet<EvaluatedPiece>();
                if (Across(at.Piece, at.At, depth, pieces, seen, out var problem) is not { } width)
                {
                    Cannot(point, body, problem);
                    return;
                }
                sum += width;
                stretch = Math.Min(stretch, seen.Min(StretchOf));
            }
            Add(point, body, sum, null, Judge(point, sum, body, stretch, lower), Fabric(stretch, sum, body));
        }

        /// <summary>
        /// The depth moved off places where the pieces cannot be cut across: a seam between two panels (the waist seam of a dress, where
        /// the upper one is measured) and the piece behind a pocket (measured just below it).
        /// </summary>
        private double Clear((Walk Front, Walk Back) side, double depth, List<EvaluatedPiece> pieces)
        {
            var walks = new[] { side.Front, side.Back };
            foreach (var at in walks.SelectMany(w => w.Joints()).Order())
            {
                if (depth <= at - 4 || depth >= at + 1.5) continue;
                // the seam may be curved: go up until the cut runs across the whole panel
                double? Width(double d) => walks.All(w => w.At(d) is not null)
                    ? walks.Sum(w => Across(w.At(d)!.Value.Piece, w.At(d)!.Value.At, d, pieces, [], out _) ?? 0) : null;
                var whole = Width(Math.Max(0.1, at - 4)) ?? 0;
                if (depth <= at - 0.2 && Width(depth) >= 0.94 * whole) continue;
                depth = new[] { 0.2, 0.7, 1.2, 2, 3 }.Select(d => Math.Max(0.1, at - d)).FirstOrDefault(d => Width(d) >= 0.94 * whole, Math.Max(0.1, at - 4));
                break;
            }
            var end = walks.Min(w => w.Length) - 0.5;
            bool Behind(double d) => walks.Any(w => w.At(d) is { } q && w.IsCover(q.Piece));
            if (!Behind(depth)) return depth;
            while (depth < end && Behind(depth)) depth += 0.25;
            return Math.Min(end, depth + 0.5);
        }

        private string Fabric(double stretch, double garment, double body) =>
            stretch > 1 && garment < body ? L("the knit stretches on the body", "dzianina rozciąga się na ciele") : "";

        /// <summary>Width of a panel, with the panels sewn to it on the way to the centre, both halves together.</summary>
        private double? Across(EvaluatedPiece piece, Vec2 at, double depth, List<EvaluatedPiece> pieces, HashSet<EvaluatedPiece> seen, out string problem)
        {
            problem = "";
            seen.Add(piece);
            var half = IsHalf(piece);
            // a circle skirt is measured along the ring
            if (Ring(piece) is { } cone && cone.Angle > 0.3) return 2 * cone.Angle * Vec2.Distance(at, cone.Centre);

            var y = at.Y + 1e-4;
            var cuts = new List<(double X, int Edge)>();
            for (var e = 0; e < piece.Edges.Count; e++)
            {
                var pts = piece.Edges[e].Points;
                for (var i = 0; i + 1 < pts.Count; i++)
                    if (pts[i].Y > y != pts[i + 1].Y > y) cuts.Add((pts[i].X + (y - pts[i].Y) / (pts[i + 1].Y - pts[i].Y) * (pts[i + 1].X - pts[i].X), e));
            }
            cuts.Sort((a, b) => a.X.CompareTo(b.X));
            var k = Enumerable.Range(0, cuts.Count / 2).OrderBy(i => Math.Min(Math.Abs(cuts[2 * i].X - at.X), Math.Abs(cuts[2 * i + 1].X - at.X))).FirstOrDefault(-1);
            if (k < 0)
            {
                problem = L($"{piece.Source.Name} cannot be measured there", $"elementu {piece.Source.Name} nie da się tam zmierzyć");
                return null;
            }
            var (left, right) = (cuts[2 * k], cuts[2 * k + 1]);
            var sideIsRight = Math.Abs(right.X - at.X) <= Math.Abs(left.X - at.X);
            var width = right.X - left.X - DartsAt(piece, y, left.X, right.X);
            foreach (var end in half ? [sideIsRight ? left : right] : new[] { left, right })
            {
                if (piece.Edges[end.Edge].Source.IsFold) continue;
                if (!half && Math.Abs(end.X - at.X) < 0.01) continue;
                var joined = false;
                foreach (var seam in _project.Seams)
                {
                    if (seam.IsSelfSeam())
                    {
                        joined |= seam.PieceA == piece.Source.Id && seam.EdgeA == end.Edge;
                        continue;
                    }
                    foreach (var (mine, other) in Sides(seam))
                    {
                        if (!mine.Any(m => m == (piece, end.Edge)) || other.Count == 0) continue;
                        joined = true;
                        // a waist seam that the cut runs into leads to the skirt below, not to the centre
                        if (!Vertical(piece.Edges[end.Edge].Points)) continue;
                        if (other.Any(o => !pieces.Contains(o.Piece) || o.Piece.Source.Placement.Region != piece.Source.Placement.Region)) continue;
                        var (from, to) = (new Walk(mine), new Walk(other));
                        if (from.Nearest(new Vec2(end.X, y)) is { } d && to.At(Math.Min(d, to.Length)) is { } next && !seen.Contains(next.Piece))
                        {
                            if (Across(next.Piece, next.At, depth, pieces, seen, out problem) is not { } more) return null;
                            return (half ? 2 : 1) * width + more;
                        }
                    }
                }
                if (joined || !half) continue;
                var legs = piece.Source.Placement.Region.StartsWith("leg", StringComparison.Ordinal);
                if (legs) continue; // the centre seam above the crotch
                if (!Fasteners(piece).Any() && !ClosingWords.IsMatch(piece.Edges[end.Edge].Source.Label))
                {
                    problem = L($"the centre edge of {piece.Source.Name} is neither sewn nor fastened", $"środek elementu {piece.Source.Name} nie jest ani zszyty, ani zapinany");
                    return null;
                }
                // fronts that overlap are closed centre on centre; the extension for the buttons lies beyond x = 0
                var centre = -piece.Source.Placement.Offset;
                width -= sideIsRight ? Math.Max(0, Math.Min(centre, right.X) - left.X) : Math.Max(0, right.X - Math.Max(centre, left.X));
            }
            return (half ? 2 : 1) * width;
        }

        /// <summary>Fabric taken up by darts between two places of a horizontal line: darts from an edge and double-pointed ones.</summary>
        private static double DartsAt(EvaluatedPiece piece, double y, double left, double right)
        {
            double sum = 0;
            void Add(params Vec2[] shape)
            {
                var xs = new List<double>();
                for (var i = 0; i < shape.Length; i++)
                {
                    var (a, b) = (shape[i], shape[(i + 1) % shape.Length]);
                    if (a.Y > y != b.Y > y) xs.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                if (xs.Count == 2 && xs.Min() > left - 0.1 && xs.Max() < right + 0.1) sum += Math.Abs(xs[0] - xs[1]);
            }
            foreach (var d in Darts.Find(piece))
            {
                Vec2 a = piece.Points[d.LegA], b = piece.Points[d.LegB], tip = piece.Points[d.Tip];
                if (Vertical([(a + b) / 2, tip])) Add(a, b, tip);
            }
            foreach (var c in Darts.Diamonds(piece))
                if (c[0].Y < Math.Min(c[1].Y, c[3].Y) && c[2].Y > Math.Max(c[1].Y, c[3].Y) && c[2].Y - c[0].Y > 3 * Math.Abs(c[1].X - c[3].X)) Add(c);
            return sum;
        }

        /// <summary>
        /// The side seam from its upper end down, seen from the front and from the back. A dress with a waist seam may have one seam
        /// for the bodice and another for the skirt: they are followed one after the other.
        /// </summary>
        private (Walk Front, Walk Back)? SideSeam(List<EvaluatedPiece> pieces)
        {
            var found = new List<(Walk Front, Walk Back)>();
            foreach (var seam in _project.Seams)
            {
                var (a, b) = (Edges(seam.SideA()), Edges(seam.SideB()));
                // pocket pieces continue the side where the corner of the front is cut away
                if (a.Concat(b).Any(e => !pieces.Contains(e.Piece) && !IsHidden(e.Piece)) || a.All(e => !pieces.Contains(e.Piece)) || b.All(e => !pieces.Contains(e.Piece))) continue;
                bool Is(List<(EvaluatedPiece Piece, int Edge)> s, string region) => s.All(e => IsHidden(e.Piece) || e.Piece.Source.Placement.Region.EndsWith(region, StringComparison.Ordinal));
                if (Is(a, "back") && Is(b, "front")) (a, b) = (b, a);
                if (!Is(a, "front") || !Is(b, "back")) continue;
                if (a.Concat(b).Any(e => LegOutline.Of(e.Piece) is { } leg && (leg.Centre.Contains(e.Edge) || leg.Inseam.Contains(e.Edge)))) continue;
                var (front, back) = (new Walk(a, IsHidden), new Walk(b, IsHidden));
                if (front.IsVertical && back.IsVertical) found.Add((front, back));
            }
            if (found.Count == 0) return null;
            var best = found.MinBy(s => s.Front.Top);
            // a skirt is placed at the same height in every size: one sewn to the bodice belongs under it wherever its place is
            bool SewnTo(EvaluatedPiece upper, EvaluatedPiece lower) => upper != lower
                && _project.Seams.Any(s => Sides(s).Any(x => x.Mine.Any(e => e.Piece == upper && !Vertical(upper.Edges[e.Edge].Points)) && x.Other.Any(e => e.Piece == lower)));
            while (found.Where(s => s.Front.Top > best.Front.Top && (s.Front.Top > best.Front.Bottom - 3 && s.Back.Top > best.Back.Bottom - 3
                           || !best.Front.Pieces.Contains(s.Front.First) && SewnTo(best.Front.Last, s.Front.First) && SewnTo(best.Back.Last, s.Back.First)))
                       .OrderBy(s => s.Front.Top).FirstOrDefault() is { Front: not null } next)
                best = (best.Front.Then(next.Front), best.Back.Then(next.Back));
            return best;
        }

        /// <summary>Pieces that are part of a seam without being a panel of the garment: the backing of a pocket.</summary>
        private static bool IsHidden(EvaluatedPiece p) => p.Source.Placement.Hidden || p.Source.Placement.Region is "pocket" or "flat";

        private string NoSides(List<EvaluatedPiece> pieces) =>
            pieces.All(p => p.Source.Placement.Region.EndsWith("front", StringComparison.Ordinal)) || pieces.All(p => p.Source.Placement.Region.EndsWith("back", StringComparison.Ordinal))
                ? L("Cannot tell the girths: the garment does not go all the way round the body.", "Nie da się ocenić obwodów: ubranie nie obejmuje ciała dookoła.")
                : L("Cannot tell the girths: no side seam joins the front and the back.", "Nie da się ocenić obwodów: żaden szew boczny nie łączy przodu z tyłem.");

        // ---------------------------------------------------------------- verdicts

        private static FitVerdict Judge(FitPoint point, double garment, double body, double stretch, bool lower)
        {
            var ease = garment - body;
            if (stretch > 1)
            {
                // worn comfortably, a knit is stretched by less than half of what it can take
                if (garment * (1 + (stretch - 1) * 0.4) < body) return FitVerdict.TooTight;
                return ease < 5 ? FitVerdict.Fitted : ease < 14 ? FitVerdict.Regular : FitVerdict.Loose;
            }
            var (tight, fitted, regular) = point == FitPoint.Waist && lower ? (-0.5, 4.0, 8.0) : point == FitPoint.Hip ? (2, 9, 18) : (2, 10, 20);
            return ease < tight ? FitVerdict.TooTight : ease < fitted ? FitVerdict.Fitted : ease < regular ? FitVerdict.Regular : FitVerdict.Loose;
        }

        private string Name(FitPoint point) => point switch
        {
            FitPoint.Chest => L("Chest", "Klatka piersiowa"),
            FitPoint.Waist => L("Waist", "Talia"),
            FitPoint.Hip => L("Hips", "Biodra"),
            FitPoint.Head => L("Neck opening over the head", "Dekolt – przez głowę"),
            _ => L("Waist opening over the hips", "Otwór w talii – przez biodra"),
        };

        private string Label(FitVerdict v) => v switch
        {
            FitVerdict.TooTight => L("too tight", "za ciasne"),
            FitVerdict.Fitted => L("fitted", "dopasowane"),
            FitVerdict.Regular => L("easy", "swobodne"),
            FitVerdict.Loose => L("loose", "luźne"),
            FitVerdict.Gathered => L("gathered in", "ściągane"),
            FitVerdict.GoesOver => L("goes over", "przejdzie"),
            FitVerdict.TooSmall => L("too small", "za mały"),
            _ => L("cannot tell", "nie da się ocenić"),
        };

        private void Add(FitPoint point, double? body, double? garment, double? opened, FitVerdict verdict, string note) =>
            _rows.Add(new FitRow(point, Name(point), body, garment, opened, verdict, Label(verdict), note));
        private void Cannot(FitPoint point, double? body, string why) => Add(point, body, null, null, FitVerdict.CannotTell, why);
        private void Missing(FitPoint point, string measurement) =>
            Cannot(point, null, L($"add the measurement {measurement}", $"dodaj wymiar {NameLocalizer.Translate(measurement, "pl")}"));

        // ---------------------------------------------------------------- edges

        private List<(EvaluatedPiece Piece, int Edge)> Edges(IEnumerable<(string Piece, int Edge)> edges)
        {
            var result = edges.Select(e => (Piece: ev.Piece(e.Piece)!, e.Edge)).ToList();
            return result.Any(e => e.Piece == null || e.Edge < 0 || e.Edge >= e.Piece.Edges.Count) ? [] : result;
        }

        private IEnumerable<(List<(EvaluatedPiece Piece, int Edge)> Mine, List<(EvaluatedPiece Piece, int Edge)> Other)> Sides(Seam seam)
        {
            var (a, b) = (Edges(seam.SideA()), Edges(seam.SideB()));
            yield return (a, b);
            yield return (b, a);
        }

        private static double Sewn(EvaluatedPiece piece, int edge) => Darts.SewnLength(piece, edge);
        private static int Copies(EvaluatedPiece piece) => IsHalf(piece) || IsHidden(piece) && piece.Source.CutCount > 1 ? 2 : 1;
    }

    /// <summary>A height in the coordinates of a piece as the distance below the neck base; <see cref="Placement.Top"/> is where its upper end sits.</summary>
    private static double Height(EvaluatedPiece piece, double y) => y - piece.SeamLine.Min(q => q.Y) + piece.Source.Placement.Top;

    /// <summary>One side of a seam, walked from its upper end down; the openings of darts are stepped over.</summary>
    private sealed class Walk
    {
        /// <summary>Cover: the piece shows in the opening of a pocket, where the corner of the panel is cut away.</summary>
        public List<(EvaluatedPiece Piece, int Edge, List<Vec2> Line, List<(double From, double To)> Darts, bool Cover)> Parts { get; } = [];

        private Walk(IEnumerable<(EvaluatedPiece, int, List<Vec2>, List<(double, double)>, bool)> parts) => Parts.AddRange(parts);

        /// <param name="isHidden">Pieces that are never a panel of the garment.</param>
        public Walk(List<(EvaluatedPiece Piece, int Edge)> edges, Func<EvaluatedPiece, bool>? isHidden = null)
        {
            var lines = edges.Select(e =>
            {
                var line = e.Piece.Edges[e.Edge].Points;
                var cone = Ring(e.Piece);
                var upsideDown = cone is { } c ? Vec2.Distance(line[0], c.Centre) > Vec2.Distance(line[^1], c.Centre) : line[0].Y > line[^1].Y;
                if (upsideDown) line = Enumerable.Reverse(line).ToList();
                return (e.Piece, e.Edge, Line: line);
            }).ToList();
            var groups = lines.GroupBy(l => l.Piece).Select(g => g.OrderBy(l => l.Line[0].Y).ToList()).ToList();
            // a small piece at the same height as the panel it is sewn on to lies behind its pocket
            bool IsCover(EvaluatedPiece p) => isHidden != null && (isHidden(p) || groups.Any(g => g[0].Piece is var q && q != p && !isHidden(q)
                && Height(q, q.SeamLine.Min(v => v.Y)) < Height(p, p.SeamLine.Min(v => v.Y)) + 3 && p.Area < q.Area / 2 && g[0].Line[0].Y > q.SeamLine.Min(v => v.Y) + 3));
            var covers = groups.Select(g => g[0].Piece).Where(IsCover).ToHashSet();
            var panels = groups.Where(g => !covers.Contains(g[0].Piece)).OrderBy(g => Height(g[0].Piece, g[0].Line[0].Y)).ToList();
            var behind = groups.Where(g => covers.Contains(g[0].Piece));
            // a pocket at the waist comes before the panel, whose own edge starts lower
            var first = panels.Count > 0 && panels[0][0] is var (panel, _, start) && start[0].Y > panel.SeamLine.Min(v => v.Y) + 3;
            groups = first ? [.. behind, .. panels] : [.. panels, .. behind];
            foreach (var (piece, edge, line) in groups.SelectMany(g => g))
            {
                var darts = Evaluation.Darts.Find(piece).Where(d => d.Edge == edge)
                    .Select(d => (A: Position(line, piece.Points[d.LegA]), B: Position(line, piece.Points[d.LegB])))
                    .Select(d => (Math.Min(d.A, d.B), Math.Max(d.A, d.B))).OrderBy(d => d.Item1).ToList();
                Parts.Add((piece, edge, line, darts, covers.Contains(piece)));
            }
        }

        /// <summary>This walk and another one that begins where it ends.</summary>
        public Walk Then(Walk next) => new(Parts.Concat(next.Parts));

        public EvaluatedPiece First => Parts.FirstOrDefault(p => !p.Cover, Parts[0]).Piece;
        public EvaluatedPiece Last => Parts.LastOrDefault(p => !p.Cover, Parts[^1]).Piece;
        public bool IsCover(EvaluatedPiece piece) => Parts.Any(p => p.Piece == piece && p.Cover);
        /// <summary>Heights below the neck base between which the panels are joined.</summary>
        public double Top => Parts.Where(p => p.Piece == First).Min(p => Height(p.Piece, p.Line[0].Y));
        /// <summary>A bust dart in the side is sewn up, so the panel ends higher than it is drawn.</summary>
        public double Bottom => Parts.Where(p => p.Piece == Last).Max(p => Height(p.Piece, p.Line[^1].Y)) - Parts.Where(p => p.Piece == Last).Sum(p => p.Darts.Sum(d => d.To - d.From));

        /// <summary>How far down the seam one panel ends and the next begins.</summary>
        public IEnumerable<double> Joints()
        {
            double at = 0;
            for (var i = 0; i + 1 < Parts.Count; i++)
            {
                at += Polygon.Length(Parts[i].Line, false) - Parts[i].Darts.Sum(d => d.To - d.From);
                if (Parts[i].Piece != Parts[i + 1].Piece && !Parts[i].Cover && !Parts[i + 1].Cover) yield return at;
            }
        }

        public IEnumerable<EvaluatedPiece> Pieces => Parts.Select(p => p.Piece).Distinct();
        public double DartWidth => Parts.Sum(p => p.Darts.Sum(d => d.To - d.From));
        public double Length => Parts.Sum(p => Polygon.Length(p.Line, false)) - DartWidth;
        public bool IsVertical => Parts.All(p => p.Piece.Edges[p.Edge].Source.Kind == SegmentKind.Line && Ring(p.Piece) != null) || Parts.Sum(p => p.Line[^1].Y - p.Line[0].Y) > Parts.Sum(p => Math.Abs(p.Line[^1].X - p.Line[0].X));

        /// <summary>The place <paramref name="depth"/> cm down the sewn seam.</summary>
        public (EvaluatedPiece Piece, Vec2 At)? At(double depth)
        {
            foreach (var (piece, _, line, darts, _) in Parts)
            {
                var sewn = Polygon.Length(line, false) - darts.Sum(d => d.To - d.From);
                if (depth > sewn + 1e-6)
                {
                    depth -= sewn;
                    continue;
                }
                foreach (var (from, to) in darts)
                    if (depth > from) depth += to - from;
                for (var i = 0; i + 1 < line.Count; i++)
                {
                    var step = Vec2.Distance(line[i], line[i + 1]);
                    if (depth <= step || i + 2 == line.Count) return (piece, line[i] + (line[i + 1] - line[i]) * (step < 1e-9 ? 0 : Math.Min(1, depth / step)));
                    depth -= step;
                }
            }
            return null;
        }

        /// <summary>How far down the seam a height (cm below the neck base) is reached, null when the seam ends above it.</summary>
        public double? DepthOf(double height)
        {
            for (var d = 0.0; d <= Length; d += 0.1)
                if (At(d) is { } q && !IsCover(q.Piece) && Height(q.Piece, q.At.Y) >= height) return d;
            return null;
        }

        /// <summary>How far down the seam the place closest to a point is.</summary>
        public double Nearest(Vec2 p)
        {
            var (best, at) = (double.MaxValue, 0.0);
            for (var d = 0.0; d <= Length; d += 0.1)
                if (At(d) is { } q && Vec2.Distance(q.At, p) is var away && away < best) (best, at) = (away, d);
            return at;
        }

        private static double Position(List<Vec2> line, Vec2 p)
        {
            double walked = 0, best = double.MaxValue, at = 0;
            for (var i = 0; i + 1 < line.Count; i++)
            {
                var d = line[i + 1] - line[i];
                var length = Vec2.Distance(line[i], line[i + 1]);
                var t = length < 1e-9 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], d) / (length * length), 0, 1);
                var away = Vec2.Distance(p, line[i] + d * t);
                if (away < best) (best, at) = (away, walked + t * length);
                walked += length;
            }
            return at;
        }
    }

    /// <summary>A panel of a circle skirt; also a slightly flared one, which the 3D preview need not treat as a cone.</summary>
    internal static (Vec2 Centre, double Radius, double Angle)? Ring(EvaluatedPiece piece) =>
        GarmentLayout.ConeOf(piece, piece.Edges.Count == 4 && piece.Edges.Count(e => e.Source.Kind == SegmentKind.Line) == 2 ? 5 : 12);

    private static bool Vertical(IReadOnlyList<Vec2> line) => Math.Abs(line[^1].Y - line[0].Y) > Math.Abs(line[^1].X - line[0].X);

    private static double Distance(List<Vec2> line, Vec2 p)
    {
        var best = double.MaxValue;
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var d = line[i + 1] - line[i];
            var len2 = Vec2.Dot(d, d);
            var t = len2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], d) / len2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, line[i] + d * t));
        }
        return best;
    }

    private static readonly Regex ClosingWords = new("rzep|zapięci|zapina|zamek|guzik|napy|haftk|velcro|fasten|closure|closing|zip|button|snap|hook", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SlitWords = new("rozcięci|rozporek|rozporka|zamek|otwarci|slit|opening|placket|fly|zip|vent", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
