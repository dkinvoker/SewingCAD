using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Places at a distance along an edge, and corners cut off at such places. The distances are formulas.</summary>
public static partial class ProjectEditor
{
    /// <summary>An edge divided at a distance from one of its ends.</summary>
    /// <param name="Point">The place of the division.</param>
    /// <param name="Near">The part between that end and the point, in the direction of the edge.</param>
    /// <param name="Rest">The other part, in the direction of the edge.</param>
    private sealed record EdgeCut(string Point, Segment Near, Segment Rest);

    /// <summary>
    /// Works out where an edge has to be divided, <paramref name="distance"/> cm along it from its start (or its end). The points and
    /// handles are made in <paramref name="target"/>, which may be another piece that repeats a part of the edge and calls its end
    /// <paramref name="cornerName"/>. No outline changes.
    /// </summary>
    private static EdgeCut CutEdge(Piece source, Segment s, Piece target, string distance, bool fromEnd, string prefix = "P", string? cornerName = null)
    {
        string At(string point, char axis) => source == target ? $"{point}.{axis}" : $"{NameInFormulas(source)}.{point}.{axis}";
        static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        var controls = s.Kind switch
        {
            SegmentKind.Quadratic => new List<string> { s.From, s.Control1!, s.To },
            SegmentKind.Cubic => [s.From, s.Control1!, s.Control2 ?? s.Control1!, s.To],
            _ => [s.From, s.To],
        };
        if (fromEnd) controls.Reverse();
        var (corner, far) = (controls[0], controls[^1]);
        var wanted = AddHidden(target, "k", distance, "0") + ".x";
        string Handle(string x, string y)
        {
            var name = NextPointName(target, "h");
            target.Points.Add(new PatternPoint { Name = name, X = x, Y = y, IsConstruction = true });
            return name;
        }

        List<string> near = [], rest = []; // handles from the corner on
        string px, py;
        if (controls.Count == 2)
        {
            var t = AddHidden(target, "k", $"{wanted}/hypot({At(far, 'x')} - {At(corner, 'x')}; {At(far, 'y')} - {At(corner, 'y')})", "0") + ".x";
            string On(char axis) => $"{At(corner, axis)} + ({At(far, axis)} - {At(corner, axis)})*{t}";
            (px, py) = (On('x'), On('y'));
        }
        else
        {
            // the derivative of the curve is a curve through the differences of its control points
            var legs = Enumerable.Range(0, controls.Count - 1).Select(i => AddHidden(target, "k",
                $"{At(controls[i + 1], 'x')} - {At(controls[i], 'x')}", $"{At(controls[i + 1], 'y')} - {At(controls[i], 'y')}")).ToList();
            var degree = legs.Count;
            string Speed(string t)
            {
                string Slope(char axis) => degree == 2
                    ? $"(1 - {t})*{legs[0]}.{axis} + {t}*{legs[1]}.{axis}"
                    : $"(1 - {t})^2*{legs[0]}.{axis} + 2*{t}*(1 - {t})*{legs[1]}.{axis} + {t}^2*{legs[2]}.{axis}";
                return $"{degree}*hypot({Slope('x')}; {Slope('y')})";
            }
            // the parameter at which the curve is as long as wanted: a first guess, corrected three times with the measured length
            var sum = string.Join(" + ", legs.Select(l => $"hypot({l}.x; {l}.y)"));
            var t = AddHidden(target, "k", $"clamp({wanted}/({sum}); 0.001; 0.999)", "0") + ".x";
            for (var i = 0; i < 3; i++)
            {
                var length = $"{t}*(5*{Speed($"({t}*{N(0.5 - Math.Sqrt(0.15))})")} + 8*{Speed($"({t}*0.5)")} + 5*{Speed($"({t}*{N(0.5 + Math.Sqrt(0.15))})")})/18";
                t = AddHidden(target, "k", $"clamp({t} + ({wanted} - {length})/({Speed(t)}); 0.001; 0.999)", "0") + ".x";
            }
            // de Casteljau: every level lies between the points of the one before
            (string X, string Y) Between((string X, string Y) a, (string X, string Y) b) => ($"{a.X} + ({b.X} - {Bracket(a.X)})*{t}", $"{a.Y} + ({b.Y} - {Bracket(a.Y)})*{t}");
            static string Bracket(string f) => f.Contains(' ') ? $"({f})" : f;
            (string X, string Y) Of(string name) => ($"{name}.x", $"{name}.y");
            (string X, string Y) Source(string name) => (At(name, 'x'), At(name, 'y'));
            var level = controls.Select(Source).ToList();
            while (level.Count > 2)
            {
                var next = new List<(string X, string Y)>();
                for (var i = 0; i + 1 < level.Count; i++)
                {
                    var (x, y) = Between(level[i], level[i + 1]);
                    // the outer ones are the handles of the two parts
                    var handle = i == 0 || i + 2 == level.Count;
                    var name = handle ? Handle(x, y) : AddHidden(target, "k", x, y);
                    if (i == 0) near.Add(name);
                    if (i + 2 == level.Count) rest.Insert(0, name);
                    next.Add(Of(name));
                }
                level = next;
            }
            (px, py) = Between(level[0], level[1]);
        }
        var point = NextPointName(target, prefix);
        target.Points.Add(new PatternPoint { Name = point, X = px, Y = py });

        Segment Part(string from, string to, List<string> handles, bool reversed)
        {
            if (reversed) (from, to, handles) = (to, from, Enumerable.Reverse(handles).ToList());
            return new Segment { Kind = s.Kind, From = from, To = to, Control1 = handles.ElementAtOrDefault(0), Control2 = handles.ElementAtOrDefault(1), SeamAllowance = s.SeamAllowance, Label = s.Label };
        }
        return new EdgeCut(point, Part(cornerName ?? corner, point, near, fromEnd), Part(point, far, rest, fromEnd));
    }

