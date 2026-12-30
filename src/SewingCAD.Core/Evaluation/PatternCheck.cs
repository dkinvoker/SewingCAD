using SewingCAD.Core.Editing;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

public enum IssueKind { Formula, SeamLength, SeamEdge, Outline, FabricWidth, SizeMeasurements, Grainline, MeasurementValue, MeasurementRange, Unsewn, Allowance, SeamAllowance, Crotch, Notion }

/// <summary>One problem of the pattern, with every size (measurement profile) it occurs in.</summary>
public sealed record PatternIssue(IssueKind Kind, string Message, string? PieceId, string? SeamId, IReadOnlyList<string> Sizes, bool AllSizes)
{
    /// <summary>Errors make the pattern unusable; the rest is worth a look before cutting.</summary>
    public bool IsError => Kind is IssueKind.Formula or IssueKind.SeamEdge or IssueKind.Outline or IssueKind.MeasurementValue or IssueKind.Crotch;
}

/// <summary>Checks the pattern in the default measurements and in every measurement profile.</summary>
public static class PatternCheck
{
    public static List<PatternIssue> Run(Project project)
    {
        // key → issue; the message comes from the size with the largest deviation
        var found = new Dictionary<string, (IssueKind Kind, string Message, string? Piece, string? Seam, List<string> Sizes, double Weight)>();
        void Add(string key, IssueKind kind, string message, string? piece, string? seam, string size, double weight = 0)
        {
            if (!found.TryGetValue(key, out var f)) f = (kind, message, piece, seam, [], weight);
            if (!f.Sizes.Contains(size)) f.Sizes.Add(size);
            if (weight > f.Weight) f = f with { Message = message, Weight = weight };
            found[key] = f;
        }

        var sizes = project.Profiles.Select(p => p.Name).ToList();
        // the measurements shown when no size is chosen are a size of their own
        var defaultName = CoreText.T("Default");
        var all = new[] { (Name: defaultName, Profile: (MeasurementProfile?)null) }.Concat(project.Profiles.Select(p => (p.Name, (MeasurementProfile?)p))).ToList();
        EvaluatedProject? first = null;
        foreach (var (name, profile) in all)
        {
            var ev = EvaluateSize(project, profile);
            first ??= ev;
            CheckFormulas(ev, name, Add);
            foreach (var m in project.Measurements)
                if (ev.Values.TryGetValue(m.Name, out var value) && MeasurementRange.Problem(project, m.Name, value) is { } problem)
                    Add("v:" + m.Name + problem, MeasurementRange.IsPossible(value) ? IssueKind.MeasurementRange : IssueKind.MeasurementValue, problem, null, null, name);
            foreach (var piece in ev.Pieces) CheckPiece(project, piece, name, Add);
            foreach (var seam in project.Seams)
            {
                CheckAllowances(ev, seam, name, Add);
                if (LegOutline.JoinsFrontToBackAtTheCentre(ev, seam))
                {
                    // comparing the lengths would only mislead: these edges are not sewn together
                    Add("c:" + seam.Id, IssueKind.Crotch, CoreText.F("{0}: above the crotch the front is not sewn to the back. Make two seams: the two fronts together and the two backs together (each edge to itself)", seam.Name), null, seam.Id, name);
                    continue;
                }
                var m = SeamCheck.Measure(ev, seam);
                if (m.Error != null)
                {
                    // a broken formula is already listed for its piece
                    if (!m.ErrorIsDerived && seam.AllEdges().All(x => ev.Piece(x.Piece) is { Errors.Count: 0, DerivedErrors.Count: 0 }) || seam.AllEdges().Any(x => ev.Piece(x.Piece) == null))
                        Add("e:" + seam.Id, IssueKind.SeamEdge, $"{seam.Name}: {m.Error}", null, seam.Id, name);
                }
                else if (!m.Ok)
                {
                    var (longer, by) = (m.Excess > 0 ? seam.SideA() : seam.SideB(), Math.Abs(m.Excess));
                    var pieces = string.Join(" + ", longer.Select(x => project.FindPiece(x.Piece)?.Name).Distinct());
                    Add("s:" + seam.Id, IssueKind.SeamLength, CoreText.F("{0}: {1} is {2:0.0} cm too long", seam.Name, pieces, by), null, seam.Id, name, by);
                }
            }
        }

        CheckSewing(first!, all.Select(a => a.Name).ToList(), Add);

        var used = UsedMeasurements(project);
        foreach (var profile in project.Profiles)
        {
            // only sizes that set measurements at all; a value left out silently stays at the default
            var missing = used.Where(m => !profile.Values.ContainsKey(m)).ToList();
            if (profile.Values.Count > 0 && missing.Count > 0)
                Add("m:" + string.Join(",", missing), IssueKind.SizeMeasurements,
                    CoreText.F("Sizes without their own value (the default is used): {0}", string.Join(", ", missing)), null, null, profile.Name);
        }

        return found.Values
            .Select(f => new PatternIssue(f.Kind, f.Message, f.Piece, f.Seam, f.Sizes,
                f.Sizes.Count == all.Count || f.Kind == IssueKind.SizeMeasurements && f.Sizes.Count == sizes.Count))
            .OrderBy(i => !i.IsError).ThenBy(i => i.Kind).ToList();
    }

