using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>
/// Points of a piece being dragged: where they snap and what the pattern looks like meanwhile. The project is not touched;
/// <see cref="Preview"/> makes the same edit on a copy that <see cref="ProjectEditor.DragPoints"/> makes at the end.
/// </summary>
public sealed class PointDrag
{
    private readonly Project _project;
    private readonly IReadOnlyCollection<string> _names;
    private readonly List<Vec2> _targets;
    private readonly Vec2 _gridOrigin;
    private readonly Vec2? _slide;
    private (Vec2 Delta, bool Break, EvaluatedProject? Result)? _last;

    /// <param name="primary">The point held by the pointer.</param>
    public PointDrag(Project project, string pieceId, IReadOnlyCollection<string> names, string primary)
    {
        _project = project;
        _names = names;
        PieceId = pieceId;
        Primary = primary;
        var piece = project.FindPiece(pieceId)!;
        var points = ProjectEvaluator.EvaluatePoints(project, piece);
        Start = points.GetValueOrDefault(primary);
        _slide = ProjectEditor.FoldSlide(piece, points, names);

        // points that come along are nothing to line up with
        var moved = Preview(new Vec2(1.37, 1.73))?.Piece(pieceId)?.Points ?? points;
        var handles = ProjectEditor.CurveHandles(piece);
        _targets = [Start, .. piece.Points
            .Where(p => !names.Contains(p.Name) && !p.IsHidden && !handles.Contains(p.Name) && points.ContainsKey(p.Name))
            .Where(p => moved.TryGetValue(p.Name, out var v) && Vec2.Distance(v, points[p.Name]) < 1e-6)
            .Select(p => points[p.Name])];

        // a number becomes round; a formula gets a round correction
        var point = piece.FindPoint(primary);
        double Origin(string? formula, double start) => FormulaMath.IsNumber(formula ?? "") ? 0 : start;
        _gridOrigin = new Vec2(Origin(point?.X, Start.X), Origin(point?.Y, Start.Y));
    }

    public string PieceId { get; }
    public string Primary { get; }
    public bool Holds(string point) => _names.Contains(point);
    /// <summary>Where the held point was.</summary>
    public Vec2 Start { get; }
    /// <summary>Where the held point is now.</summary>
    public SnapPlace Place { get; private set; }
    public Vec2 Delta { get; private set; }
    /// <summary>The points are kept on the line of the fold.</summary>
    public bool KeptOnFold { get; private set; }

    /// <param name="offset">How far the pointer has moved (cm).</param>
    /// <param name="reach">See <see cref="Snapper"/>.</param>
    /// <param name="offFold">Let an end of the fold leave its line.</param>
    public void MoveTo(Vec2 offset, double reach, double grid, bool straight, bool free, bool offFold = false)
    {
        var snapper = new Snapper(_targets, reach, grid, _gridOrigin);
        KeptOnFold = _slide != null && !offFold;
        Place = KeptOnFold ? snapper.SnapAlong(Start + offset, Start, _slide!.Value, free) : snapper.Snap(Start + offset, Start, straight, free);
        Delta = new Vec2(Math.Round(Place.At.X - Start.X, 2), Math.Round(Place.At.Y - Start.Y, 2));
    }

    /// <summary>The pattern as it would be now; null when it cannot be calculated. Repeated calls cost nothing.</summary>
    public EvaluatedProject? Current(bool breakHandles = false)
    {
        if (_last is { } last && last.Delta == Delta && last.Break == breakHandles) return last.Result;
        var result = Preview(Delta, breakHandles);
        _last = (Delta, breakHandles, result);
        return result;
    }

    private EvaluatedProject? Preview(Vec2 delta, bool breakHandles = false)
    {
        try
        {
            var copy = ProjectEditor.CopyForPreview(_project, PieceId);
            ProjectEditor.DragPoints(copy, PieceId, _names, delta.X, delta.Y, breakHandles);
            return ProjectEvaluator.Evaluate(copy);
        }
        catch (Exception ex) when (ex is EditException or ExpressionException)
        {
            return null;
        }
    }
}
