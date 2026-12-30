using SewingCAD.Core.Localization;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

public sealed record EvaluationError(string Location, string Message)
{
    /// <summary>The formula that failed, see <see cref="FormulaKey"/>.</summary>
    public string? Key { get; init; }
    /// <summary>The name that is not a measurement, variable or point, when that is the reason.</summary>
    public string? UnknownName { get; init; }
    /// <summary>The outline is not closed yet: nothing to complain about while it is being drawn.</summary>
    public bool IsOpenOutline { get; init; }

    public override string ToString() => $"{Location}: {Message}";
}

/// <summary>Identifies a formula of the project, to show an error at the field it was typed in.</summary>
public static class FormulaKey
{
    public static string Variable(string name) => "var:" + name;
    /// <param name="axis">'x' or 'y'.</param>
    public static string Point(string pieceId, string point, char axis) => $"pt:{pieceId}:{point}.{axis}";
    public static string SeamAllowance(string pieceId) => "sa:" + pieceId;
    public static string EdgeSeamAllowance(string pieceId, int edge) => $"sa:{pieceId}:{edge}";
}

public sealed class EvaluatedSegment
{
    public required Segment Source { get; init; }
    /// <summary>Flattened points including both ends.</summary>
    public required List<Vec2> Points { get; init; }
    public double Length => Polygon.Length(Points, false);
    public double SeamAllowance { get; init; }
}

public sealed class EvaluatedPiece
{
    public required Piece Source { get; init; }
    public Dictionary<string, Vec2> Points { get; } = new(StringComparer.Ordinal);
    public List<EvaluatedSegment> Edges { get; } = [];
    public List<EvaluatedSegment> InternalLines { get; } = [];
    /// <summary>Closed seam (stitching) line.</summary>
    public List<Vec2> SeamLine { get; set; } = [];
    /// <summary>Closed cutting line (seam line + allowances).</summary>
    public List<Vec2> CutLine { get; set; } = [];
    /// <summary>The allowances on both sides of a slit are wider than the slit: the cutting line runs down its middle.</summary>
    public bool AllowancesOverlap { get; set; }
    /// <summary>A slit narrower than its two allowances: the cutting line runs along its middle, there is no allowance to turn.</summary>
    public bool SlitWithoutAllowance { get; set; }
    /// <summary>The edges do not form a closed loop (yet); <see cref="SeamLine"/> joins the ends with a line that is not there.</summary>
    public bool IsOpen { get; set; }
    /// <summary>What is wrong in this piece itself.</summary>
    public List<EvaluationError> Errors { get; } = [];
    /// <summary>Formulas that fail only because they use a value listed as an error elsewhere.</summary>
    public List<EvaluationError> DerivedErrors { get; } = [];
    public Rect Bounds => Rect.FromPoints(CutLine.Count > 0 ? CutLine : Points.Values);
    public double Area => SeamLine.Count > 2 ? Polygon.Area(SeamLine) : 0;
    public double CutArea => CutLine.Count > 2 ? Polygon.Area(CutLine) : 0;
    public bool IsValid => Errors.Count == 0 && DerivedErrors.Count == 0 && SeamLine.Count >= 3;
}

public sealed class EvaluatedProject
{
    public required Project Source { get; init; }
    /// <summary>Measurement values the project was evaluated with instead of its own (null = none).</summary>
    public IReadOnlyDictionary<string, double>? Overrides { get; init; }
    public Dictionary<string, double> Values { get; } = new(StringComparer.Ordinal);
    public List<EvaluatedPiece> Pieces { get; } = [];
    public List<EvaluationError> Errors { get; } = [];
    /// <summary>The causes; formulas that merely use a broken value are not repeated (<see cref="EvaluatedPiece.DerivedErrors"/>).</summary>
    public IEnumerable<EvaluationError> AllErrors => Errors.Concat(Pieces.SelectMany(p => p.Errors));

    /// <summary>What is wrong with one formula (see <see cref="FormulaKey"/>), or null.</summary>
    public string? ErrorAt(string key) => AllErrors.FirstOrDefault(e => e.Key == key)?.Message;

    public EvaluatedPiece? Piece(string idOrName) =>
        Pieces.FirstOrDefault(p => p.Source.Id == idOrName) ?? Pieces.FirstOrDefault(p => p.Source.Name == idOrName);

