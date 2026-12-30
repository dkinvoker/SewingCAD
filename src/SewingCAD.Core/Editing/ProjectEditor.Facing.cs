using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Facings: a strip of the piece along some of its edges, as a piece of its own.</summary>
public static partial class ProjectEditor
{
    /// <summary>
    /// Makes a facing for neighbouring outline edges (a neckline, an armhole, a waist without a waistband). Its outer edges are those
    /// of the piece, its ends follow the edges next to them, so that facings meet at the seams like the pieces do; where the outline
    /// goes on almost straight, the end is cut square instead. Every point is a formula of the piece, so the facing follows later changes and all sizes.
    /// </summary>
    /// <param name="width">Finished width, a formula in cm.</param>
    public static Piece FacingFromEdges(Project p, string pieceIdOrName, IReadOnlyCollection<int> edges, string width, string? name = null)
    {
        var src = GetPiece(p, pieceIdOrName);
        foreach (var e in edges) RequireEdge(src, e);
        RequireFormula(width, "width");
        var run = NeighbouringEdges(src, edges);
        if (run.Any(s => s.IsFold)) throw new EditException(CoreText.T("A facing cannot be made along the fold"));
        var ev = RequireEvaluated(p, src);
        var n = src.Outline.Count;
        var before = src.Outline[(src.Outline.IndexOf(run[0]) - 1 + n) % n];
        var after = src.Outline[(src.Outline.IndexOf(run[^1]) + 1) % n];

        // the ends lie on the edges next to the run, which must be long enough
        var cm = ProjectEvaluator.EvaluateFormula(p, width, src);
        if (cm <= 0) throw new EditException(CoreText.F("{0} must be greater than zero", "width"));
        bool SquareEnd(Segment next, Segment faced, bool atEnd) => !next.IsFold && EverySize(p).Any(size =>
        {
            if (size.Piece(src.Id) is not { IsValid: true } piece) return false;
            var side = EndDirection(piece.Edges.First(e => e.Source == next).Points, !atEnd);
            // away from the corner along the faced edge, back over the strip
            var back = EndDirection(piece.Edges.First(e => e.Source == faced).Points, atEnd);
            var along = atEnd ? back * -1 : back;
            var into = Vec2.Dot(side, along.Perp * Orientation(piece.SeamLine));
            // less than 40° off the straight continuation, or outwards
            return into < Math.Sin(40 * Math.PI / 180) && Vec2.Dot(side, back) < 0.3;
        });
        var (squareStart, squareEnd) = (SquareEnd(before, run[0], false), SquareEnd(after, run[^1], true));
        foreach (var (next, square) in new[] { (before, squareStart), (after, squareEnd) })
        {
            if (square) continue;
            var line = ev.Edges.First(e => e.Source == next);
            // seen from the corner: how far along the next edge the strip ends
            if (line.Length < cm) throw new EditException(CoreText.F("The facing is wider than the edge next to it ({0:0.0} cm). Make it narrower", line.Length));
        }

        var facing = AddPiece(p, name ?? CoreText.F("{0} facing", src.Name), src.MaterialId.Length > 0 ? src.MaterialId : null);
        var inward = Orientation(ev.SeamLine) > 0;
        var w = AddHidden(facing, "k", $"({width})", "0");
        string At(string? point, char axis) => $"{src.Id}.{point}.{axis}";

        // the outer edges, under the names they have in the piece
        void Copy(string? point, bool construction)
        {
            if (point != null && facing.FindPoint(point) == null) SetPoint(p, facing.Id, point, At(point, 'x'), At(point, 'y'), construction);
        }
        foreach (var s in run)
        {
            Copy(s.From, false);
            Copy(s.To, false);
            Copy(s.Control1, true);
            Copy(s.Control2, true);
        }

        // unit vector along an edge at its start or end, as a hidden point
        string Along(Segment s, bool end, bool reverse = false)
        {
            var (a, b) = end ? (s.Control2 ?? s.Control1 ?? s.From, s.To) : (s.From, s.Control1 ?? s.To);
            if (reverse) (a, b) = (b, a);
            string D(char axis) => $"({At(b, axis)} - {At(a, axis)})";
            return AddHidden(facing, "k", $"{D('x')}/hypot({D('x')}; {D('y')})", $"{D('y')}/hypot({D('x')}; {D('y')})");
        }
        // the inner side of a direction
        (string X, string Y) Inner(string unit) => inward ? ($"-{unit}.y", $"{unit}.x") : ($"{unit}.y", $"-{unit}.x");

        // the edge as a cubic curve; a quadratic one gets the handles that draw the same curve
        (string C1, string C2) Handles(Segment s)
        {
            string Third(string corner) => AddHidden(facing, "k", $"{corner}.x + ({s.Control1}.x - {corner}.x)*2/3", $"{corner}.y + ({s.Control1}.y - {corner}.y)*2/3");
            return s.Kind == SegmentKind.Quadratic ? (Third(s.From), Third(s.To)) : (s.Control1!, s.Control2 ?? s.Control1!);
        }
        // the point of an edge at a distance from its start or end, and the direction there
        (string Point, string Unit) Further(Segment s, bool end, string unit, string distance)
        {
            var (corner, far) = end ? (s.To, s.From) : (s.From, s.To);
            if (s.Kind == SegmentKind.Line) return (corner, unit);
            var (c1, c2) = Handles(s);
            if (end) (c1, c2) = (c2, c1);
            string Slope(string t, char axis) => $"((1 - {t})^2*({c1}.{axis} - {corner}.{axis}) + 2*{t}*(1 - {t})*({c2}.{axis} - {c1}.{axis}) + {t}^2*({far}.{axis} - {c2}.{axis}))";
            var middle = AddHidden(facing, "k", $"min({distance}.x/hypot({c1}.x - {corner}.x; {c1}.y - {corner}.y)/6; 0.3)", "0") + ".x";
            var t = AddHidden(facing, "k", $"min({distance}.x/hypot({Slope(middle, 'x')}; {Slope(middle, 'y')})/3; 0.5)", "0") + ".x";
            string On(char axis) => $"(1 - {t})^3*{corner}.{axis} + 3*(1 - {t})^2*{t}*{c1}.{axis} + 3*(1 - {t})*{t}^2*{c2}.{axis} + {t}^3*{far}.{axis}";
            string Turn(char axis) => $"{(end ? "-" : "")}{Slope(t, axis)}/hypot({Slope(t, 'x')}; {Slope(t, 'y')})";
            return (AddHidden(facing, "k", On('x'), On('y')), AddHidden(facing, "k", Turn('x'), Turn('y')));
        }

        var starts = run.Select(s => Along(s, end: false)).ToList();
        var ends = run.Select(s => Along(s, end: true)).ToList();
        var inner = new List<string>();
        for (var i = 0; i <= run.Count; i++)
        {
            var corner = i < run.Count ? run[i].From : run[^1].To;
            string x, y;
            if (i == 0 || i == run.Count)
            {
                // along the next edge until the strip is as wide as asked, square to the faced edge
                var side = i == 0 ? Along(before, end: true, reverse: true) : Along(after, end: false);
                var normal = Inner(i == 0 ? starts[0] : ends[^1]);
                if (i == 0 ? squareStart : squareEnd)
                {
                    var end = NextPointName(facing, "F");
                    SetPoint(p, facing.Id, end, $"{corner}.x + {w}.x*{Paren(normal.X)}", $"{corner}.y + {w}.x*{Paren(normal.Y)}");
                    inner.Add(end);
                    continue;
                }
                var across = $"max({side}.x*{Paren(normal.X)} + {side}.y*{Paren(normal.Y)}; 0.3)";
                (x, y) = ($"{corner}.x + {side}.x*{w}.x/{across}", $"{corner}.y + {side}.y*{w}.x/{across}");
            }
            else
            {
                // a corner between two faced edges: where both strips meet. Curved edges bend away from the corner, so each strip is
                // taken where it meets the other one, about as far along the edge as the strip is wide at a square corner
                var (one, two) = (ends[i - 1], starts[i]);
                var lost = AddHidden(facing, "k", $"{w}.x*max({(inward ? "" : "-")}({one}.x*{two}.y - {one}.y*{two}.x); 0)/max(1 + {one}.x*{two}.x + {one}.y*{two}.y; 0.3)", "0");
                var (pa, ua) = Further(run[i - 1], end: true, one, lost);
                var (pb, ub) = Further(run[i], end: false, two, lost);
                var (a, b) = (Inner(ua), Inner(ub));
                string Off(string at, (string X, string Y) normal) => $"{w}.x + ({at}.x - {corner}.x)*{Paren(normal.X)} + ({at}.y - {corner}.y)*{Paren(normal.Y)}";
                var off = AddHidden(facing, "k", Off(pa, a), Off(pb, b));
                var cos = $"({ua}.x*{ub}.x + {ua}.y*{ub}.y)";
                var extra = $"{cos}*({off}.x - {off}.y)/max(1 - {cos}^2; 0.05)";
                var share = AddHidden(facing, "k", $"{off}.x/max(1 + {cos}; 0.3) + {extra}", $"{off}.y/max(1 + {cos}; 0.3) - {extra}");
                (x, y) = ($"{corner}.x + {share}.x*{Paren(a.X)} + {share}.y*{Paren(b.X)}", $"{corner}.y + {share}.x*{Paren(a.Y)} + {share}.y*{Paren(b.Y)}");
            }
            var point = NextPointName(facing, "F");
            SetPoint(p, facing.Id, point, x, y);
            inner.Add(point);
        }

        // out along the faced edges, then back along the inside
        var outline = new List<Segment>();
        foreach (var s in run)
            outline.Add(new Segment { From = s.From, To = s.To, Kind = s.Kind, Control1 = s.Control1, Control2 = s.Control2, SeamAllowance = s.SeamAllowance ?? src.SeamAllowance, Label = s.Label });
        outline.Add(EndOf(squareEnd ? null : after, run[^1].To, inner[^1]));
        for (var i = run.Count - 1; i >= 0; i--)
        {
            var s = run[i];
            var back = new Segment { From = inner[i + 1], To = inner[i], Kind = s.Kind, SeamAllowance = "0.5", Label = CoreText.T("free edge") };
            if (s.Kind != SegmentKind.Line)
            {
                // the strip of the whole edge first: its handles keep their directions, their length grows by the mean of what the
                // edge and its bend at that end ask for, which stays within a few millimetres on necklines and armholes
                var (n0, n1) = (Inner(starts[i]), Inner(ends[i]));
                var q0 = i == 0 ? inner[0] : AddHidden(facing, "k", $"{s.From}.x + {w}.x*{Paren(n0.X)}", $"{s.From}.y + {w}.x*{Paren(n0.Y)}");
                var q3 = i == run.Count - 1 ? inner[^1] : AddHidden(facing, "k", $"{s.To}.x + {w}.x*{Paren(n1.X)}", $"{s.To}.y + {w}.x*{Paren(n1.Y)}");
                string D(string from, string to, char axis) => $"({to}.{axis} - {from}.{axis})";
                string Length(string from, string to) => $"hypot({D(from, to, 'x')}; {D(from, to, 'y')})";
                var scale = AddHidden(facing, "k", $"{Length(q0, q3)}/{Length(s.From, s.To)}", "0");
                var (c1, c2) = Handles(s);
                string Handle(string corner, string control, string next, (string X, string Y) normal, string at)
                {
                    var bend = $"2/3*({D(control, next, 'x')}*{Paren(normal.X)} + {D(control, next, 'y')}*{Paren(normal.Y)})/({D(corner, control, 'x')}^2 + {D(corner, control, 'y')}^2)";
                    var grow = AddHidden(facing, "k", $"({scale}.x + max(1 - {w}.x*{bend}; 0.1))/2", "0");
                    return AddHidden(facing, "k", $"{at}.x + {D(corner, control, 'x')}*{grow}.x", $"{at}.y + {D(corner, control, 'y')}*{grow}.x");
                }
                var (q1, q2) = (Handle(s.From, c1, c2, n0, q0), Handle(s.To, c2, c1, n1, q3));

                // then the part of it between the corners, where the strips of neighbouring edges cut each other short
                string Slope(string t, char axis) => $"((1 - {t})^2*{D(q0, q1, axis)} + 2*{t}*(1 - {t})*{D(q1, q2, axis)} + {t}^2*{D(q2, q3, axis)})";
                string Cut(string at, string corner, string unit, string sign)
                {
                    var lost = AddHidden(facing, "k", $"{sign}({D(at, corner, 'x')}*{unit}.x + {D(at, corner, 'y')}*{unit}.y)/3", "0");
                    var middle = AddHidden(facing, "k", sign == "" ? $"min({lost}.x/{Length(q0, q1)}/2; 0.3)" : $"1 - min({lost}.x/{Length(q2, q3)}/2; 0.3)", "0");
                    return AddHidden(facing, "k", $"min({lost}.x/hypot({Slope($"{middle}.x", 'x')}; {Slope($"{middle}.x", 'y')}); 0.48)", "0");
                }
                var t0 = i == 0 ? "0" : $"{Cut(q0, inner[i], starts[i], "")}.x";
                var t1 = i == run.Count - 1 ? "1" : $"(1 - {Cut(q3, inner[i + 1], ends[i], "-")}.x)";
                string Inside(string at, string t, string sign)
                {
                    var h = NextPointName(facing, "f");
                    SetPoint(p, facing.Id, h, $"{at}.x {sign} ({t1} - {t0})*{Slope(t, 'x')}", $"{at}.y {sign} ({t1} - {t0})*{Slope(t, 'y')}", construction: true);
                    return h;
                }
                back.Kind = SegmentKind.Cubic;
                (back.Control1, back.Control2) = (Inside(inner[i + 1], t1, "-"), Inside(inner[i], t0, "+"));
            }
            outline.Add(back);
        }
        outline.Add(EndOf(squareStart ? null : before, inner[0], run[0].From));
        facing.Outline = outline;

        Segment EndOf(Segment? next, string from, string to) =>
            next == null ? new() { From = from, To = to, SeamAllowance = "0.5", Label = CoreText.T("free edge") } : new() { From = from, To = to, IsFold = next.IsFold, SeamAllowance = next.IsFold ? null : next.SeamAllowance ?? src.SeamAllowance, Label = next.Label };

        facing.SeamAllowance = "1";
        facing.CutOnFold = outline.Any(s => s.IsFold);
        // a yoke cut twice still needs one facing; a pair needs both, and so does an edge that a piece on the fold has left and right
        facing.MirroredPair = src.MirroredPair || !facing.CutOnFold && (src.CutOnFold || src.Outline.Any(s => s.IsFold));
        facing.CutCount = facing.MirroredPair ? 2 : 1;
        facing.Placement.Region = "flat";
        facing.Notes = CoreText.F("Sew to {0} right sides together, turn and press. Interface the whole piece.", src.Name);
        if (Darts.Find(ev).Any(d => run.Contains(ev.Edges[d.Edge].Source)))
            facing.Notes += " " + CoreText.T("Fold the dart closed on the paper before cutting the facing.");
        if (src.Grainline.Count == 2)
        {
            // the grain of the piece, in the middle of the strip
            string D(char axis) => $"({At(src.Grainline[1], axis)} - {At(src.Grainline[0], axis)})";
            var grain = AddHidden(facing, "k", $"{D('x')}/hypot({D('x')}; {D('y')})", $"{D('y')}/hypot({D('x')}; {D('y')})");
            var (corner, inside) = (run[0].From, inner[0]);
            if (!before.IsFold && after.IsFold) (corner, inside) = (run[^1].To, inner[^1]);
            var step = before.IsFold || after.IsFold ? "1" : "0"; // beside the fold, not on it
            string Middle(char axis) => $"({corner}.{axis} + {inside}.{axis})/2";
            var towards = before.IsFold ? starts[0] : ends[^1];
            var sign = before.IsFold ? "+" : "-";
            if (step == "0") (towards, sign, corner, inside) = (starts[0], "+", run[0].From, inner[0]);
            SetPoint(p, facing.Id, "G1", $"{Middle('x')} {sign} {towards}.x*1.5 - {grain}.x*{w}.x*0.35", $"{Middle('y')} {sign} {towards}.y*1.5 - {grain}.y*{w}.x*0.35", construction: true);
            SetPoint(p, facing.Id, "G2", $"{Middle('x')} {sign} {towards}.x*1.5 + {grain}.x*{w}.x*0.35", $"{Middle('y')} {sign} {towards}.y*1.5 + {grain}.y*{w}.x*0.35", construction: true);
            facing.Grainline = ["G1", "G2"];
        }

        var made = ProjectEvaluator.Evaluate(p).Piece(facing.Id)!;
        if (made.Errors.Concat(made.DerivedErrors).FirstOrDefault() is { } problem) throw new EditException(problem.ToString());
        if (PatternCheck.SelfIntersects(made.SeamLine)) throw new EditException(CoreText.T("The facing would cross itself. Make it narrower"));
        facing.LayoutX = p.Pieces.Where(x => x != facing).Max(x => x.LayoutX) + 70;
        facing.LayoutY = src.LayoutY;
        return facing;
    }

