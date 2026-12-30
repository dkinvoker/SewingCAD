using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>What a zip fly added to the front of trousers or a skirt.</summary>
/// <param name="End">Point of the centre front where the fly ends and the seam begins.</param>
public sealed record ZipFly(Piece Front, string End, Piece Facing, Piece Shield, Accessory Zip);

public static partial class ProjectEditor
{
    /// <summary>16 cm; for children a part of the rise, so that the fly fits in every size.</summary>
    public static string DefaultFlyLength(Project p) =>
        p.Audience == "kids" && p.Measurements.FirstOrDefault(m => NameLocalizer.Translate(m.Name, "en") == "rise") is { } rise ? $"{rise.Name}*0.55" : "16";

    /// <summary>
    /// Why an edge cannot take a fly, null when it can: the edge must be the centre front of a pair (on a trouser leg above the crotch
    /// point, never the side or the inseam) and must not have a zip yet.
    /// </summary>
    public static string? FlyProblem(Project p, EvaluatedPiece front, int edge)
    {
        if (edge < 0 || edge >= front.Edges.Count || !front.Source.MirroredPair || front.Edges[edge].Source.IsFold || front.Source.Placement.Region.EndsWith("back", StringComparison.Ordinal))
            return CoreText.T("A fly needs a front cut as a pair, with an edge at the centre");
        var line = front.Edges[edge].Points;
        var upper = line[0].Y < line[^1].Y ? line[0] : line[^1];
        var centre = LegOutline.Of(front) is { } leg ? leg.Centre.Contains(edge) : WaistEdge.IsNearCentre(front, upper);
        if (!centre || upper.Y > front.SeamLine.Min(q => q.Y) + 5 || Math.Abs(line[^1].Y - line[0].Y) < Math.Abs(line[^1].X - line[0].X))
            return CoreText.T("Choose the centre front edge that ends at the waist");
        return p.Accessories.Any(a => a.PieceId == front.Source.Id && a.Type == AccessoryTypes.Zipper && ZipLine(p, a) is var (a0, a1)
            && Math.Min(Geometry.Vec2.Distance(a0, upper), Geometry.Vec2.Distance(a1, upper)) < 6) ? CoreText.T("There is a zip here already") : null;
    }