    /// <summary>Fabric area needed per material (cm²), including cut counts and fold/mirror doubling.</summary>
    public Dictionary<string, double> FabricAreaByMaterial()
    {
        var result = new Dictionary<string, double>();
        foreach (var p in Pieces)
        {
            var mult = Math.Max(1, p.Source.CutCount) * (p.Source.CutOnFold ? 2 : 1);
            result[p.Source.MaterialId] = result.GetValueOrDefault(p.Source.MaterialId) + p.CutArea * mult;
        }
        return result;
    }
}

/// <summary>
/// Evaluates all formulas of a project for given measurement values and produces geometry.
/// </summary>
public static class ProjectEvaluator
{
    public static EvaluatedProject Evaluate(Project project, IReadOnlyDictionary<string, double>? measurementOverrides = null)
    {
        var scope = new Scope(project, measurementOverrides);
        var result = new EvaluatedProject { Source = project, Overrides = measurementOverrides };

        foreach (var m in project.Measurements)
            if (scope.TryResolve(m.Name, out var v)) result.Values[m.Name] = v;
        foreach (var variable in project.Variables)
        {
            try
            {
                result.Values[variable.Name] = scope.EvalVariable(variable);
            }
            catch (ExpressionException ex)
            {
                var key = FormulaKey.Variable(variable.Name);
                if (IsCause(ex, key)) result.Errors.Add(Error(CoreText.F("Variable {0}", variable.Name), ex, key));
            }
        }

        foreach (var piece in project.Pieces)
            result.Pieces.Add(EvaluatePiece(piece, scope));

        foreach (var acc in project.Accessories)
            if (project.FindPiece(acc.PieceId) is { } owner) CheckAccessory(acc, owner, scope, result.Errors);

        return result;
    }

    /// <summary>False when the formula fails only because it uses the value of another broken formula.</summary>
    private static bool IsCause(ExpressionException ex, string key) => ex.Origin == null || ex.Origin == key;

    private static EvaluationError Error(string location, ExpressionException ex, string? key = null) =>
        new(location, ex.Message) { Key = key, UnknownName = ex.UnknownName };

    private static void Report(EvaluatedPiece ev, string location, ExpressionException ex, string key) =>
        (IsCause(ex, key) ? ev.Errors : ev.DerivedErrors).Add(Error(location, ex, key));
    /// <summary>A notion with a broken position is simply not drawn, so its formulas are reported.</summary>
    private static void CheckAccessory(Accessory acc, Piece owner, Scope scope, List<EvaluationError> errors)
    {
        foreach (var (axis, formula) in new[] { ("x", acc.X), ("y", acc.Y), ("x2", acc.X2), ("y2", acc.Y2), ("length", acc.CutLength) })
        {
            if (formula == null) continue;
            try
            {
                scope.Eval(formula, owner);
            }
            catch (ExpressionException ex)
            {
                var location = $"{owner.Name}, {(acc.Name.Length > 0 ? acc.Name : acc.Type)}.{axis}";
                if (IsCause(ex, location)) errors.Add(Error(location, ex, location));
            }
        }
    }

