using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>What <see cref="ProjectEditor.MakeBack"/> made.</summary>
/// <param name="Seams">Seams added between front and back.</param>
/// <param name="NeckRaised">The back got its own, higher neckline.</param>
/// <param name="Note">What is left to do by hand, if anything.</param>
public sealed record BackMade(Piece Piece, IReadOnlyList<Seam> Seams, bool NeckRaised, string? Note);

/// <summary>A back drafted from its front.</summary>
public static partial class ProjectEditor
{
    private static readonly (string Front, string Back)[] BackWords =
        [("Przodu", "Tyłu"), ("przodu", "tyłu"), ("Przód", "Tył"), ("przód", "tył"), ("Front", "Back"), ("front", "back")];

    /// <summary>
    /// Makes the back of a front (a trouser front too). Its points are references to those of the front, so side, shoulder and hem stay equal in
    /// every size and after every change of the front; a point of the back that is dragged keeps its distance. The neckline of
    /// a bodice is drawn anew, 2 cm deep. Shoulders and sides (of trousers also the inseam and the crotch) are sewn.
    /// </summary>
    public static BackMade MakeBack(Project p, string frontIdOrName, string? name = null)
    {
        var front = GetPiece(p, frontIdOrName);
        if (p.IsObject || front.Placement.Region is not ("front" or "leg-front")) throw new EditException(CoreText.T("Choose a front: the piece must be marked as the front or a trouser front"));
        var made = RequireEvaluated(p, front);
        var isFront = front.Placement.Region == "front";
        var shape = PieceShape.Of(made, Chest(p)) ?? throw new EditException(CoreText.T("Close the outline of the piece first"));
        if (string.IsNullOrWhiteSpace(name))
        {
            var word = BackWords.FirstOrDefault(w => front.Name.Contains(w.Front, StringComparison.Ordinal));
            name = word.Front == null ? $"{front.Name} – {CoreText.T("back")}" : front.Name.Replace(word.Front, word.Back);
        }
        var back = DuplicatePiece(p, front.Id, FreeName(p, name));
        // buttons, pockets and embroidery belong to the front
        p.Accessories.RemoveAll(a => a.PieceId == back.Id);
        p.Embroideries.RemoveAll(e => e.PieceId == back.Id);
        back.Notes = "";
        back.Placement.Region = isFront ? "back" : "leg-back";
        // a trouser front has neither shoulders nor a neckline, whatever it looks like
        var bodice = isFront && shape.IsBodice;
        var of = ReadableName(p, front);
        foreach (var point in back.Points) (point.X, point.Y) = ($"{of}.{point.Name}.x", $"{of}.{point.Name}.y");
        foreach (var s in back.Outline.Concat(back.InternalLines))
            foreach (var (a, b) in BackWords) s.Label = s.Label.Replace(a, b);
        if (isFront)
            foreach (var line in back.InternalLines.Where(l => bodice || !Darts.Find(made).Any(d => new[] { l.From, l.To }.Contains(d.Tip))).ToList()) RemoveInternalLine(p, back, line);

        var raised = bodice && RaiseNeck(p, back, shape);
        var note = !isFront ? CoreText.T("The seat needs more room than the front: move the crotch point of the back out by 3–5 cm")
            : bodice && !raised ? CoreText.T("The neckline has several edges, so it was copied: raise it at the back by hand") : null;

        var seams = new List<Seam>();
        void Sew(IEnumerable<int> edges, Piece a, Piece b, string title)
        {
            var free = edges.Where(e => !p.Seams.Any(s => s.AllEdges().Any(x => x == (a.Id, e) || x == (b.Id, e)))).ToList();
            if (free.Count == 0) return;
            if (a == b)
            {
                foreach (var e in free) seams.Add(AddSeam(p, a.Id, e, a.Id, e, name: CoreText.T(title)));
                return;
            }
            var seam = AddSeam(p, a.Id, free[0], b.Id, free[0], name: CoreText.T(title));
            seam.SetEdges(free.Select(e => (a.Id, e)).ToList(), free.Select(e => (b.Id, e)).ToList());
            seams.Add(seam);
        }
        if (bodice)
        {
            Sew([shape.ShoulderEdge], front, back, "Shoulder seams");
            Sew(shape.SideEdges, front, back, "Side seams");
        }
        else if (isFront) Sew(shape.PanelSide().Where(e => !front.Outline[e].IsFold), front, back, "Side seams");
        else if ((LegOutline.Of(made) ?? LegOutline.Of(made, shallow: true)) is var (centre, inseam))
        {
            var sides = Enumerable.Range(0, made.Edges.Count).Where(i => !centre.Contains(i) && !inseam.Contains(i) && made.Edges[i].Points is var q && Math.Abs(q[^1].Y - q[0].Y) > Math.Abs(q[^1].X - q[0].X));
            Sew(sides, front, back, "Side seams");
            Sew(inseam.Order(), front, back, "Inseams");
            Sew(centre.Order(), front, front, "Front crotch seam");
            Sew(centre.Order(), back, back, "Back crotch seam");
        }
        RequireSound(p, back);
        PlaceFreely(p, back);
        return new BackMade(back, seams, raised, note);
    }

    /// <summary>One curve from the centre to the neck point, 2 cm deep; false when the neckline has several edges.</summary>
    private static bool RaiseNeck(Project p, Piece back, PieceShape shape)
    {
        if (shape.NeckEdges.Count != 1) return false;
        var edge = back.Outline[shape.NeckEdges[0]];
        var (centre, neck) = (shape.CentreTop!, shape.Neck!);
        var old = edge.Handles().ToList();
        back.FindPoint(centre)!.Y = $"{neck}.y + 2";
        string Handle(string x, string y)
        {
            var name = NextPointName(back, "h");
            SetPoint(p, back.Id, name, x, y, construction: true);
            return name;
        }
        // level at the fold, so that the opened neckline has no point in the middle
        var one = Handle($"{centre}.x + ({neck}.x - {centre}.x)*0.6", $"{centre}.y");
        var two = Handle($"{centre}.x + ({neck}.x - {centre}.x)*0.92", $"{neck}.y + 1.2");
        edge.Kind = SegmentKind.Cubic;
        (edge.Control1, edge.Control2) = edge.From == centre ? (one, two) : (two, one);
        foreach (var name in old)
            if (!IsPointReferenced(p, back, name)) back.Points.RemoveAll(x => x.Name == name);
        return true;
    }
}