    /// <summary>The project in the shown measurements and in every size.</summary>
    private static List<EvaluatedProject> EverySize(Project p) => [ProjectEvaluator.Evaluate(p), .. p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x))];

    /// <summary>Direction in which a line leaves one of its ends.</summary>
    private static Vec2 EndDirection(List<Vec2> line, bool fromEnd) => fromEnd ? (line[^2] - line[^1]).Normalized : (line[1] - line[0]).Normalized;

    private static string Paren(string formula) => formula.StartsWith('-') ? $"({formula})" : formula;

    /// <summary>The chosen edges in outline order; they must follow each other and leave at least two others.</summary>
    private static List<Segment> NeighbouringEdges(Piece piece, IReadOnlyCollection<int> edges)
    {
        var chosen = edges.Distinct().ToList();
        var n = piece.Outline.Count;
        if (chosen.Count == 0) throw new EditException(CoreText.T("Choose edges that lie next to each other"));
        if (chosen.Count > n - 2) throw new EditException(CoreText.T("Choose some of the edges, not the whole outline"));
        var firsts = chosen.Where(e => !chosen.Contains((e - 1 + n) % n)).ToList();
        if (firsts.Count != 1) throw new EditException(CoreText.T("Choose edges that lie next to each other"));
        return Enumerable.Range(0, chosen.Count).Select(k => piece.Outline[(firsts[0] + k) % n]).ToList();
    }
}
