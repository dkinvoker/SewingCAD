using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>Computes accessory positions in piece coordinates.</summary>
public static class AccessoryGeometry
{
    public static List<Vec2> Positions(Project project, Accessory acc)
    {
        var piece = project.FindPiece(acc.PieceId);
        var result = new List<Vec2>();
        if (piece == null) return result;
        try
        {
            var a = new Vec2(Eval(project, piece, acc.X), Eval(project, piece, acc.Y));
            if (acc.X2 != null && acc.Y2 != null && acc.Count > 1)
            {
                var b = new Vec2(Eval(project, piece, acc.X2), Eval(project, piece, acc.Y2));
                for (var i = 0; i < acc.Count; i++) result.Add(Vec2.Lerp(a, b, i / (double)(acc.Count - 1)));
            }
            else result.Add(a);
        }
        catch (ExpressionException)
        {
            // invalid formula: nothing to draw
        }
        return result;
    }

    public static (Vec2 A, Vec2 B)? Line(Project project, Accessory acc)
    {
        var piece = project.FindPiece(acc.PieceId);
        if (piece == null || acc.X2 == null || acc.Y2 == null) return null;
        try
        {
            return (new Vec2(Eval(project, piece, acc.X), Eval(project, piece, acc.Y)),
                new Vec2(Eval(project, piece, acc.X2), Eval(project, piece, acc.Y2)));
        }
        catch (ExpressionException)
        {
            return null;
        }
    }

    private static double Eval(Project project, Piece piece, string formula) =>
        ProjectEvaluator.EvaluateFormula(project, formula, piece);
}