    /// <summary>Evaluates the project with a profile, or with the plain measurements when it is null.</summary>
    public static EvaluatedProject EvaluateSize(Project project, MeasurementProfile? profile)
    {
        var values = project.Measurements.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Last().Value);
        if (profile != null)
            foreach (var kv in profile.Values) values[kv.Key] = kv.Value;
        return ProjectEvaluator.Evaluate(project, values);
    }

    /// <summary>
    /// Lists the wrong formulas. A name that no longer exists (a deleted or renamed measurement) is one mistake, however many
    /// formulas use it.
    /// </summary>
    private static void CheckFormulas(EvaluatedProject ev, string size, Action<string, IssueKind, string, string?, string?, string, double> add)
    {
        var errors = ev.Errors.Select(e => (Error: e, Piece: (string?)null))
            .Concat(ev.Pieces.SelectMany(p => p.Errors.Select(e => (Error: e, Piece: (string?)p.Source.Id))));
        // "A.x" is a point of the piece it is used in; other names are the same everywhere
        foreach (var same in errors.GroupBy(e => e.Error.UnknownName is not { } name ? e.Error + e.Piece : name.Contains('.') ? name + e.Piece : name))
        {
            var (first, piece) = same.First();
            var places = same.Select(e => e.Error.Location).ToList();
            var message = places.Count == 1 ? first.ToString()
                : CoreText.F("{0} – used in {1} places: {2}", first.Message, places.Count, string.Join(", ", places.Take(4)) + (places.Count > 4 ? "…" : ""));
            add("f:" + message, IssueKind.Formula, message, piece, null, size, 0);
        }
    }

    private static void CheckPiece(Project project, EvaluatedPiece piece, string size, Action<string, IssueKind, string, string?, string?, string, double> add)
    {
        var src = piece.Source;
        if (piece.SeamLine.Count < 3) return;
        if (SelfIntersects(piece.SeamLine))
            add("o:" + src.Id, IssueKind.Outline, CoreText.F("{0}: the outline crosses itself", src.Name), src.Id, null, size, 0);
        if (piece.AllowancesOverlap)
            add("a:" + src.Id, IssueKind.Allowance, CoreText.F("{0}: the seam allowances overlap at the slit – the piece can only be cut with narrower ones (open the slit wider or join the piece from two parts)", src.Name), src.Id, null, size, 0);
        if (piece.SlitWithoutAllowance)
            add("a:" + src.Id, IssueKind.Allowance, CoreText.F("{0}: the slit is narrower than its seam allowances. The cutting line runs along its middle: finish it with a facing or binding and set the allowance of its edges to 0, or open the slit wider", src.Name), src.Id, null, size, 0);
        if (project.FindMaterial(src.MaterialId) is { Width: > 0 } mat)
        {
            var narrow = AcrossGrain(piece);
            if (narrow > mat.Width)
                add("w:" + src.Id, IssueKind.FabricWidth, CoreText.F("{0} is wider ({1:0} cm) than the fabric {2} ({3:0} cm)", src.Name, narrow, mat.Name, mat.Width), src.Id, null, size, narrow);
        }
        var grain = src.Grainline.Count == 2 && piece.Points.TryGetValue(src.Grainline[0], out var g0) && piece.Points.TryGetValue(src.Grainline[1], out var g1) ? g1 - g0 : default;
        foreach (var fold in piece.Edges.Where(e => e.Source.IsFold && e.Points.Count > 1))
        {
            var line = fold.Points[^1] - fold.Points[0];
            if (line.Length < 0.5) continue;
            if (fold.Points.Any(q => Math.Abs(Vec2.Cross(line.Normalized, q - fold.Points[0])) > 0.1))
            {
                add("fc:" + src.Id, IssueKind.Grainline, CoreText.F("{0}: the fold edge is curved, but fabric can only be folded along a straight line", src.Name), src.Id, null, size, 0);
                continue;
            }
            if (grain.Length < 0.5) continue;
            // along the grain, across it or on the bias; a few degrees off is a point moved by mistake
            var angle = Math.Atan2(Vec2.Cross(grain, line), Vec2.Dot(grain, line)) * 180 / Math.PI;
            var off = Math.Abs(angle - Math.Round(angle / 45) * 45);
            if (off * Math.PI / 180 * line.Length > 0.1 && off > 0.2)
                add("fg:" + src.Id, IssueKind.Grainline, CoreText.F("{0}: the fold is not parallel to the grain line ({1:0.#}° off), so the unfolded piece would be crooked in the middle", src.Name, off), src.Id, null, size, off);
        }
        if (src.Grainline.Count < 2)
            add("g:" + src.Id, IssueKind.Grainline, CoreText.F("{0} has no grain line", src.Name), src.Id, null, size, 0);
    }

    /// <summary>With different allowances the cut edges do not lie on each other when the stitching lines do.</summary>
    private static void CheckAllowances(EvaluatedProject ev, Seam seam, string size, Action<string, IssueKind, string, string?, string?, string, double> add)
    {
        var sides = new List<(string Piece, double Allowance)>();
        foreach (var (id, edge) in seam.AllEdges())
        {
            var piece = ev.Piece(id);
            // a missing edge is an issue of its own
            if (piece == null || edge < 0 || edge >= piece.Source.Outline.Count || piece.Edges.FirstOrDefault(e => e.Source == piece.Source.Outline[edge]) is not { } evaluated) return;
            sides.Add((piece.Source.Name, evaluated.SeamAllowance));
        }
        var spread = sides.Max(s => s.Allowance) - sides.Min(s => s.Allowance);
        if (spread < 0.05) return;
        add("a:" + seam.Id, IssueKind.SeamAllowance, CoreText.F("{0}: the seam allowances differ ({1}), so the cut edges will not match", seam.Name,
            string.Join(", ", sides.Distinct().Select(s => CoreText.F("{0} {1:0.##} cm", s.Piece, s.Allowance)))), null, seam.Id, size, spread);
    }

    /// <summary>Edges sewn twice and garment parts that no seam holds. Neither depends on the size.</summary>
    private static void CheckSewing(EvaluatedProject ev, List<string> sizes, Action<string, IssueKind, string, string?, string?, string, double> add)
    {
        var project = ev.Source;
        void AddAll(string key, IssueKind kind, string message, string? piece, string? seam)
        {
            foreach (var size in sizes) add(key, kind, message, piece, seam, size, 0);
        }

        foreach (var (first, second, pieceId, edge) in ProjectEditor.EdgesSewnTwice(project))
            AddAll($"d:{first.Id}:{second.Id}", IssueKind.SeamEdge,
                CoreText.F("{0}: edge {1} of {2} is already sewn by the seam {3}", second.Name, edge + 1, project.FindPiece(pieceId)?.Name, first.Name), pieceId, second.Id);

        // the shopping list cannot say how much to buy of a ribbon that ends nowhere
        foreach (var a in project.Accessories.Where(a => AccessoryTypes.IsLinear(a.Type) && a.CutLength == null && (string.IsNullOrWhiteSpace(a.X2) || string.IsNullOrWhiteSpace(a.Y2))))
            if (project.FindPiece(a.PieceId) is { } on)
                AddAll("z:" + a.Id, IssueKind.Notion, CoreText.F("{0} on {1} has no end, so its length is not known (give x2 and y2)", a.Name.Length > 0 && a.Name != a.Type ? a.Name : CoreText.T(a.Type), on.Name), on.Id, null);

        // small parts (pockets, cuffs, linings) may be described in the instructions only; the body of the garment may not
        var body = project.Pieces.Where(p => p.Outline.Count > 0 && !p.Placement.Hidden
            && (project.IsObject ? p.Placement.Region is not ("flat" or "strap") : p.Placement.Region is "front" or "back" or "sleeve-left" or "sleeve-right" or "leg-front" or "leg-back" or "waistband" or "hood")).ToList();
        if (body.Count < 2) return;
        var sewn = project.Seams.SelectMany(s => s.AllEdges()).Select(e => e.Piece).ToHashSet();
        foreach (var piece in body.Where(p => !sewn.Contains(p.Id)))
            AddAll("n:" + piece.Id, IssueKind.Unsewn, CoreText.F("{0} is not sewn to anything (add its seams)", piece.Name), piece.Id, null);

        foreach (var free in FreeEdges.Find(ev, body.Where(p => sewn.Contains(p.Id))))
            AddAll($"n:{free.Piece.Id}:{free.Kind}", IssueKind.Unsewn, CoreText.F(free.Kind switch
            {
                FreeEdgeKind.Crotch => "{0}: the crotch ({1}) is not sewn: sew it to its mirror image",
                FreeEdgeKind.Inseam => "{0}: the inseam ({1}) is not sewn",
                FreeEdgeKind.Shoulder => "{0}: the shoulder ({1}) is not sewn",
                FreeEdgeKind.Armhole => "{0}: no sleeve is sewn into the armhole ({1})",
                FreeEdgeKind.Centre => "{0}: the centre back ({1}) is not sewn and nothing fastens it",
                _ => "{0}: the side ({1}) is not sewn",
            }, free.Piece.Name, CoreText.F(free.Edges.Count == 1 ? "edge {0}" : "edges {0}", string.Join(", ", free.Edges.Select(e => e + 1)))), free.Piece.Id, null);
    }

    /// <summary>
    /// How much of the fabric width the piece needs: its extent across the grain line (opened up when cut on the fold).
    /// A piece without a grain line may be turned, so then the smaller side counts.
    /// </summary>
    private static double AcrossGrain(EvaluatedPiece piece)
    {
        var fold = piece.Source.CutOnFold || piece.Source.Outline.Any(s => s.IsFold);
        var whole = WholePiece.Of(piece, fold);
        if (whole.Grainline is not { } g || Vec2.Distance(g.From, g.To) < 1e-6)
            return Math.Min(whole.Bounds.Width, whole.Bounds.Height);
        var across = (g.To - g.From).Normalized.Perp;
        var at = whole.Cut.SelectMany(o => o).Select(q => Vec2.Dot(q, across)).ToList();
        return at.Count == 0 ? 0 : at.Max() - at.Min();
    }

    /// <summary>Measurements the pattern depends on, directly or through variables.</summary>
    public static List<string> UsedMeasurements(Project p)
    {
        var used = new HashSet<string>();
        var variables = p.Variables.GroupBy(v => v.Name).ToDictionary(g => g.Key, g => g.Last().Formula);
        void Visit(string? formula)
        {
            if (string.IsNullOrWhiteSpace(formula)) return;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(formula, @"(?<![\p{L}\p{Nd}_.])[\p{L}_][\p{L}\p{Nd}_]*"))
                if (used.Add(m.Value) && variables.TryGetValue(m.Value, out var f)) Visit(f);
        }
        foreach (var piece in p.Pieces)
        {
            Visit(piece.SeamAllowance);
            // accessory positions count too (they are placed by formulas)
            foreach (var a in p.Accessories.Where(a => a.PieceId == piece.Id))
                foreach (var formula in new[] { a.X, a.Y, a.X2, a.Y2, a.CutLength }) Visit(formula);
            foreach (var pt in piece.Points)
            {
                Visit(pt.X);
                Visit(pt.Y);
            }
            foreach (var s in piece.Outline) Visit(s.SeamAllowance);
        }
        return p.Measurements.Select(m => m.Name).Where(used.Contains).ToList();
    }

    internal static bool SelfIntersects(IReadOnlyList<Vec2> pts)
    {
        var n = pts.Count;
        for (var i = 0; i < n; i++)
        {
            Vec2 a = pts[i], b = pts[(i + 1) % n];
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                Vec2 c = pts[j], d = pts[(j + 1) % n];
                if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X)
                    || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y)) continue;
                var d1 = Vec2.Cross(b - a, c - a);
                var d2 = Vec2.Cross(b - a, d - a);
                var d3 = Vec2.Cross(d - c, a - c);
                var d4 = Vec2.Cross(d - c, b - c);
                if (d1 * d2 < -1e-9 && d3 * d4 < -1e-9) return true;
            }
        }
        return false;
    }
}
