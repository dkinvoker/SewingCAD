using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Sizes of a slanted front pocket (formulas, cm).</summary>
/// <param name="Across">Where the opening starts: distance from the side along the waist.</param>
/// <param name="Down">Where it ends: distance from the waist along the side.</param>
/// <param name="BagWidth">Width of the pocket bag along the waist, limited to what the front has room for.</param>
/// <param name="BagDepth">Depth of the pocket bag from the waist.</param>
public sealed record SlantPocketSpec(string Across = "3.5", string Down = "17", string BagWidth = "16", string BagDepth = "29")
{
    /// <summary>Material of the bags; null = a thin pocketing, added when the project has none.</summary>
    public string? BagMaterial { get; init; }
    /// <summary>Add a step to the instructions.</summary>
    public bool Step { get; init; } = true;

    /// <summary>The usual sizes; smaller for children.</summary>
    public static SlantPocketSpec For(Project p) => p.Audience == "kids" ? new("2.5", "11", "11", "19") : new();
}

/// <summary>The pieces and seams of a slanted pocket.</summary>
/// <param name="Opening">Index of the cut edge on the front.</param>
public sealed record SlantPocket(Piece Front, int Opening, Piece Facing, Piece UpperBag, Piece UnderBag);

public static partial class ProjectEditor
{
    /// <summary>
    /// The corner between waist and side for a pocket at the given edge (either of the two), or null when the edge has none.
    /// </summary>
    public static string? PocketCorner(EvaluatedPiece piece, int edge)
    {
        var n = piece.Edges.Count;
        if (n < 4 || n != piece.Source.Outline.Count || edge < 0 || edge >= n || piece.Edges[edge].Source.IsFold) return null;
        bool Steep(int i) => Math.Abs(piece.Edges[i].Points[^1].Y - piece.Edges[i].Points[0].Y) > Math.Abs(piece.Edges[i].Points[^1].X - piece.Edges[i].Points[0].X);
        var top = piece.SeamLine.Min(q => q.Y);
        var best = (Name: (string?)null, X: 0.0);
        foreach (var (corner, other) in new[] { (piece.Edges[edge].Source.From, (edge + n - 1) % n), (piece.Edges[edge].Source.To, (edge + 1) % n) })
        {
            if (piece.Edges[other].Source.IsFold || Steep(edge) == Steep(other)) continue;
            var at = piece.Points[corner];
            if (at.Y > top + 5) continue;
            // the side lies further from the centre line than the centre edge does
            if (best.Name == null || Math.Abs(at.X) > best.X) best = (corner, Math.Abs(at.X));
        }
        if (best.Name == null) return null;
        // the end at the centre front is no place for a side pocket
        var width = piece.SeamLine.Max(q => Math.Abs(q.X));
        return best.X > width * 0.4 ? best.Name : null;
    }

    /// <summary>The seam sews the slanted opening of a pocket to a bag that lies inside the garment.</summary>
    private static bool PocketOpening(Project p, Seam s, string piece) => !s.IsSelfSeam() && s.AllEdges().Any(e => e.Piece == piece)
        && s.AllEdges().Any(e => e.Piece != piece) && s.AllEdges().Where(e => e.Piece != piece).All(e => p.FindPiece(e.Piece)?.Placement.Region == "flat");

    /// <summary>There is a pocket at this corner already: an edge beside it is sewn to a bag.</summary>
    public static bool HasPocketAt(Project p, Piece piece, string corner) => p.Seams.Any(s => PocketOpening(p, s, piece.Id)
        && s.AllEdges().Any(e => e.Piece == piece.Id && e.Edge < piece.Outline.Count && (piece.Outline[e.Edge].From == corner || piece.Outline[e.Edge].To == corner)));

