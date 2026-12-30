using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>A notion being dragged: where it snaps and what it looks like meanwhile. The project is not touched.</summary>
public sealed class NotionDrag
{
    private readonly List<Vec2> _targets;
    private readonly Vec2 _gridOrigin;

    /// <param name="grabbed">The place of the notion under the pointer: one button of a row, an end of a zip.</param>
    public NotionDrag(Project project, Accessory notion, NotionPart part, Vec2 grabbed)
    {
        (Notion, Part, Start) = (notion, part, grabbed);
        Place = new SnapPlace(grabbed);
        var piece = project.FindPiece(notion.PieceId)!;
        var points = ProjectEvaluator.EvaluatePoints(project, piece);
        var handles = ProjectEditor.CurveHandles(piece);
        _targets = [grabbed, .. piece.Points.Where(p => !p.IsHidden && !handles.Contains(p.Name) && points.ContainsKey(p.Name)).Select(p => points[p.Name]),
            .. project.Accessories.Where(a => a != notion && a.PieceId == notion.PieceId).SelectMany(a => AccessoryGeometry.Positions(project, a))];
        // its own coordinates become round when they are numbers; a formula gets a round correction
        var (x, y) = part == NotionPart.End ? (notion.X2, notion.Y2) : (notion.X, notion.Y);
        double Origin(string? formula, double at) =>
            FormulaMath.IsNumber(formula ?? "") && Math.Abs(ProjectEvaluator.EvaluateFormula(project, formula!, piece) - at) < 1e-6 ? 0 : at;
        _gridOrigin = new Vec2(Origin(x, grabbed.X), Origin(y, grabbed.Y));
    }

    public Accessory Notion { get; }
    public NotionPart Part { get; }
    public Vec2 Start { get; }
    public SnapPlace Place { get; private set; }
    public Vec2 Delta { get; private set; }

    /// <summary>See <see cref="PointDrag.MoveTo"/>.</summary>
    public void MoveTo(Vec2 offset, double reach, double grid, bool straight, bool free)
    {
        Place = new Snapper(_targets, reach, grid, _gridOrigin).Snap(Start + offset, Start, straight, free);
        Delta = new Vec2(Math.Round(Place.At.X - Start.X, 2), Math.Round(Place.At.Y - Start.Y, 2));
    }

    /// <summary>The notion where it would be if it were let go now.</summary>
    public Accessory Moved()
    {
        var copy = ProjectSerializer.CloneObject(Notion);
        ProjectEditor.Shift(copy, Delta.X, Delta.Y, Part);
        return copy;
    }
}