    private static EvaluatedPiece EvaluatePiece(Piece piece, Scope scope)
    {
        var ev = new EvaluatedPiece { Source = piece };
        foreach (var p in piece.Points)
        {
            // both coordinates are tried, so that every wrong formula is listed
            double? Axis(char axis)
            {
                try
                {
                    return scope.Coord(piece, p, axis);
                }
                catch (ExpressionException ex)
                {
                    Report(ev, $"{piece.Name}.{p.Name}.{axis}", ex, FormulaKey.Point(piece.Id, p.Name, axis));
                    return null;
                }
            }
            var (x, y) = (Axis('x'), Axis('y'));
            if (x != null && y != null) ev.Points[p.Name] = new Vec2(x.Value, y.Value);
        }

        double defaultSa;
        try
        {
            defaultSa = scope.Eval(piece.SeamAllowance, piece);
        }
        catch (ExpressionException ex)
        {
            Report(ev, CoreText.F("{0} seam allowance", piece.Name), ex, FormulaKey.SeamAllowance(piece.Id));
            defaultSa = 1;
        }

        for (var i = 0; i < piece.Outline.Count; i++)
        {
            var seg = piece.Outline[i];
            var flat = Flatten(seg, ev, CoreText.F("{0} edge {1}", piece.Name, i + 1));
            if (flat == null) continue;
            var sa = defaultSa;
            if (seg.IsFold) sa = 0;
            else if (!string.IsNullOrWhiteSpace(seg.SeamAllowance))
            {
                try
                {
                    sa = scope.Eval(seg.SeamAllowance, piece);
                }
                catch (ExpressionException ex)
                {
                    Report(ev, CoreText.F("{0} edge {1} seam allowance", piece.Name, i + 1), ex, FormulaKey.EdgeSeamAllowance(piece.Id, i));
                }
            }
            ev.Edges.Add(new EvaluatedSegment { Source = seg, Points = flat, SeamAllowance = Math.Max(0, sa) });
        }

        for (var i = 0; i < piece.InternalLines.Count; i++)
        {
            var flat = Flatten(piece.InternalLines[i], ev, CoreText.F("{0} line {1}", piece.Name, i + 1));
            if (flat != null) ev.InternalLines.Add(new EvaluatedSegment { Source = piece.InternalLines[i], Points = flat });
        }

        // check closure
        for (var i = 0; i < piece.Outline.Count; i++)
        {
            var a = piece.Outline[i];
            var b = piece.Outline[(i + 1) % piece.Outline.Count];
            if (a.To != b.From)
            {
                ev.IsOpen = true;
                ev.Errors.Add(new EvaluationError(CoreText.F("{0} outline", piece.Name),
                    CoreText.F("Edge {0} ends at '{1}' but the next edge starts at '{2}' (outline must be a closed loop)", i + 1, a.To, b.From)) { IsOpenOutline = true });
                break;
            }
        }

        if (ev.Edges.Count == piece.Outline.Count && ev.Edges.Count >= 2)
        {
            var seam = new List<Vec2>();
            var offsets = new List<double>();
            foreach (var e in ev.Edges)
            {
                for (var k = 0; k < e.Points.Count - 1; k++)
                {
                    seam.Add(e.Points[k]);
                    offsets.Add(e.SeamAllowance);
                }
            }
            // remove degenerate edges while keeping offsets aligned
            var cleanPts = new List<Vec2>();
            var cleanOff = new List<double>();
            for (var k = 0; k < seam.Count; k++)
            {
                var next = seam[(k + 1) % seam.Count];
                if (Vec2.Distance(seam[k], next) < 1e-6) continue;
                cleanPts.Add(seam[k]);
                cleanOff.Add(offsets[k]);
            }
            ev.SeamLine = cleanPts;
            if (cleanPts.Count >= 3)
            {
                ev.CutLine = Polygon.OffsetOutward(cleanPts, cleanOff, out var overlap);
                ev.AllowancesOverlap = overlap;
                if (!overlap)
                    foreach (var slit in Polygon.LostSlits(cleanPts, cleanOff, ev.CutLine))
                    {
                        ev.CutLine = Polygon.WithSlit(ev.CutLine, slit);
                        ev.SlitWithoutAllowance |= slit.Skip(1).Any(q => Enumerable.Range(0, cleanPts.Count).MinBy(i => Vec2.Distance(q, cleanPts[i])) is var i && cleanOff[i] > 0);
                    }
            }
            else ev.CutLine = cleanPts;
        }
        return ev;
    }

    private static List<Vec2>? Flatten(Segment seg, EvaluatedPiece ev, string location)
    {
        Vec2 Get(string? name)
        {
            if (name != null && ev.Points.TryGetValue(name, out var v)) return v;
            throw new ExpressionException(CoreText.F("Unknown point '{0}'", name));
        }

        try
        {
            return FlattenPoints(seg, Get);
        }
        catch (ExpressionException ex)
        {
            // a point that exists has its own error
            var broken = new[] { seg.From, seg.To, seg.Control1, seg.Control2 }.Any(n => n != null && !ev.Points.ContainsKey(n) && ev.Source.FindPoint(n) != null);
            (broken ? ev.DerivedErrors : ev.Errors).Add(Error(location, ex));
            return null;
        }
    }