    /// <summary>
    /// Makes a slanted front pocket: cuts the corner between waist and side off the front and drafts the facing that shows in the
    /// opening, the upper bag (sewn to the opening) and the under bag (which carries the facing). Everything follows the front in
    /// every size, and the waist and side seams go on over the facing.
    /// </summary>
    /// <param name="corner">Name of the outline point where waist and side meet.</param>
    public static SlantPocket AddSlantPocket(Project p, string pieceIdOrName, string corner, SlantPocketSpec spec)
    {
        var front = GetPiece(p, pieceIdOrName);
        foreach (var (formula, what) in new[] { (spec.Across, "distance from the side"), (spec.Down, "height of the opening"), (spec.BagWidth, "width of the bag"), (spec.BagDepth, "depth of the bag") })
            RequireFormula(formula, what);
        if (spec.BagMaterial != null && p.FindMaterial(spec.BagMaterial) == null) throw new EditException(CoreText.F("No material '{0}'", spec.BagMaterial));
        var ev = RequireEvaluated(p, front);
        var next = front.Outline.FirstOrDefault(s => s.From == corner) ?? throw new EditException(CoreText.F("'{0}' is not a corner of the outline of {1}", corner, front.Name));
        var last = front.Outline[(front.Outline.IndexOf(next) + front.Outline.Count - 1) % front.Outline.Count];
        if (last.IsFold || next.IsFold) throw new EditException(CoreText.T("The fold edge must stay in one piece"));
        if (HasPocketAt(p, front, corner)) throw new EditException(CoreText.T("There is a pocket at this corner already"));
        // the centre front meets the waist at a corner like that too
        if (PocketCorner(ev, front.Outline.IndexOf(next)) != corner && PocketCorner(ev, front.Outline.IndexOf(last)) != corner) throw new EditException(CoreText.F("'{0}' is not the corner between the waist and the side", corner));
        double Slope(Segment s) => ev.Edges.First(e => e.Source == s).Points is var q ? Math.Abs(q[^1].Y - q[0].Y) / Math.Max(1e-6, Math.Abs(q[^1].X - q[0].X)) : 0;
        var waistFirst = Slope(last) < Slope(next);
        var (waist, side) = waistFirst ? (last, next) : (next, last);
        if (Slope(waist) > 1 || Slope(side) < 1) throw new EditException(CoreText.F("'{0}' is not the corner between the waist and the side", corner));
        double Value(string formula) => ProjectEvaluator.EvaluateFormula(p, formula, front);
        if (Value(spec.BagDepth) < Value(spec.Down) + 6) throw new EditException(CoreText.T("The bag must reach at least 6 cm below the opening"));
        if (Value(spec.BagWidth) < Value(spec.Across) + 6) throw new EditException(CoreText.T("The bag must be at least 6 cm wider than the opening is slanted"));
        RequireRoom(p, front, waist, $"({spec.Across}) + 6");
        RequireRoom(p, front, side, spec.Down);

        // the sizes can be changed later in one place
        var polish = BlockLibrary.UsesPolishNames(p);
        var stem = new Piece { Name = polish ? "kieszeń" : "pocket" };
        var across = Named(p, stem, spec.Across, polish ? "_skos" : "_slant", CoreText.T("Slanted pocket: distance of the opening from the side, along the waist"));
        var down = Named(p, stem, spec.Down, polish ? "_wejście" : "_opening", CoreText.T("Slanted pocket: end of the opening, along the side"));
        var bagWidth = Named(p, stem, spec.BagWidth, polish ? "_szerWorka" : "_bagWidth", CoreText.T("Slanted pocket: width of the bag"));
        var bagDepth = Named(p, stem, spec.BagDepth, polish ? "_głębWorka" : "_bagDepth", CoreText.T("Slanted pocket: depth of the bag from the waist"));

        var original = (Waist: Copy(waist), Side: Copy(side));
        var topBefore = ev.SeamLine.Min(q => q.Y);
        string Allowance(Segment s) => s.SeamAllowance ?? front.SeamAllowance;
        var of = NameInFormulas(front);

        var facing = Start(CoreText.T("Pocket facing"), front.MaterialId, "pocketfacing");
        var bagMaterial = spec.BagMaterial ?? Pocketing();
        var under = Start(CoreText.T("Pocket bag – back"), bagMaterial, "pocketunder");
        var upper = Start(CoreText.T("Pocket bag – front"), bagMaterial, "pocketupper");

        // ---- the facing: the corner of the front and 3 cm under it
        var f = Corner(facing);
        Set(facing, "Q", Away(f.A, f.AlongWaist, "3"));
        Set(facing, "E", Away(f.B, f.AlongSide, "3"));
        Set(facing, "R", Away(f.B, f.AlongWaist, "3"));
        Close(facing,
            Line("Q", f.A, Allowance(waist), waist.Label), f.Waist, f.Side, Line(f.B, "E", Allowance(side), side.Label),
            Line("E", "R", "0.5", CoreText.T("free edge")), Line("R", "Q", "0.5", CoreText.T("free edge")));
        facing.Notches.AddRange([f.A, f.B]);
        facing.Placement = new Placement { Region = front.Placement.Region, Offset = front.Placement.Offset, Mirror = front.Placement.Mirror, Hidden = front.Placement.Hidden };
        facing.Notes = CoreText.T("Shows in the opening of the pocket. Topstitch its free edges on to the back bag, level at the waist and the side.");

        // ---- the bags: waist, side, 4 cm down the side below the opening, a rounded bottom
        var room = $"min({bagWidth}; 0.85*hypot({of}.{Far(original.Waist)}.x - {of}.{corner}.x; {of}.{Far(original.Waist)}.y - {of}.{corner}.y))";
        var u = Corner(under, room);
        Bottom(under, u);
        Close(under, u.Waist, u.Side, Line(u.B, "S", "1", side.Label), Curve(), Line("T", u.A, "1", ""));
        foreach (var name in new[] { "Q", "R", "E" }) Set(under, name.ToLowerInvariant() + "1", ($"{facing.Id}.{name}.x", $"{facing.Id}.{name}.y"), true);
        AddSegment(p, under.Id, "q1", "r1", isInternal: true, label: CoreText.T("pocket facing"));
        AddSegment(p, under.Id, "r1", "e1", isInternal: true, label: CoreText.T("pocket facing"));
        under.Notes = CoreText.T("Lies against the body. The facing is sewn on to it, then it closes the pocket and is caught in the waist and side seams.");

        var w = Corner(upper, room);
        // the opening: the same corner cut off as on the front
        var opening = CutEdge(upper, w.Waist, upper, across, fromEnd: waistFirst);
        var strip = opening.Rest;
        Bottom(upper, w);
        Close(upper, strip, Line(opening.Point, w.B, "1", CoreText.T("pocket opening")), Line(w.B, "S", "1", side.Label), Curve(), Line("T", w.A, "1", ""));
        foreach (var h in w.Waist.Handles().Concat(w.Side.Handles()).Append("V").Concat(opening.Near.Handles())) HideUnusedPoint(p, upper, h);
        upper.Notches.AddRange([opening.Point, w.B]);
        upper.Notes = CoreText.T("Sew its slanted edge to the opening of the front right sides together, trim, understitch, turn and topstitch the opening.");

        // ---- the front loses its corner
        var cut = CutCorner(p, front.Id, corner, across, down, CoreText.T("pocket opening"), "1");
        var line = front.Outline[cut];
        front.Notches.AddRange(new[] { line.From, line.To }.Where(x => !front.Notches.Contains(x)));
        // placement is measured from the upper end of a piece
        var now = ProjectEvaluator.Evaluate(p);
        double Upper(Piece x) => now.Piece(x.Id)!.SeamLine.Min(q => q.Y);
        front.Placement.Top = Math.Round(front.Placement.Top + Upper(front) - topBefore, 2);
        facing.Placement.Top = Math.Round(front.Placement.Top + Upper(facing) - Upper(front), 2);

        // ---- the waist and the side go on over the facing
        foreach (var (edge, part) in new[] { (waist, f.Waist), (side, f.Side) })
        {
            var (e, x) = (front.Outline.IndexOf(edge), facing.Outline.FindIndex(s => Same(s, part)));
            foreach (var seam in p.Seams)
            {
                List<(string, int)> With(IEnumerable<(string Piece, int Edge)> s) => s.SelectMany(q => q == (front.Id, e) ? new[] { (facing.Id, x), q } : [q]).ToList();
                if (seam.AllEdges().Contains((front.Id, e))) seam.SetEdges(With(seam.SideA()), With(seam.SideB()));
            }
            RewriteEdgeLength(p, front, edge.From, prefix => $"({prefix}{edge.From}.len + {facing.Id}.{facing.Outline[x].From}.len)");
        }
        AddSeam(p, front.Id, cut, upper.Id, 1, null, 1, CoreText.T("Pocket opening"));
        var bags = AddSeam(p, upper.Id, 3, under.Id, 3, name: CoreText.T("Pocket bag"));
        AddSeamEdge(p, bags.Id, true, upper.Id, 4);
        AddSeamEdge(p, bags.Id, false, under.Id, 4);

        foreach (var piece in new[] { facing, under, upper }) RequireSound(p, piece);
        var pocket = new SlantPocket(front, cut, facing, upper, under);
        if (spec.Step)
        {
            AddStripInterfacing(p, front, line, upper, CoreText.T("Pocket opening"));
            AddPocketStep(p, pocket, p.Seams[^2], bags);
        }
        return pocket;

        // ---------------- helpers

        static Segment Copy(Segment s) => new() { Kind = s.Kind, From = s.From, To = s.To, Control1 = s.Control1, Control2 = s.Control2, SeamAllowance = s.SeamAllowance, Label = s.Label };
        static bool Same(Segment a, Segment b) => a.From == b.From && a.To == b.To || a.From == b.To && a.To == b.From;
        string Far(Segment s) => s.From == corner ? s.To : s.From;

        string Pocketing()
        {
            var name = CoreText.T("Pocketing");
            return (p.Materials.FirstOrDefault(m => m.Name == name) ?? AddMaterial(p, name, FabricTypes.Cotton, "#E6DECB", 120)).Id;
        }

        Piece Start(string name, string material, string id)
        {
            var free = id;
            for (var i = 2; p.FindPiece(free) != null; i++) free = id + i;
            var x = p.Pieces.Max(q => q.LayoutX);
            var piece = AddPiece(p, name, material.Length > 0 ? material : null, free);
            (piece.LayoutX, piece.LayoutY) = (x + 45, front.LayoutY);
            piece.SeamAllowance = "1";
            piece.CutCount = 2;
            piece.MirroredPair = true;
            piece.Placement.Region = "flat";
            return piece;
        }

        void Set(Piece piece, string name, (string X, string Y) at, bool construction = false) => SetPoint(p, piece.Id, name, at.X, at.Y, construction ? true : null);

        // the corner with its two edges as far as the opening reaches (or the bag); the parts keep the direction of the front
        (string A, string B, Segment Waist, Segment Side, string AlongWaist, string AlongSide) Corner(Piece piece, string? along = null)
        {
            Set(piece, "V", ($"{of}.{corner}.x", $"{of}.{corner}.y"));
            var a = CutEdge(front, original.Waist, piece, along ?? across, fromEnd: waistFirst, "A", "V");
            var b = CutEdge(front, original.Side, piece, down, fromEnd: !waistFirst, "B", "V");
            foreach (var h in a.Rest.Handles().Concat(b.Rest.Handles())) HideUnusedPoint(p, piece, h);
            var (near, beside) = (a.Near, b.Near);
            near.SeamAllowance = Allowance(original.Waist);
            beside.SeamAllowance = Allowance(original.Side);
            // unit vector along the edge at its end, away from the corner
            string Direction(Segment s, string end)
            {
                var from = s.From == end ? s.Control1 ?? s.To : s.Control2 ?? s.Control1 ?? s.From;
                var d = AddHidden(piece, "k", $"{end}.x - {from}.x", $"{end}.y - {from}.y");
                return AddHidden(piece, "k", $"{d}.x/hypot({d}.x; {d}.y)", $"{d}.y/hypot({d}.x; {d}.y)");
            }
            return (a.Point, b.Point, near, beside, Direction(near, a.Point), Direction(beside, b.Point));
        }

        static (string X, string Y) Away(string from, string unit, string distance) => ($"{from}.x + {unit}.x*{distance}", $"{from}.y + {unit}.y*{distance}");

        // S on the side, T at the inner edge, handles of the curve between them
        void Bottom(Piece piece, (string A, string B, Segment Waist, Segment Side, string AlongWaist, string AlongSide) c)
        {
            var g = AddHidden(piece, "k", $"({c.B}.x - V.x)/hypot({c.B}.x - V.x; {c.B}.y - V.y)", $"({c.B}.y - V.y)/hypot({c.B}.x - V.x; {c.B}.y - V.y)");
            Set(piece, "S", Away(c.B, c.AlongSide, "4"));
            Set(piece, "T", Away(c.A, g, $"{bagDepth}*0.8"));
            Set(piece, "s1", Away("S", g, $"({bagDepth} - {down} - 4)*1.2"), true);
            Set(piece, "t1", Away("T", g, $"{bagDepth}*0.24"), true);
        }

        Segment Curve() => new() { Kind = SegmentKind.Cubic, From = "S", To = "T", Control1 = "s1", Control2 = "t1", SeamAllowance = "1" };
        static Segment Line(string from, string to, string allowance, string label) => new() { From = from, To = to, SeamAllowance = allowance, Label = label };

        // the edges are listed from the waist to the side; they are turned to run one after the other
        void Close(Piece piece, params Segment[] edges)
        {
            foreach (var s in edges)
            {
                var end = piece.Outline.Count == 0 ? edges[1].From == s.To || edges[1].To == s.To ? s.From : s.To : piece.Outline[^1].To;
                if (s.From != end) Turn(s);
                piece.Outline.Add(s);
            }
            // along the grain of the front
            var (g1, g2) = front.Grainline.Count == 2 ? (front.Grainline[0], front.Grainline[1]) : (null, null);
            var d = g1 == null ? AddHidden(piece, "k", "0", "1") : AddHidden(piece, "k", $"{of}.{g2}.x - {of}.{g1}.x", $"{of}.{g2}.y - {of}.{g1}.y");
            var unit = AddHidden(piece, "k", $"{d}.x/hypot({d}.x; {d}.y)", $"{d}.y/hypot({d}.x; {d}.y)");
            // halfway between the inner edge and the side
            var (inner, outer) = piece == facing ? ("R", "V") : ("T", piece.Outline[1].To);
            var middle = AddHidden(piece, "k", $"({inner}.x + {outer}.x)/2", $"({inner}.y + {outer}.y)/2");
            var half = piece == facing ? $"{down}*0.25" : $"{bagDepth}*0.2";
            Set(piece, "G1", ($"{middle}.x - {unit}.x*{half}", $"{middle}.y - {unit}.y*{half}"), true);
            Set(piece, "G2", ($"{middle}.x + {unit}.x*{half}", $"{middle}.y + {unit}.y*{half}"), true);
            piece.Grainline = ["G1", "G2"];
        }

        static void Turn(Segment s) => (s.From, s.To, s.Control1, s.Control2) = (s.To, s.From, s.Control2 ?? s.Control1, s.Control2 == null ? null : s.Control1);
    }
}
