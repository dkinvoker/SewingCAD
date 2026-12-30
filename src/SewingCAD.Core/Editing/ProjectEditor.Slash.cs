using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>A place on the outline of a piece: edge number and curve parameter (0 = its start, 1 = its end).</summary>
public readonly record struct OutlineSpot(int Edge, double T);

/// <summary>
/// Pattern manipulation: adding and transferring darts, slashing a piece and spreading it. Part of the outline is turned or
/// shifted with formulas over the original points, which stay as hidden points, so the result still follows the sizes.
/// </summary>
public static partial class ProjectEditor
{
    // ---------------------------------------------------------------- darts

    /// <summary>Draws a dart whose opening is centred on an outline edge. Returns the name of its tip.</summary>
    public static string AddDart(Project p, string pieceIdOrName, OutlineSpot at, string width, string depth)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, at.Edge);
        RequireFormula(width, "width");
        RequireFormula(depth, "depth");
        var s = piece.Outline[at.Edge];
        if (s.IsFold) throw new EditException(CoreText.T("A dart cannot open on the fold"));
        var t = Math.Clamp(at.T, 0.02, 0.98);
        var ring = RequireEvaluated(p, piece).SeamLine;

        // centre of the opening and the direction of the edge there
        string N(double v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        string Sum(string axis, params (double K, string Point)[] terms) => string.Join(" + ", terms.Select(x => $"({N(x.K)})*{x.Point}.{axis}"));
        var u = 1 - t;
        (double, string)[] place = s.Kind switch
        {
            SegmentKind.Quadratic => [(u * u, s.From), (2 * u * t, s.Control1!), (t * t, s.To)],
            SegmentKind.Cubic => [(u * u * u, s.From), (3 * u * u * t, s.Control1!), (3 * u * t * t, s.Control2!), (t * t * t, s.To)],
            _ => [(u, s.From), (t, s.To)],
        };
        (double, string)[] slope = s.Kind switch
        {
            SegmentKind.Quadratic => [(-u, s.From), (u - t, s.Control1!), (t, s.To)],
            SegmentKind.Cubic => [(-u * u, s.From), (u * u - 2 * u * t, s.Control1!), (2 * u * t - t * t, s.Control2!), (t * t, s.To)],
            _ => [(-1, s.From), (1, s.To)],
        };
        var centre = AddHidden(piece, "c", Sum("x", place), Sum("y", place));
        var dir = AddHidden(piece, "k", Sum("x", slope), Sum("y", slope));
        var unit = AddHidden(piece, "k", $"{dir}.x/hypot({dir}.x; {dir}.y)", $"{dir}.y/hypot({dir}.x; {dir}.y)");
        // the inside lies on one side of every edge, given by the direction the outline runs in
        var inward = Orientation(ring);
        var a = NextPointName(piece, "D");
        SetPoint(p, piece.Id, a, $"{centre}.x - {unit}.x*({width})/2", $"{centre}.y - {unit}.y*({width})/2");
        var tip = NextPointName(piece, "D");
        SetPoint(p, piece.Id, tip, $"{centre}.x {(inward > 0 ? "-" : "+")} {unit}.y*({depth})", $"{centre}.y {(inward > 0 ? "+" : "-")} {unit}.x*({depth})");
        var b = NextPointName(piece, "D");
        SetPoint(p, piece.Id, b, $"{centre}.x + {unit}.x*({width})/2", $"{centre}.y + {unit}.y*({width})/2");
        AddSegment(p, piece.Id, a, tip, isInternal: true, label: CoreText.T("dart"));
        AddSegment(p, piece.Id, tip, b, isInternal: true, label: CoreText.T("dart"));
        if (Darts.Find(RequireEvaluated(p, piece)).All(d => d.Tip != tip))
            throw new EditException(CoreText.T("The dart must be longer than it is wide and fit on the edge"));
        return tip;
    }

    /// <summary>Removes the lines of a dart and the points only they used. The outline stays as it is.</summary>
    public static void RemoveDart(Project p, string pieceIdOrName, string tip)
    {
        var piece = GetPiece(p, pieceIdOrName);
        var dart = Darts.Find(ProjectEvaluator.Evaluate(p).Piece(piece.Id)!).FirstOrDefault(d => d.Tip == tip)
                   ?? throw new EditException(CoreText.F("There is no dart with its tip at '{0}' in {1}", tip, piece.Name));
        piece.InternalLines.RemoveAll(l => (l.From == tip || l.To == tip) && (l.From == dart.LegA || l.To == dart.LegA || l.From == dart.LegB || l.To == dart.LegB));
        piece.Notches.RemoveAll(n => n == dart.LegA || n == dart.LegB);
        foreach (var n in new[] { dart.LegA, dart.LegB, dart.Tip })
            if (!IsPointReferenced(p, piece, n)) piece.Points.RemoveAll(x => x.Name == n);
    }

    /// <summary>
    /// Closes a dart and opens it at another place of the outline (the piece is cut from there to the dart tip and the part
    /// between is turned). The shape in fabric stays the same. The dart is identified by its tip point.
    /// </summary>
    public static void TransferDart(Project p, string pieceIdOrName, string tip, OutlineSpot to)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, to.Edge);
        var ev = RequireEvaluated(p, piece);
        var dart = Darts.Find(ev).FirstOrDefault(d => d.Tip == tip) ?? throw new EditException(CoreText.F("There is no dart with its tip at '{0}' in {1}", tip, piece.Name));

        var edge = piece.Outline[dart.Edge];
        var target = piece.Outline[to.Edge];
        double tA = Locate(ev.Edges[dart.Edge].Points, ev.Points[dart.LegA]), tB = Locate(ev.Edges[dart.Edge].Points, ev.Points[dart.LegB]);
        var (legA, legB) = tA <= tB ? (dart.LegA, dart.LegB) : (dart.LegB, dart.LegA);
        (tA, tB) = (Math.Min(tA, tB), Math.Max(tA, tB));
        var t = to.T;

        // make the opening an edge of its own: ... → legA, legA → legB (mouth), legB → ...
        var mouth = edge;
        Segment? after = null;
        if (mouth.To != legB)
        {
            after = SplitAt(p, piece, mouth, tB, legB);
            if (target == edge && t > tB) (target, t) = (after, (t - tB) / (1 - tB));
            else if (target == edge) t /= tB;
            tA /= tB;
        }
        if (mouth.From != legA)
        {
            var before = mouth;
            mouth = SplitAt(p, piece, before, tA, legA);
            if (target == edge && t > tA) target = mouth;
            else if (target == edge) t /= tA;
        }
        if (target == mouth) throw new EditException(CoreText.T("Choose a place outside the dart"));

        var q = VertexAt(p, piece, new OutlineSpot(piece.Outline.IndexOf(target), t), out var split);
        if (q == legA || q == legB) throw new EditException(CoreText.T("Choose a place outside the dart"));
        var forward = Run(piece, legB, q);   // turned so that legB lands on legA
        var backward = Run(piece, q, legA);  // turned so that legA lands on legB
        var useForward = ChooseMoving(p, piece, forward, backward);

        var (from, onto) = useForward ? (legB, legA) : (legA, legB);
        var angle = AddHidden(piece, "k",
            $"atan2({onto}.y - {tip}.y; {onto}.x - {tip}.x) - atan2({from}.y - {tip}.y; {from}.x - {tip}.x)", "0");
        piece.InternalLines.RemoveAll(l => (l.From == tip || l.To == tip) && (l.From == legA || l.To == legA || l.From == legB || l.To == legB));
        var notched = piece.Notches.RemoveAll(n => n == legA || n == legB) > 0;

        var opened = MoveRun(p, piece, new Move
        {
            Edges = useForward ? forward : backward,
            Start = useForward ? legB : q, End = useForward ? q : legA,
            WeldStart = useForward ? legA : null, WeldEnd = useForward ? null : legB,
            Closing = tip, Removed = mouth, OwnsGap = split, GapLabel = CoreText.T("dart"),
            Formula = Turn(tip, $"{angle}.x"),
        });
        piece.FindPoint(from)!.IsHidden = true;
        var moved = useForward ? opened.End! : opened.Start!;
        AddSegment(p, piece.Id, q, tip, isInternal: true, label: CoreText.T("dart"));
        AddSegment(p, piece.Id, tip, moved, isInternal: true, label: CoreText.T("dart"));
        if (notched) piece.Notches.AddRange([q, moved]);
    }

    // ---------------------------------------------------------------- slash and spread

    /// <summary>
    /// Cuts the piece from one place of the outline to another and spreads it. The cut opens at <paramref name="open"/> by
    /// <paramref name="amount"/> cm; at <paramref name="hinge"/> it stays closed (a fan: flare, puff) or, with
    /// <paramref name="parallel"/>, opens as much (pleats, gathers). A negative amount overlaps the parts. The amount becomes a
    /// variable of the project, so it can be changed later. Returns the name of that variable.
    /// </summary>
    public static string SlashAndSpread(Project p, string pieceIdOrName, OutlineSpot open, OutlineSpot hinge, string amount, bool parallel = false)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, open.Edge);
        RequireEdge(piece, hinge.Edge);
        RequireFormula(amount, "amount");
        RequireEvaluated(p, piece);
        if (open.Edge == hinge.Edge) throw new EditException(CoreText.T("The cut must end on another edge"));
        var hingeEdge = piece.Outline[hinge.Edge];
        var s = VertexAt(p, piece, open, out var splitOpen);
        var e = VertexAt(p, piece, new OutlineSpot(piece.Outline.IndexOf(hingeEdge), hinge.T), out var splitHinge);
        if (s == e) throw new EditException(CoreText.T("The cut must end on another edge"));

        var variable = CoreText.Language == "pl" ? "rozcięcie" : "spread";
        for (var i = 1; ; i++)
        {
            var name = variable + i;
            if (p.Variables.Any(v => v.Name == name) || p.Measurements.Any(m => m.Name == name)) continue;
            variable = name;
            break;
        }
        p.Variables.Add(new Variable { Name = variable, Formula = amount, Description = CoreText.F("{0}: how far the cut {1}–{2} opens", piece.Name, s, e) });

        var forward = Run(piece, s, e);
        var useForward = ChooseMoving(p, piece, forward, Run(piece, e, s));
        // the moving part lies on a known side of the cut, given by the direction the outline runs in
        var side = Orientation(RequireEvaluated(p, piece).SeamLine) * (useForward ? 1 : -1);
        var length = $"hypot({e}.x - {s}.x; {e}.y - {s}.y)";
        Func<string, string, (string, string)> formula;
        if (parallel)
        {
            var shift = AddHidden(piece, "k", $"{(side > 0 ? "" : "-")}({e}.y - {s}.y)/{length}*{variable}", $"{(side > 0 ? "-" : "")}({e}.x - {s}.x)/{length}*{variable}");
            formula = (x, y) => ($"{x} + {shift}.x", $"{y} + {shift}.y");
        }
        else
        {
            var angle = AddHidden(piece, "k", $"{(side > 0 ? "" : "-")}2*asin({variable}/2/{length})", "0");
            formula = Turn(e, $"{angle}.x");
        }
        MoveRun(p, piece, new Move
        {
            Edges = useForward ? forward : Run(piece, e, s),
            Start = useForward ? s : e, End = useForward ? e : s,
            Fixed = parallel ? null : e, OwnsGap = splitOpen, OwnsOtherGap = splitHinge, Opening = s,
            Formula = formula,
        });
        return variable;
    }

    // ---------------------------------------------------------------- moving a part of the outline

    private sealed class Move
    {
        /// <summary>Consecutive edges from <see cref="Start"/> to <see cref="End"/>, going forward.</summary>
        public required List<Segment> Edges { get; init; }
        public required string Start { get; init; }
        public required string End { get; init; }
        /// <summary>End of the run that does not move (the hinge).</summary>
        public string? Fixed { get; init; }
        /// <summary>Points on which the first / last vertex lands (a closing dart).</summary>
        public string? WeldStart { get; init; }
        public string? WeldEnd { get; init; }
        /// <summary>Inner corner of the moving part (dart tip).</summary>
        public string? Closing { get; init; }
        /// <summary>Edge that disappears (the opening of a closing dart).</summary>
        public Segment? Removed { get; init; }
        /// <summary>The gap lies in the middle of what used to be one edge, so seams of that edge include it.</summary>
        public bool OwnsGap { get; init; }
        public bool OwnsOtherGap { get; init; }
        public string? Opening { get; init; }
        public string GapLabel { get; init; } = "";
        /// <summary>Formulas of the moved place from the formulas of the original one.</summary>
        public required Func<string, string, (string X, string Y)> Formula { get; init; }
    }

    private static Func<string, string, (string, string)> Turn(string centre, string angle) => (x, y) =>
        ($"{centre}.x + ({x} - {centre}.x)*cos({angle}) - ({y} - {centre}.y)*sin({angle})",
         $"{centre}.y + ({x} - {centre}.x)*sin({angle}) + ({y} - {centre}.y)*cos({angle})");

    /// <summary>Moves a run of edges with everything drawn on that part of the piece, and bridges the gaps that open.
    /// Returns the new points at the start and end of the run (null = that end did not move away).</summary>
    private static (string? Start, string? End) MoveRun(Project p, Piece piece, Move move)
    {
        var ev = RequireEvaluated(p, piece);
        var run = move.Edges;
        var lengths = RememberEdgeLengths(p, piece);

        // ---- what moves
        List<Vec2> Line(IEnumerable<Segment> edges) => edges.SelectMany(s => ev.Edges.First(e => e.Source == s).Points).ToList();
        var movingLine = Line(run);
        var fixedLine = Line(piece.Outline.Where(s => !run.Contains(s) && s != move.Removed));
        var area = movingLine.ToList();
        if (move.Closing != null) area.Add(ev.Points[move.Closing]);
        bool OnMovingPart(Vec2 v)
        {
            double toMoving = DistanceTo(movingLine, v), toFixed = DistanceTo(fixedLine, v);
            return Math.Min(toMoving, toFixed) < 0.8 ? toMoving < toFixed : Polygon.Contains(area, v);
        }

        var stays = new HashSet<string?> { move.Start, move.End, move.Closing, move.WeldStart, move.WeldEnd };
        var moving = run.SelectMany(s => new[] { s.From, s.To, s.Control1, s.Control2 }).OfType<string>().Where(n => !stays.Contains(n)).ToHashSet();
        var drawn = piece.InternalLines.SelectMany(s => new[] { s.From, s.To, s.Control1, s.Control2 }).Concat(piece.Notches).OfType<string>();
        foreach (var n in drawn)
            if (!stays.Contains(n) && ev.Points.TryGetValue(n, out var v) && OnMovingPart(v)) moving.Add(n);
        // the grain line moves only as a whole
        if (piece.Grainline.Count == 2 && piece.Grainline.All(n => ev.Points.TryGetValue(n, out var v) && OnMovingPart(v)))
            moving.UnionWith(piece.Grainline.Where(n => !stays.Contains(n)));

        // ---- notions and embroidery
        foreach (var a in p.Accessories.Where(a => a.PieceId == piece.Id))
        {
            Vec2 At(string x, string y) => new(ProjectEvaluator.EvaluateFormula(p, x, piece), ProjectEvaluator.EvaluateFormula(p, y, piece));
            try
            {
                var move1 = OnMovingPart(At(a.X, a.Y));
                var move2 = a is { X2: not null, Y2: not null } && OnMovingPart(At(a.X2, a.Y2));
                if (move1) (a.X, a.Y) = move.Formula($"({a.X})", $"({a.Y})");
                if (move2) (a.X2, a.Y2) = move.Formula($"({a.X2})", $"({a.Y2})");
            }
            catch (ExpressionException)
            {
                // a notion with a broken formula stays as it is
            }
        }
        foreach (var stroke in p.Embroideries.Where(e => e.PieceId == piece.Id).SelectMany(e => e.Strokes))
        {
            var n = stroke.Points.Count / 2;
            if (n == 0 || !OnMovingPart(new Vec2(Enumerable.Range(0, n).Average(i => stroke.Points[2 * i]), Enumerable.Range(0, n).Average(i => stroke.Points[2 * i + 1])))) continue;
            for (var i = 0; i < n; i++)
            {
                var (x, y) = move.Formula(Fixed(stroke.Points[2 * i]), Fixed(stroke.Points[2 * i + 1]));
                stroke.Points[2 * i] = Math.Round(ProjectEvaluator.EvaluateFormula(p, x, piece), 2);
                stroke.Points[2 * i + 1] = Math.Round(ProjectEvaluator.EvaluateFormula(p, y, piece), 2);
            }
        }

        // ---- points: the original keeps its formulas under a hidden name, the old name is the moved point
        var movingSegments = run.Concat(piece.InternalLines).ToList();
        foreach (var name in moving)
        {
            var original = Enumerable.Range(0, int.MaxValue).Select(i => $"{name}_{i}").First(n => piece.FindPoint(n) == null);
            var usedBy = piece.Outline.Concat(piece.InternalLines).Where(s => s.From == name || s.To == name || s.Control1 == name || s.Control2 == name).ToList();
            var (notch, grain) = (piece.Notches.IndexOf(name), piece.Grainline.IndexOf(name));
            RenamePoint(p, piece.Id, name, original);
            var old = piece.FindPoint(original)!;
            var (x, y) = move.Formula($"{original}.x", $"{original}.y");
            piece.Points.Insert(piece.Points.IndexOf(old), new PatternPoint { Name = name, X = x, Y = y, IsConstruction = old.IsConstruction });
            piece.Points.Remove(old);
            piece.Points.Add(old);
            old.IsHidden = true;
            foreach (var s in usedBy)
            {
                if (!movingSegments.Contains(s))
                {
                    old.IsHidden = false; // still shapes an edge that stays
                    continue;
                }
                if (s.From == original) s.From = name;
                if (s.To == original) s.To = name;
                if (s.Control1 == original) s.Control1 = name;
                if (s.Control2 == original) s.Control2 = name;
            }
            if (notch >= 0) piece.Notches[notch] = name;
            if (grain >= 0) piece.Grainline[grain] = name;
        }

        // ---- ends of the run
        string? Copy(string vertex)
        {
            var name = NextPointName(piece);
            var (x, y) = move.Formula($"{vertex}.x", $"{vertex}.y");
            SetPoint(p, piece.Id, name, x, y);
            return name;
        }
        var start = move.WeldStart == null && move.Fixed != move.Start ? Copy(move.Start) : null;
        var end = move.WeldEnd == null && move.Fixed != move.End ? Copy(move.End) : null;
        var (first, last) = (run[0], run[^1]);
        var previous = piece.Outline[(piece.Outline.IndexOf(first) - 1 + piece.Outline.Count) % piece.Outline.Count];
        first.From = start ?? move.WeldStart ?? move.Start;
        last.To = end ?? move.WeldEnd ?? move.End;
        EditOutline(p, piece, () =>
        {
            var parts = new Dictionary<Segment, Segment[]>();
            bool Owns(string vertex) => move.Opening == null || vertex == move.Opening ? move.OwnsGap : move.OwnsOtherGap;
            if (start != null)
            {
                var gap = new Segment { From = move.Start, To = start, SeamAllowance = first.SeamAllowance, Label = move.GapLabel };
                piece.Outline.Insert(piece.Outline.IndexOf(previous) + 1, gap);
                if (Owns(move.Start)) parts[previous] = [previous, gap];
            }
            if (end != null)
            {
                var gap = new Segment { From = end, To = move.End, SeamAllowance = last.SeamAllowance, Label = move.GapLabel };
                piece.Outline.Insert(piece.Outline.IndexOf(last) + 1, gap);
                if (Owns(move.End)) parts[last] = [last, gap];
            }
            if (move.Removed != null) piece.Outline.Remove(move.Removed);
            return parts;
        });
        lengths();

        var evaluated = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        var problem = evaluated.Errors.Concat(evaluated.DerivedErrors).FirstOrDefault();
        if (problem != null) throw new EditException(problem.ToString());
        return (start, end);
    }

    /// <summary>
    /// "X.len" names an edge by its first point, which is about to change. Replaces such references by placeholders and
    /// returns an action that writes them back for the edges' new first points (a removed edge becomes its fixed length).
    /// </summary>
    private static Action RememberEdgeLengths(Project p, Piece piece)
    {
        var edges = piece.Outline.Select((s, i) => (Edge: s, Token: $"edgeLength_{i}_", s.From, s.To)).ToList();
        foreach (var e in edges) RewriteEdgeLength(p, piece, e.From, prefix => prefix + e.Token);
        return () =>
        {
            foreach (var e in edges)
            {
                string Length(string prefix) => piece.Outline.Contains(e.Edge)
                    ? $"{prefix}{e.Edge.From}.len"
                    : $"hypot({prefix}{e.From}.x - {prefix}{e.To}.x; {prefix}{e.From}.y - {prefix}{e.To}.y)";
                Renaming.RewriteFormulas(p, f => Renaming.ReplaceIdentifier(f, $"{NameInFormulas(piece)}.{e.Token}", Length(NameInFormulas(piece) + ".")));
                Renaming.RewritePieceFormulas(p, piece, f => Renaming.ReplaceIdentifier(f, e.Token, Length("")));
            }
        };
    }

    /// <summary>What formulas of other pieces call a piece: its id, or its name when the id starts with a digit (files made
    /// before ids began with a letter).</summary>
    private static string NameInFormulas(Piece piece) => IsValidName(piece.Id) || !IsValidName(piece.Name.Replace(" ", "")) ? piece.Id : piece.Name.Replace(" ", "");

    /// <summary>The same, but the name of the piece ("Przód") when its id is only a made-up number; renaming the piece keeps such formulas.</summary>
    private static string ReadableName(Project p, Piece piece)
    {
        var name = piece.Name.Replace(" ", "");
        return MadeUpId().IsMatch(piece.Id) && IsValidName(name) && p.Pieces.FirstOrDefault(x => x.Id == name || x.Name.Replace(" ", "") == name) == piece ? name : NameInFormulas(piece);
    }

    [GeneratedRegex("^p[0-9a-f]{7}$")]
    private static partial Regex MadeUpId();

    /// <summary>Replaces "from.len" everywhere; <paramref name="with"/> gets the prefix to use for points of the piece
    /// ("" inside the piece, "id." elsewhere).</summary>
    private static void RewriteEdgeLength(Project p, Piece piece, string from, Func<string, string> with)
    {
        foreach (var name in new[] { piece.Id, piece.Name.Replace(" ", "") }.Distinct())
            Renaming.RewriteFormulas(p, f => Renaming.ReplaceIdentifier(f, $"{name}.{from}.len", with(NameInFormulas(piece) + ".")));
        Renaming.RewritePieceFormulas(p, piece, f => Renaming.ReplaceIdentifier(f, $"{from}.len", with("")));
    }

    // ---------------------------------------------------------------- helpers

    private static EvaluatedPiece RequireEvaluated(Project p, Piece piece)
    {
        var ev = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        if (ev.IsValid) return ev;
        throw new EditException(ev.Errors.Concat(ev.DerivedErrors).FirstOrDefault()?.ToString() ?? CoreText.T("Close the outline of the piece first"));
    }

    private static string AddHidden(Piece piece, string prefix, string x, string y)
    {
        var name = NextPointName(piece, prefix);
        piece.Points.Add(new PatternPoint { Name = name, X = x, Y = y, IsConstruction = true, IsHidden = true });
        return name;
    }

    /// <summary>Outline vertex at a place, splitting the edge when it is not at one of its ends.</summary>
    private static string VertexAt(Project p, Piece piece, OutlineSpot spot, out bool split)
    {
        var s = piece.Outline[spot.Edge];
        split = spot.T is > 0.01 and < 0.99;
        if (!split) return spot.T <= 0.01 ? s.From : s.To;
        if (s.IsFold) throw new EditException(CoreText.T("The fold edge must stay in one piece"));
        return SplitEdge(p, piece.Id, spot.Edge, spot.T);
    }

    /// <summary>Splits an edge at an existing point lying on it. Returns the second part.</summary>
    private static Segment SplitAt(Project p, Piece piece, Segment edge, double t, string vertex)
    {
        if (edge.IsFold) throw new EditException(CoreText.T("The fold edge must stay in one piece"));
        var name = SplitEdge(p, piece.Id, piece.Outline.IndexOf(edge), t);
        var second = piece.Outline[piece.Outline.IndexOf(edge) + 1];
        RewriteEdgeLength(p, piece, name, prefix => $"{prefix}{vertex}.len");
        edge.To = second.From = vertex;
        piece.Points.RemoveAll(x => x.Name == name);
        return second;
    }

    /// <summary>Edges from one vertex to another, going forward along the outline.</summary>
    private static List<Segment> Run(Piece piece, string from, string to)
    {
        var start = piece.Outline.FindIndex(s => s.From == from);
        var run = new List<Segment>();
        for (var i = 0; i < piece.Outline.Count; i++)
        {
            var s = piece.Outline[(start + i) % piece.Outline.Count];
            run.Add(s);
            if (s.To == to) break;
        }
        return run;
    }

    /// <summary>True when the first run should move: the part on the fold stays, otherwise the longer one does.</summary>
    private static bool ChooseMoving(Project p, Piece piece, List<Segment> first, List<Segment> second)
    {
        var (a, b) = (first.Any(s => s.IsFold), second.Any(s => s.IsFold));
        if (a && b) throw new EditException(CoreText.T("The fold edge must stay in one piece"));
        if (a != b) return b;
        var ev = RequireEvaluated(p, piece);
        double Length(List<Segment> run) => run.Sum(s => ev.Edges.First(e => e.Source == s).Length);
        return Length(first) <= Length(second);
    }

    /// <summary>+1 when the inside is on the side of <see cref="Vec2.Perp"/> of each edge, otherwise -1.</summary>
    private static int Orientation(List<Vec2> ring)
    {
        double twice = 0;
        for (var i = 0; i < ring.Count; i++) twice += Vec2.Cross(ring[i], ring[(i + 1) % ring.Count]);
        return twice >= 0 ? 1 : -1;
    }

    /// <summary>Curve parameter of the place of a flattened edge closest to a point.</summary>
    private static double Locate(List<Vec2> line, Vec2 p)
    {
        double best = double.MaxValue, at = 0;
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var d = line[i + 1] - line[i];
            var len2 = Vec2.Dot(d, d);
            var t = len2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], d) / len2, 0, 1);
            var distance = Vec2.Distance(p, line[i] + d * t);
            if (distance >= best) continue;
            best = distance;
            at = (i + t) / (line.Count - 1);
        }
        return at;
    }

    private static double DistanceTo(List<Vec2> line, Vec2 p)
    {
        var t = Locate(line, p) * (line.Count - 1);
        var i = Math.Min((int)t, line.Count - 2);
        return Vec2.Distance(p, line[i] + (line[i + 1] - line[i]) * (t - i));
    }

    private static string Fixed(double v) => $"({Expression.FormatNumber(v)})";
}