    /// <summary>
    /// Cuts a corner off the outline with a straight line: <paramref name="before"/> and <paramref name="after"/> are the distances (cm,
    /// formulas) from the corner along the edges that end and start there. Seams stay on what is left of both edges. Returns the
    /// index of the new edge.
    /// </summary>
    public static int CutCorner(Project p, string pieceIdOrName, string point, string before, string after, string? label = null, string? seamAllowance = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireFormula(before, "distance");
        RequireFormula(after, "distance");
        if (seamAllowance != null) RequireFormula(seamAllowance, "seam allowance");
        RequireEvaluated(p, piece);
        var next = piece.Outline.FirstOrDefault(s => s.From == point) ?? throw new EditException(CoreText.F("'{0}' is not a corner of the outline of {1}", point, piece.Name));
        var n = piece.Outline.Count;
        var last = piece.Outline[(piece.Outline.IndexOf(next) + n - 1) % n];
        if (last.IsFold || next.IsFold) throw new EditException(CoreText.T("The fold edge must stay in one piece"));
        RequireRoom(p, piece, last, before);
        RequireRoom(p, piece, next, after);

        var old = new[] { last.Control1, last.Control2, next.Control1, next.Control2, point }.OfType<string>().Distinct().ToList();
        var (one, two) = (CutEdge(piece, last, piece, before, fromEnd: true), CutEdge(piece, next, piece, after, fromEnd: false));
        RewriteEdgeLength(p, piece, point, prefix => $"{prefix}{two.Point}.len");
        var line = new Segment { From = one.Point, To = two.Point, Label = label ?? "", SeamAllowance = seamAllowance };
        EditOutline(p, piece, () =>
        {
            (last.To, last.Control1, last.Control2) = (one.Point, one.Rest.Control1, one.Rest.Control2);
            (next.From, next.Control1, next.Control2) = (two.Point, two.Rest.Control1, two.Rest.Control2);
            piece.Outline.Insert(piece.Outline.IndexOf(next), line);
            return null;
        });
        foreach (var name in one.Near.Handles().Concat(two.Near.Handles()))
            if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
        piece.Notches.Remove(point);
        foreach (var name in old) HideUnusedPoint(p, piece, name);
        RequireSound(p, piece);
        return piece.Outline.IndexOf(line);
    }

    private static IEnumerable<string> Handles(this Segment s) => new[] { s.Control1, s.Control2 }.OfType<string>();

    /// <summary>A point that only formulas use from now on is hidden; one that nothing uses goes away.</summary>
    private static void HideUnusedPoint(Project p, Piece piece, string name)
    {
        if (piece.Outline.Concat(piece.InternalLines).Any(s => s.From == name || s.To == name || s.Control1 == name || s.Control2 == name) || piece.Notches.Contains(name) || piece.Grainline.Contains(name)) return;
        if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
        else if (piece.FindPoint(name) is { } point) point.IsConstruction = point.IsHidden = true;
    }

    /// <summary>The distance fits on the edge in every size.</summary>
    private static void RequireRoom(Project p, Piece piece, Segment edge, string distance, double left = 0.3)
    {
        foreach (var ev in EverySize(p))
        {
            var length = ev.Piece(piece.Id)?.Edges.FirstOrDefault(e => e.Source == edge)?.Length;
            var wanted = ProjectEvaluator.EvaluateFormula(p, distance, piece, ev.Overrides);
            if (!(wanted > 0)) throw new EditException(CoreText.F("{0} must be greater than zero", distance));
            if (wanted > length - left)
                throw new EditException(CoreText.F("{0:0.#} cm does not fit on the edge {1}–{2} ({3:0.0} cm)", wanted, edge.From, edge.To, length));
        }
    }

    /// <summary>The piece has no errors and does not cross itself in any size.</summary>
    private static void RequireSound(Project p, Piece piece)
    {
        foreach (var ev in EverySize(p))
        {
            var made = ev.Piece(piece.Id)!;
            if (made.Errors.Concat(made.DerivedErrors).FirstOrDefault() is { } problem) throw new EditException(problem.ToString());
            if (PatternCheck.SelfIntersects(made.SeamLine)) throw new EditException(CoreText.F("{0}: the outline crosses itself", piece.Name));
        }
    }
}
