using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>A size of a piece that can follow the body: what it is, how much it measures now and the formula that gives exactly that.</summary>
/// <param name="Id">width, neck, shoulder, armhole, waist, cap, crotch or length.</param>
/// <param name="Point">The corner that gets the formula.</param>
public sealed record MeasureLink(string Id, string Label, double Drawn, string Formula, string Point);

/// <summary>Ties lengths drawn as numbers to body measurements. What is drawn stays as it is in the current size; the others follow.</summary>
public static partial class ProjectEditor
{
    /// <summary>A size measured from the edge of the piece (or from another corner) to a corner.</summary>
    /// <param name="From">The corner it is counted from, null = the base line.</param>
    private sealed record Anchor(string Id, char Axis, string Label, string Point, string? From, string Body, double Share);

    /// <summary>The base lines of a piece (centre or left edge, top), the direction of x and the sizes to tie.</summary>
    private sealed record LinkPlan(double BaseX, double BaseY, int Side, List<Anchor> Anchors);

    /// <summary>
    /// The sizes of a drawn piece worth tying to the body, with a formula for each that gives the drawn size now: a quarter of the chest
    /// and the ease for half a front, the arm length for a sleeve. Sizes that are formulas already are left out.
    /// </summary>
    public static IReadOnlyList<MeasureLink> SuggestLinks(Project p, string pieceIdOrName)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (PlanLinks(p, piece) is not { } plan) return [];
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        return plan.Anchors.Where(a => FormulaMath.IsNumber(Coordinate(piece, a))).Select(a =>
        {
            var body = MeasurementNamed(p, a.Body)!;
            var drawn = Size(plan, a, at);
            return new MeasureLink(a.Id, a.Label, drawn, Complete(p, piece, a.Share == 1 ? body : $"{body}/{Expression.FormatNumber(1 / a.Share)}", drawn), a.Point);
        }).ToList();
    }

    /// <summary>
    /// Ties a whole piece drawn as numbers to body measurements. <paramref name="formulas"/> gives the sizes to tie by their
    /// <see cref="MeasureLink.Id"/>; null takes all suggestions. A formula that gives another size than the drawn one gets the difference
    /// added (<c>chest/4</c> becomes <c>chest/4 + 3</c>). Every other point keeps its place between the tied corners. Returns the links made.
    /// </summary>
    public static IReadOnlyList<MeasureLink> LinkPiece(Project p, string pieceIdOrName, IReadOnlyDictionary<string, string>? formulas = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEvaluated(p, piece);
        var suggested = SuggestLinks(p, piece.Id);
        if (suggested.Count == 0) throw new EditException(CoreText.T("There is nothing to tie here: this kind of piece usually keeps one size, or its points are formulas already"));
        if (formulas?.Keys.FirstOrDefault(k => suggested.All(s => s.Id != k)) is { } unknown)
            throw new EditException(CoreText.F("This piece has no size '{0}'. Known: {1}", unknown, string.Join(", ", suggested.Select(s => s.Id))));
        var chosen = suggested.Where(s => formulas == null || formulas.TryGetValue(s.Id, out var f) && !string.IsNullOrWhiteSpace(f))
            .Select(s => s with { Formula = formulas == null ? s.Formula : CompleteFromBody(p, piece, formulas[s.Id], s.Drawn) }).ToList();
        if (chosen.Count == 0) throw new EditException(CoreText.T("Give at least one formula"));

        var before = StartAtZero(p, piece, PlanLinks(p, piece)!);
        var plan = PlanLinks(p, piece)!;
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        var numbers = piece.Points.Where(x => at.ContainsKey(x.Name)).SelectMany(x => new[] { (Point: x, Axis: 'x'), (Point: x, Axis: 'y') })
            .Where(c => FormulaMath.IsNumber(c.Axis == 'x' ? c.Point.X : c.Point.Y)).ToList();
        foreach (var axis in new[] { 'x', 'y' })
        {
            var side = axis == 'x' ? plan.Side : 1;
            var start = axis == 'x' ? plan.BaseX : plan.BaseY;
            double Out(Vec2 q) => side * ((axis == 'x' ? q.X : q.Y) - start);
            var tied = plan.Anchors.Where(a => a.Axis == axis && (chosen.Any(c => c.Id == a.Id) || !FormulaMath.IsNumber(Coordinate(piece, a))))
                .Select(a => (Anchor: a, Out: Out(at[a.Point]))).OrderBy(a => a.Out).ToList();
            if (tied.Count == 0) continue;
            var zero = Expression.FormatNumber(start);
            foreach (var (point, _) in numbers.Where(c => c.Axis == axis))
            {
                var here = Out(at[point.Name]);
                string text;
                if (tied.FirstOrDefault(a => a.Anchor.Point == point.Name).Anchor is { } own)
                {
                    var formula = chosen.First(c => c.Id == own.Id).Formula;
                    var from = own.From == null ? (start == 0 ? "" : zero) : $"{own.From}.{axis}";
                    text = side < 0 ? $"{(from == "" ? "" : from + " ")}-{(from == "" ? "" : " ")}({formula})" : from == "" ? formula : $"{from} + {formula}";
                }
                else if (Between(here) is { } moved) text = moved;
                else continue;
                if (axis == 'x') point.X = text;
                else point.Y = text;
            }

            // a place near a tied corner keeps its distance, one between two of them its share of the way
            string? Between(double here)
            {
                const double near = 3;
                var closest = tied.MinBy(a => Math.Abs(a.Out - here));
                if (here > near / 2 && Math.Abs(closest.Out - here) <= near || here >= tied[^1].Out)
                    return FormulaMath.Shift($"{closest.Anchor.Point}.{axis}", side * (here - closest.Out), 4);
                if (here <= Math.Min(near, tied[0].Out / 2)) return null;
                var next = tied.FindIndex(a => a.Out > here);
                var (low, lowText) = next == 0 ? (0, zero) : (tied[next - 1].Out, $"{tied[next - 1].Anchor.Point}.{axis}");
                var high = $"{tied[next].Anchor.Point}.{axis}";
                var share = ((here - low) / (tied[next].Out - low)).ToString("0.######", CultureInfo.InvariantCulture);
                return lowText == "0" ? $"{high}*{share}" : $"{lowText} + ({high} - {lowText})*{share}";
            }
        }
        RequireSameShape(p, piece, before);
        return chosen;
    }

    /// <summary>Formulas for the length of one straight edge, the likeliest first; each gives the drawn length now.</summary>
    public static IReadOnlyList<string> SuggestEdgeLinks(Project p, string pieceIdOrName, int edge)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, edge);
        if (ProjectEvaluator.Evaluate(p).Piece(piece.Id) is not { } made || made.Edges.FirstOrDefault(e => e.Source == piece.Outline[edge]) is not { } line || line.Source.Kind != SegmentKind.Line) return [];
        var d = line.Points[^1] - line.Points[0];
        var across = Math.Abs(d.X) > Math.Abs(d.Y);
        var part = piece.Outline.Any(s => s.IsFold) || piece.MirroredPair || PieceShape.Of(made, Chest(p)) is { IsHalf: true } ? 0.25 : 0.5;
        var top = made.SeamLine.Count > 0 && line.Points.Average(q => q.Y) < made.SeamLine.Min(q => q.Y) + 5;
        var shape = PieceShape.Of(made, Chest(p));
        (string, double)[] choices = piece.Placement.Region.Split('-')[0] switch
        {
            _ when p.IsObject => [],
            "front" or "back" when shape != null && edge == shape.ShoulderEdge => [("shoulder", 1), ("backWidth", 0.25)],
            "front" or "back" when piece.Placement.Top > 15 => across ? (top ? [("waist", part), ("hip", part)] : [("hip", part), ("waist", part)]) : [("height", 1.0 / 3), ("inseam", 0.5)],
            "front" or "back" => across ? [("chest", part), ("hip", part), ("waist", part), ("neck", 1.0 / 6)] : [("backLength", 1), ("height", 0.25)],
            "sleeve" => across ? [(top ? "upperArm" : "wrist", 1), (top ? "wrist" : "upperArm", 1)] : [("armLength", 1)],
            "leg" => across ? (top ? [("waist", 0.25), ("hip", 0.25)] : [("thigh", 0.5), ("hip", 0.25)]) : [("inseam", 1), ("rise", 1)],
            "waistband" => across ? [("waist", 1), ("waist", 0.5), ("hip", 1)] : [],
            "collar" or "neck" => across ? [("neck", 1), ("neck", 0.5)] : [],
            "cuff" => across ? [("wrist", 1)] : [],
            "hood" => across ? [("head", 1.0 / 3)] : [("head", 0.5)],
            _ => across ? [("hip", 0.125), ("chest", 0.125)] : [("height", 0.125)],
        };
        return choices.Select(c => (Name: MeasurementNamed(p, c.Item1), Share: c.Item2)).Where(c => c.Name != null)
            .OrderBy(c => piece.Placement.Region is "waistband" or "collar" ? Math.Abs(ProjectEvaluator.EvaluateFormula(p, c.Name!) * c.Share - line.Length) : 0)
            .Select(c => Complete(p, piece, c.Share == 1 ? c.Name! : $"{c.Name}/{Expression.FormatNumber(1 / c.Share)}", line.Length)).ToList();
    }

    /// <summary>
    /// Ties the length of a straight edge to a formula with body measurements, by default the likeliest one. The drawn length stays: what the
    /// formula lacks is added to it. Points in line with the moved end go with it, so that a rectangle stays one. Returns the formula used.
    /// </summary>
    public static string LinkEdge(Project p, string pieceIdOrName, int edge, string? formula = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, edge);
        var made = RequireEvaluated(p, piece);
        var line = made.Edges[edge];
        if (line.Source.Kind != SegmentKind.Line) throw new EditException(CoreText.T("Only a straight edge can be given a length"));
        if (string.IsNullOrWhiteSpace(formula)) formula = SuggestEdgeLinks(p, piece.Id, edge).FirstOrDefault() ?? throw new EditException(CoreText.T("There is no usual measurement for this edge: write the formula"));
        formula = CompleteFromBody(p, piece, formula, line.Length);
        var before = piece.Points.Where(x => made.Points.ContainsKey(x.Name)).ToDictionary(x => x.Name, x => made.Points[x.Name]);
        var moved = SetEdgeLength(p, piece.Id, edge, formula);
        var end = before[moved];
        var d = line.Points[^1] - line.Points[0];
        var handles = HandlesOf(piece, [moved]).ToHashSet();
        foreach (var point in piece.Points.Where(x => x.Name != moved && x.Name != line.Source.From && x.Name != line.Source.To && before.ContainsKey(x.Name)))
        {
            var at = before[point.Name];
            // a level edge moves what is above and below its end, an upright one what is level with it
            if (Math.Abs(d.X) > 0.01 && FormulaMath.IsNumber(point.X) && (handles.Contains(point.Name) || Math.Abs(d.Y) < 0.05 && Math.Abs(at.X - end.X) < 0.005))
                point.X = FormulaMath.Shift($"{moved}.x", at.X - end.X, 4);
            if (Math.Abs(d.Y) > 0.01 && FormulaMath.IsNumber(point.Y) && (handles.Contains(point.Name) || Math.Abs(d.X) < 0.05 && Math.Abs(at.Y - end.Y) < 0.005))
                point.Y = FormulaMath.Shift($"{moved}.y", at.Y - end.Y, 4);
        }
        RequireSameShape(p, piece, before);
        return formula;
    }

    private static string Coordinate(Piece piece, Anchor a) => piece.FindPoint(a.Point) is { } point ? (a.Axis == 'x' ? point.X : point.Y) : "";

    private static double Size(LinkPlan plan, Anchor a, Dictionary<string, Vec2> at)
    {
        var from = a.From == null ? new Vec2(plan.BaseX, plan.BaseY) : at[a.From];
        return a.Axis == 'x' ? plan.Side * (at[a.Point].X - from.X) : at[a.Point].Y - from.Y;
    }

    private static string Complete(Project p, Piece piece, string formula, double drawn) =>
        FormulaMath.Shift(formula, drawn - ProjectEvaluator.EvaluateFormula(p, formula, piece), 4);

    private static string CompleteFromBody(Project p, Piece piece, string formula, double drawn)
    {
        formula = formula.Trim();
        RequireFormula(formula, "edge length");
        if (!Expression.Parse(formula).Identifiers.Any(id => p.Measurements.Any(m => m.Name == id) || p.Variables.Any(v => v.Name == id)))
            throw new EditException(CoreText.F("'{0}' uses no body measurement, so it would be the same in every size", formula));
        return Complete(p, piece, formula, drawn);
    }

    private static LinkPlan? PlanLinks(Project p, Piece piece)
    {
        if (p.IsObject || ShapeOf(p, piece) is not { } s) return null;
        var anchors = new List<Anchor>();
        void Tie(string id, char axis, string label, string? point, string? from, string body, double share)
        {
            if (point != null && MeasurementNamed(p, body) != null && anchors.All(a => a.Axis != axis || a.Point != point)) anchors.Add(new Anchor(id, axis, CoreText.T(label), point, from, body, share));
        }
        string Widest(Func<Vec2, bool>? where = null) => s.Corners.Where(c => where?.Invoke(c.At) ?? true).DefaultIfEmpty(s.Corners[0]).MaxBy(c => s.Out(c.At)).Name;
        string Rightmost() => s.Corners.MaxBy(c => c.At.X).Name;
        string Lowest() => s.Corners.MaxBy(c => c.At.Y).Name;
        var region = piece.Placement.Region.Split('-')[0];
        var half = region is "front" or "back" && s.IsHalf;
        var part = half ? 0.25 : 0.5;
        switch (region)
        {
            case "front" or "back" when piece.Placement.Top > 15:
                Tie("width", 'x', "Width at the widest place", half ? Widest() : Rightmost(), null, "hip", part);
                if (half && s.PanelSide() is { Count: > 0 } side)
                {
                    var (from, to) = (piece.Outline[side[0]].From, piece.Outline[side[0]].To);
                    var waist = s.Corners.First(c => c.Name == from).At.Y < s.Corners.First(c => c.Name == to).At.Y ? from : to;
                    if (waist != anchors.FirstOrDefault()?.Point) Tie("waist", 'x', "Width at the waist", waist, null, "waist", part);
                }
                Tie("length", 'y', "Length", Lowest(), null, "height", 1.0 / 3);
                break;
            case "front" or "back":
                if (half && s.IsBodice)
                {
                    Tie("neck", 'x', "Width of the neckline", s.Neck, null, "neck", 1.0 / 6);
                    if (s.Underarm != null) Tie("shoulder", 'x', "Shoulder, measured across", s.Shoulder, s.Neck, "shoulder", 1);
                }
                Tie("width", 'x', "Width at the widest place", half ? s.Underarm ?? Widest() : Rightmost(), null, "chest", part);
                if (half) Tie("armhole", 'y', "Depth of the armhole", s.Underarm, null, "chest", 0.125);
                Tie("length", 'y', "Length", Lowest(), null, "backLength", 1);
                break;
            case "sleeve":
                Tie("width", 'x', "Width at the widest place", Rightmost(), null, "upperArm", 1);
                Tie("cap", 'y', "Height of the sleeve cap", s.Corners.Where(c => s.Right - c.At.X < 0.5 && c.At.Y > s.Top + 3 && c.At.Y < s.Top + 0.6 * s.Height).Select(c => c.Name).FirstOrDefault(), null, "upperArm", 0.5);
                Tie("length", 'y', "Length", Lowest(), null, "armLength", 1);
                break;
            case "leg":
                Tie("width", 'x', "Width at the widest place", Rightmost(), null, "thigh", 0.5);
                var inside = s.Corners.Where(c => Math.Min(c.At.X - s.Left, s.Right - c.At.X) < 0.5 && c.At.Y > s.Top + 10 && c.At.Y < s.Bottom - 5).Select(c => c.Name).ToList();
                if (inside.Count > 0) Tie("crotch", 'y', "Depth of the crotch", inside.MaxBy(n => s.Corners.First(c => c.Name == n).At.Y), null, "rise", 1);
                Tie("length", 'y', "Length", Lowest(), null, "inseam", 1);
                break;
            case "waistband" or "collar" or "cuff" or "neck":
            {
                var body = region switch { "waistband" => "waist", "cuff" => "wrist", _ => "neck" };
                var whole = MeasurementNamed(p, body) is { } name ? ProjectEvaluator.EvaluateFormula(p, name) : 0;
                Tie("width", 'x', "Length", Rightmost(), null, body, s.Width < 0.75 * whole ? 0.5 : 1);
                break;
            }
            case "hood":
                Tie("width", 'x', "Width at the widest place", Rightmost(), null, "head", 1.0 / 3);
                Tie("length", 'y', "Height", Lowest(), null, "head", 0.5);
                break;
        }
        // the smaller size first, otherwise it cannot lie between the base line and the next one
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        var plan = new LinkPlan(half ? s.Centre : s.Left, s.Top, half ? s.Side : 1, anchors);
        anchors.RemoveAll(a => Size(plan, a, at) < 1);
        return anchors.Count == 0 ? null : plan;
    }

    /// <summary>
    /// Moves a piece on to its base lines, so that its formulas need no offset, and its place on the table back by as
    /// much. Not when something else counts from its coordinates. Returns where the points are now.
    /// </summary>
    private static Dictionary<string, Vec2> StartAtZero(Project p, Piece piece, LinkPlan plan)
    {
        var used = false;
        Renaming.RewriteFormulas(p, f =>
        {
            if (Expression.TryParse(f, out var e, out _)) used |= e!.Identifiers.Any(id => id.Split('.') is [var owner, _, _] && (owner == piece.Id || owner == piece.Name.Replace(" ", "")));
            return f;
        });
        if ((plan.BaseX != 0 || plan.BaseY != 0) && !used
            && p.Accessories.All(a => a.PieceId != piece.Id) && p.Embroideries.All(e => e.PieceId != piece.Id)
            && !p.Instructions.SelectMany(s => s.Figures).SelectMany(f => f.Marks).Any(m => m.PieceId == piece.Id))
        {
            var before = ProjectEvaluator.EvaluatePoints(p, piece);
            var formulas = piece.Points.Select(x => (Point: x, x.X, x.Y)).ToList();
            foreach (var point in piece.Points)
            {
                if (FormulaMath.IsNumber(point.X)) point.X = FormulaMath.Shift(point.X, -plan.BaseX, 4);
                if (FormulaMath.IsNumber(point.Y)) point.Y = FormulaMath.Shift(point.Y, -plan.BaseY, 4);
            }
            // formulas that count from other points come along, one with a place of its own does not
            var moved = ProjectEvaluator.EvaluatePoints(p, piece);
            var by = new Vec2(plan.BaseX, plan.BaseY);
            if (before.All(b => moved.TryGetValue(b.Key, out var now) && Vec2.Distance(now + by, b.Value) < 0.001))
            {
                piece.LayoutX += plan.BaseX;
                piece.LayoutY += plan.BaseY;
            }
            else
            {
                foreach (var (point, x, y) in formulas) (point.X, point.Y) = (x, y);
            }
        }
        return ProjectEvaluator.EvaluatePoints(p, piece);
    }

    /// <summary>Nothing moved in the current size.</summary>
    private static void RequireSameShape(Project p, Piece piece, Dictionary<string, Vec2> before)
    {
        var now = ProjectEvaluator.EvaluatePoints(p, piece);
        foreach (var (name, at) in before)
            if (!now.TryGetValue(name, out var here) || Vec2.Distance(at, here) > 0.005)
                throw new EditException(CoreText.F("The point '{0}' would move: other formulas depend on this size", name));
    }
}