    /// <summary>
    /// Adds a zip fly to a front cut as a pair: divides the centre edge where the fly ends (the seam stays below), draws the
    /// topstitching, adds the zip and drafts the facing and the shield.
    /// </summary>
    /// <param name="edge">The centre front edge that ends at the waist.</param>
    /// <param name="length">Length of the opening along that edge (formula, cm). Null = <see cref="DefaultFlyLength"/>.</param>
    /// <param name="width">Finished width of the facing (formula, cm); the topstitching runs 0.5 cm inside it.</param>
    public static ZipFly AddZipFly(Project p, string pieceIdOrName, int edge, string? length = null, string width = "4", bool step = true)
    {
        var front = GetPiece(p, pieceIdOrName);
        RequireEdge(front, edge);
        length = string.IsNullOrWhiteSpace(length) ? DefaultFlyLength(p) : length;
        RequireFormula(length, "edge length");
        RequireFormula(width, "width");
        var ev = RequireEvaluated(p, front);
        if (FlyProblem(p, ev, edge) is { } problem) throw new EditException(problem);
        var centre = front.Outline[edge];
        var line = ev.Edges[edge].Points;
        var n = front.Outline.Count;
        // the waist is at the upper end
        var atEnd = line[^1].Y < line[0].Y;
        var top = atEnd ? centre.To : centre.From;
        var waist = front.Outline[(edge + (atEnd ? 1 : n - 1)) % n];
        var across = ev.Edges.First(e => e.Source == waist).Points;
        if (waist.IsFold || Math.Abs(across[^1].Y - across[0].Y) > Math.Abs(across[^1].X - across[0].X)) throw new EditException(CoreText.T("Choose the centre front edge that ends at the waist"));
        RequireRoom(p, front, centre, length);
        RequireRoom(p, front, waist, $"({width}) + 1");

        var polish = BlockLibrary.UsesPolishNames(p);
        var stem = new Piece { Name = polish ? "rozporek" : "fly" };
        length = Named(p, stem, length, polish ? "_dł" : "_length", CoreText.T("Length of the fly from the waist"));
        width = Named(p, stem, width, polish ? "_szer" : "_width", CoreText.T("Width of the fly facing"));

        // ---- the facing repeats the centre edge and the waist of the front
        var facing = AddPiece(p, CoreText.T("Fly facing"), front.MaterialId.Length > 0 ? front.MaterialId : null, FreeId("flyfacing"));
        var of = NameInFormulas(front);
        SetPoint(p, facing.Id, "V", $"{of}.{top}.x", $"{of}.{top}.y");
        var down = CutEdge(front, centre, facing, length, atEnd, "E", "V");
        var beside = CutEdge(front, waist, facing, width, !atEnd, "W", "V");
        foreach (var h in down.Rest.Handles().Concat(beside.Rest.Handles())) HideUnusedPoint(p, facing, h);
        var (along, inwards) = Directions(facing, "V", down.Point, beside.Point);
        // 1.5 cm longer than the opening, with a rounded corner
        Set(facing, "X", $"{down.Point}.x + {along}.x*1.5", $"{down.Point}.y + {along}.y*1.5");
        Set(facing, "Y", $"{beside.Point}.x + {along}.x*{length}*0.65", $"{beside.Point}.y + {along}.y*{length}*0.65");
        Set(facing, "y1", $"Y.x + {along}.x*{length}*0.3", $"Y.y + {along}.y*{length}*0.3", true);
        Set(facing, "x1", $"X.x + {inwards}.x*{width}*0.6", $"X.y + {inwards}.y*{width}*0.6", true);
        var loop = new List<Segment>
        {
            beside.Near, down.Near, new() { From = down.Point, To = "X", Label = centre.Label },
            new() { Kind = SegmentKind.Cubic, From = "X", To = "Y", Control1 = "x1", Control2 = "y1", SeamAllowance = "0.5", Label = CoreText.T("free edge") },
            new() { From = "Y", To = beside.Point, SeamAllowance = "0.5", Label = CoreText.T("free edge") },
        };
        if (loop[0].From != beside.Point)
        {
            // the centre edge runs up to the waist: the loop goes the other way round
            loop.Reverse();
            foreach (var s in loop.Where(s => s != beside.Near && s != down.Near))
                (s.From, s.To, s.Control1, s.Control2) = (s.To, s.From, s.Control2, s.Control1);
        }
        facing.Outline = loop;
        foreach (var s in new[] { beside.Near, down.Near }) s.SeamAllowance ??= front.SeamAllowance;
        facing.SeamAllowance = "1";
        facing.Notches.Add(down.Point);
        facing.Placement.Region = "flat";
        facing.Notes = CoreText.T("Interface it. Sew it to the front that lies on top, turn it inside, then sew one tape of the zip to it.");
        Set(facing, "G1", $"V.x + {inwards}.x*{width}*0.5 + {along}.x*{length}*0.2", $"V.y + {inwards}.y*{width}*0.5 + {along}.y*{length}*0.2", true);
        Set(facing, "G2", $"V.x + {inwards}.x*{width}*0.5 + {along}.x*{length}*0.7", $"V.y + {inwards}.y*{width}*0.5 + {along}.y*{length}*0.7", true);
        facing.Grainline = ["G1", "G2"];

        var shield = ProjectTemplates.AddRectangle(p, CoreText.T("Fly shield"), $"2*{width} + 1", $"{length} + 2", FreeId("flyshield"));
        if (front.MaterialId.Length > 0) shield.MaterialId = front.MaterialId;
        Set(shield, "E", "B.x/2", "0", true);
        Set(shield, "F", "B.x/2", "C.y", true);
        AddSegment(p, shield.Id, "E", "F", isInternal: true, label: CoreText.T("fold line"));
        // beside the fold line, not on it
        foreach (var name in shield.Grainline) shield.FindPoint(name)!.X = "B.x/4";
        shield.Placement.Region = "flat";
        shield.Notes = CoreText.T("Fold it lengthwise. It lies behind the zip, on the front that lies underneath.");
        (facing.LayoutX, facing.LayoutY) = (p.Pieces.Where(x => x != facing && x != shield).Max(x => x.LayoutX) + 45, front.LayoutY);
        (shield.LayoutX, shield.LayoutY) = (facing.LayoutX + 15, front.LayoutY);

        // ---- the front: the centre edge ends at the fly
        var end = DivideFrom(p, front, centre, length, atEnd, out var upper);
        upper.Label = CoreText.T("fly");

        var place = CutEdge(front, waist, front, $"{width} - 0.5", !atEnd, "w");
        foreach (var h in place.Near.Handles().Concat(place.Rest.Handles())) HideUnusedPoint(p, front, h);
        var stitch = place.Point;
        front.FindPoint(stitch)!.IsConstruction = true;
        var (g, inner) = Directions(front, top, end, stitch);
        var (j1, j2) = (NextPointName(front, "h"), "");
        Set(front, j1, $"{stitch}.x + {g}.x*{length}*0.95", $"{stitch}.y + {g}.y*{length}*0.95", true);
        j2 = NextPointName(front, "h");
        Set(front, j2, $"{end}.x + {inner}.x*{width}*0.75", $"{end}.y + {inner}.y*{width}*0.75", true);
        AddSegment(p, front.Id, stitch, end, SegmentKind.Cubic, j1, j2, isInternal: true, label: CoreText.T("fly topstitching"));
        // the teeth lie beside the centre, under the front that laps over
        string On(string axis, string distance) => $"{top}.{axis} + {inner}.{axis}*0.8 + {g}.{axis}*{distance}";
        var zip = AddAccessory(p, AccessoryTypes.Zipper, front.Id, On("x", "1"), On("y", "1"), On("x", $"({length} - 0.5)"), On("y", $"({length} - 0.5)"),
            size: 0.6, color: "#8C8C8C", finish: "metal", name: CoreText.T("Fly zip"));
        foreach (var piece in new[] { front, facing, shield }) RequireSound(p, piece);
        var fly = new ZipFly(front, end, facing, shield, zip);
        if (step)
        {
            foreach (var piece in new[] { facing, shield }) AddInterfacingLike(p, piece);
            AddFlyStep(p, fly, front.Outline.IndexOf(centre));
        }
        return fly;

        string FreeId(string id)
        {
            var free = id;
            for (var i = 2; p.FindPiece(free) != null; i++) free = id + i;
            return free;
        }
        void Set(Piece piece, string name, string x, string y, bool construction = false) => SetPoint(p, piece.Id, name, x, y, construction ? true : null);
        // unit vectors down the fly and across it, away from the centre
        (string Along, string Inwards) Directions(Piece piece, string from, string end, string side)
        {
            string Unit(string to) => AddHidden(piece, "k", $"({to}.x - {from}.x)/hypot({to}.x - {from}.x; {to}.y - {from}.y)", $"({to}.y - {from}.y)/hypot({to}.x - {from}.x; {to}.y - {from}.y)");
            return (Unit(end), Unit(side));
        }
    }
}