    private static List<Vec2> FlattenPoints(Segment seg, Func<string?, Vec2> get)
    {
        var a = get(seg.From);
        var b = get(seg.To);
        switch (seg.Kind)
        {
            case SegmentKind.Quadratic:
            {
                var c = get(seg.Control1);
                var n = Bezier.Steps(a, c, b);
                var list = new List<Vec2>(n + 1);
                for (var i = 0; i <= n; i++) list.Add(Bezier.Quadratic(a, c, b, i / (double)n));
                return list;
            }
            case SegmentKind.Cubic:
            {
                var c1 = get(seg.Control1);
                var c2 = get(seg.Control2 ?? seg.Control1);
                var n = Bezier.Steps(a, c1, c2, b);
                var list = new List<Vec2>(n + 1);
                for (var i = 0; i <= n; i++) list.Add(Bezier.Cubic(a, c1, c2, b, i / (double)n));
                return list;
            }
            default:
                return [a, b];
        }
    }

    /// <summary>The coordinates of one piece only: quick enough for every step of a drag. Points that cannot be calculated are missing.</summary>
    public static Dictionary<string, Vec2> EvaluatePoints(Project project, Piece piece)
    {
        var scope = new Scope(project, null);
        var result = new Dictionary<string, Vec2>(StringComparer.Ordinal);
        foreach (var p in piece.Points)
        {
            try
            {
                result[p.Name] = scope.EvalPoint(piece, p);
            }
            catch (ExpressionException)
            {
                // reported by Evaluate
            }
        }
        return result;
    }

    /// <summary>Evaluates a single formula in the context of a project (and optionally a piece).</summary>
    public static double EvaluateFormula(Project project, string formula, Piece? piece = null,
        IReadOnlyDictionary<string, double>? measurementOverrides = null) =>
        new Scope(project, measurementOverrides).Eval(formula, piece);

    /// <summary>Resolves identifiers lazily, detecting circular references.</summary>
    private sealed class Scope
    {
        private readonly Project _project;
        private readonly Dictionary<string, double> _measurements = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Variable> _variables = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ExpressionException> _failed = new(StringComparer.Ordinal);
        private readonly HashSet<string> _inProgress = new(StringComparer.Ordinal);

        public Scope(Project project, IReadOnlyDictionary<string, double>? overrides)
        {
            _project = project;
            foreach (var m in project.Measurements) _measurements[m.Name] = m.Value;
            var profile = string.IsNullOrEmpty(project.ActiveProfile) ? null : project.FindProfile(project.ActiveProfile);
            if (profile != null)
                foreach (var kv in profile.Values) _measurements[kv.Key] = kv.Value;
            if (overrides != null)
                foreach (var kv in overrides) _measurements[kv.Key] = kv.Value;
            foreach (var v in project.Variables) _variables[v.Name] = v;
        }

        public bool TryResolve(string name, out double value) => _measurements.TryGetValue(name, out value);

        /// <summary>Every failure is an <see cref="ExpressionException"/>, so a wrong formula is reported and never stops the evaluation.</summary>
        public double Eval(string formula, Piece? piece)
        {
            double value;
            try
            {
                value = Expression.Parse(formula).Evaluate(new Resolver(this, piece));
            }
            catch (Exception ex) when (ex is ArithmeticException or ArgumentException)
            {
                throw new ExpressionException(ex.Message);
            }
            return double.IsFinite(value) ? value : throw new ExpressionException(CoreText.T("Result is not a finite number"));
        }

        public double EvalVariable(Variable v) => Cached(FormulaKey.Variable(v.Name), () => Eval(v.Formula, null));

        public Vec2 EvalPoint(Piece piece, PatternPoint p) =>
            new(Coord(piece, p, 'x'), Coord(piece, p, 'y'));

        public double Coord(Piece piece, PatternPoint p, char axis) =>
            Cached(FormulaKey.Point(piece.Id, p.Name, axis), () => Eval(axis == 'x' ? p.X : p.Y, piece));

        private Piece? FindPiece(string idOrName) =>
            _project.Pieces.FirstOrDefault(x => x.Id == idOrName)
            ?? _project.Pieces.FirstOrDefault(x => x.Name.Replace(" ", "") == idOrName);

        private double EdgeLength(Piece piece, Segment seg) => Cached($"{EdgeLengthKey}{piece.Id}:{seg.From}", () =>
        {
            Vec2 Get(string? name) => EvalPoint(piece, piece.FindPoint(name ?? "") ?? throw new ExpressionException(CoreText.F("Unknown point '{0}'", name)));
            return Polygon.Length(FlattenPoints(seg, Get), false);
        });

        /// <summary>An edge length is not a formula of its own: its failure belongs to the formula that uses it.</summary>
        private const string EdgeLengthKey = "len:";

        private double Cached(string key, Func<double> compute)
        {
            if (_cache.TryGetValue(key, out var v)) return v;
            if (_failed.TryGetValue(key, out var failure)) throw failure;
            var origin = key.StartsWith(EdgeLengthKey, StringComparison.Ordinal) ? null : key;
            if (!_inProgress.Add(key))
                throw new ExpressionException(CoreText.F("Circular reference involving '{0}'", key[(key.IndexOf(':') + 1)..])) { Origin = origin };
            try
            {
                v = compute();
                if (double.IsNaN(v) || double.IsInfinity(v)) throw new ExpressionException(CoreText.T("Result is not a finite number"));
                _cache[key] = v;
                return v;
            }
            catch (ExpressionException ex)
            {
                ex.Origin ??= origin;
                _failed[key] = ex;
                throw;
            }
            finally
            {
                _inProgress.Remove(key);
            }
        }

        private sealed class Resolver(Scope scope, Piece? piece) : IIdentifierResolver
        {
            public bool TryResolve(string identifier, out double value)
            {
                if (scope._measurements.TryGetValue(identifier, out value)) return true;
                if (scope._variables.TryGetValue(identifier, out var variable))
                {
                    value = scope.EvalVariable(variable);
                    return true;
                }

                var parts = identifier.Split('.');
                // length of the outline edge that starts at a point: "SH.len", "front.SH.len"
                if (parts.Length is 2 or 3 && parts[^1] is "len")
                {
                    var owner = parts.Length == 2 ? piece : scope.FindPiece(parts[0]);
                    var edge = owner?.Outline.FirstOrDefault(s => s.From == parts[^2]);
                    if (edge != null)
                    {
                        value = scope.EdgeLength(owner!, edge);
                        return true;
                    }
                }
                if (parts.Length == 2 && piece != null && IsAxis(parts[1]))
                    return TryPoint(piece, parts[0], parts[1], out value);
                if (parts.Length == 3 && IsAxis(parts[2]))
                {
                    var other = scope.FindPiece(parts[0]);
                    if (other != null) return TryPoint(other, parts[1], parts[2], out value);
                }
                if (Suggest(parts) is { } hint)
                    throw new ExpressionException(CoreText.F("Unknown identifier '{0}' – did you mean '{1}'?", identifier, hint));
                value = 0;
                return false;
            }

            /// <summary>The known name closest to an unknown one ("waist" in a project that calls it "talia").</summary>
            private string? Suggest(string[] parts)
            {
                if (parts.Length == 1)
                    return parts[0].Equals("pi", StringComparison.OrdinalIgnoreCase) ? null : NameHint.Nearest(parts[0], scope._measurements.Keys.Concat(scope._variables.Keys));
                if (parts.Length > 3 || !(IsAxis(parts[^1]) || parts[^1] == "len")) return null;
                var prefix = "";
                var owner = piece;
                if (parts.Length == 3)
                {
                    owner = scope.FindPiece(parts[0]);
                    if (owner == null)
                        return NameHint.Nearest(parts[0], scope._project.Pieces.Select(x => x.Id)) is { } id ? $"{id}.{parts[1]}.{parts[2]}" : null;
                    prefix = parts[0] + ".";
                }
                return owner != null && NameHint.Nearest(parts[^2], owner.Points.Select(x => x.Name)) is { } point ? $"{prefix}{point}.{parts[^1]}" : null;
            }

            private static bool IsAxis(string s) => s is "x" or "y" or "X" or "Y";

            private bool TryPoint(Piece owner, string pointName, string axis, out double value)
            {
                var pt = owner.FindPoint(pointName);
                if (pt == null)
                {
                    value = 0;
                    return false;
                }
                value = scope.Coord(owner, pt, char.ToLowerInvariant(axis[0]));
                return true;
            }
        }
    }
}
