using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Ways to turn a piece on the drafting table.</summary>
public enum PieceTurn { FlipHorizontal, FlipVertical, RotateRight, RotateLeft }

/// <summary>A copied piece with everything it needs, so that it can be pasted into another project too.</summary>
public sealed class PieceClip
{
    internal PieceClip(Project content, Dictionary<string, double> outside) => (Content, Outside) = (content, outside);

    /// <summary>The piece with its notions, embroidery and material, and the measurements and variables of its project.</summary>
    internal Project Content { get; }
    /// <summary>Values of the points of other pieces its formulas use, for a project that does not have those pieces.</summary>
    internal Dictionary<string, double> Outside { get; }
}

/// <summary>Whole pieces: copy, paste, turn over and round.</summary>
public static partial class ProjectEditor
{
    public static PieceClip CopyPiece(Project p, string idOrName)
    {
        var piece = GetPiece(p, idOrName);
        var content = new Project
        {
            Measurements = p.Measurements.Select(Serialization.CloneObject).ToList(),
            Variables = p.Variables.Select(Serialization.CloneObject).ToList(),
            Materials = p.Materials.Where(m => m.Id == piece.MaterialId).Select(Serialization.CloneObject).ToList(),
            Pieces = [Serialization.CloneObject(piece)],
            Accessories = p.Accessories.Where(a => a.PieceId == piece.Id).Select(Serialization.CloneObject).ToList(),
            Embroideries = p.Embroideries.Where(e => e.PieceId == piece.Id).Select(Serialization.CloneObject).ToList(),
        };
        var outside = new Dictionary<string, double>();
        Renaming.RewriteFormulas(content, f =>
        {
            foreach (var name in Expression.TryParse(f, out var e, out _) ? e!.Identifiers : new HashSet<string>())
                if (name.Split('.').Length == 3)
                    try
                    {
                        outside[name] = ProjectEvaluator.EvaluateFormula(p, name);
                    }
                    catch (ExpressionException)
                    {
                        // broken there, broken here
                    }
            return f;
        });
        return new PieceClip(content, outside);
    }

    /// <summary>
    /// Puts a copied piece beside the one it was copied from. Measurements, variables and the material it needs come along when the
    /// project does not have them.
    /// </summary>
    public static Piece PastePiece(Project p, PieceClip clip)
    {
        var content = Serialization.CloneObject(clip.Content);
        var piece = content.Pieces[0];
        var (oldId, oldName) = (piece.Id, piece.Name.Replace(" ", ""));
        var original = p.FindPiece(oldId);
        piece.Id = Piece.NewId();

        // formulas that name the piece itself mean the copy; points of pieces that are not here become numbers
        bool IsHere(string name) => p.Pieces.Any(x => x.Id == name || x.Name.Replace(" ", "") == name);
        string Adopt(string formula)
        {
            formula = Renaming.ReplacePiece(Renaming.ReplacePiece(formula, oldId, piece.Id), oldName, piece.Id);
            foreach (var (name, value) in clip.Outside)
                if (!IsHere(name.Split('.')[0])) formula = Renaming.ReplaceIdentifier(formula, name, Expression.FormatNumber(value));
            return formula;
        }
        var needed = new Queue<string>();
        string Collect(string formula)
        {
            formula = Adopt(formula);
            if (Expression.TryParse(formula, out var e, out _))
                foreach (var name in e!.Identifiers) needed.Enqueue(name);
            return formula;
        }
        Renaming.RewritePieceFormulas(content, piece, Collect);
        foreach (var a in content.Accessories)
        {
            (a.PieceId, a.Id) = (piece.Id, Guid.NewGuid().ToString("N")[..8]);
            (a.X, a.Y) = (Collect(a.X), Collect(a.Y));
            if (a.X2 != null) a.X2 = Collect(a.X2);
            if (a.Y2 != null) a.Y2 = Collect(a.Y2);
            if (a.CutLength != null) a.CutLength = Collect(a.CutLength);
        }
        while (needed.TryDequeue(out var name))
        {
            if (NameTaken(p, name)) continue;
            if (content.Measurements.FirstOrDefault(m => m.Name == name) is { } measurement) p.Measurements.Add(measurement);
            else if (content.Variables.FirstOrDefault(v => v.Name == name) is { } variable)
            {
                p.Variables.Add(variable);
                variable.Formula = Collect(variable.Formula);
            }
        }

        if (p.FindMaterial(piece.MaterialId) == null)
        {
            var material = content.Materials.FirstOrDefault();
            if (p.Materials.FirstOrDefault(m => material != null && m.Name == material.Name && m.Fabric == material.Fabric) is { } same) piece.MaterialId = same.Id;
            else if (material != null) p.Materials.Add(material);
            else piece.MaterialId = p.Materials.FirstOrDefault()?.Id ?? "";
        }
        piece.Name = FreeName(p, piece.Name);
        (piece.LayoutX, piece.LayoutY) = original == null ? (piece.LayoutX, piece.LayoutY) : (original.LayoutX, original.LayoutY);
        p.Pieces.Add(piece);
        p.Accessories.AddRange(content.Accessories);
        foreach (var e in content.Embroideries)
        {
            (e.PieceId, e.Id) = (piece.Id, Guid.NewGuid().ToString("N")[..8]);
            p.Embroideries.Add(e);
        }
        PlaceFreely(p, piece);
        return piece;
    }

    [GeneratedRegex(@"\s*\((\d+)\)$")]
    private static partial Regex CopyNumber();

    /// <summary>The name itself when nobody has it, otherwise "Front (2)", "Front (3)"…</summary>
    private static string FreeName(Project p, string name)
    {
        var stem = CopyNumber().Replace(name, "");
        for (var n = 2; p.Pieces.Any(x => x.Name == name); n++) name = $"{stem} ({n})";
        return name;
    }

    /// <summary>Runs an edit that makes pieces and lays the new ones out where nothing else lies.</summary>
    public static T WithNewPiecesPlaced<T>(Project p, Func<T> make)
    {
        var known = p.Pieces.ToHashSet();
        var result = make();
        foreach (var piece in p.Pieces.Where(x => !known.Contains(x)).ToList()) PlaceFreely(p, piece);
        return result;
    }

    /// <summary>Moves a piece to the right until it does not lie on another.</summary>
    private static void PlaceFreely(Project p, Piece piece)
    {
        const double gap = 3;
        var ev = ProjectEvaluator.Evaluate(p);
        if (ev.Piece(piece.Id) is not { Points.Count: > 0 } made) return;
        var own = made.Bounds;
        var others = ev.Pieces.Where(x => x != made && x.Points.Count > 0)
            .Select(x => new Rect(x.Bounds.X + x.Source.LayoutX, x.Bounds.Y + x.Source.LayoutY, x.Bounds.Width, x.Bounds.Height)).OrderBy(r => r.X).ToList();
        foreach (var other in others)
        {
            var at = new Rect(own.X + piece.LayoutX, own.Y + piece.LayoutY, own.Width, own.Height);
            if (at.X < other.Right && other.X < at.Right && at.Y < other.Bottom && other.Y < at.Bottom)
                piece.LayoutX = Math.Round(other.Right + gap - own.X, 1);
        }
    }

    /// <summary>
    /// Turns a piece over or by a quarter, in place on the table. The formulas are rewritten, so that it still follows every size,
    /// and so are the formulas of other pieces that use its points.
    /// </summary>
    public static void TurnPiece(Project p, string idOrName, PieceTurn turn)
    {
        var piece = GetPiece(p, idOrName);
        var before = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!.Bounds.Center;
        foreach (var pt in piece.Points)
        {
            RequireFormula(pt.X, $"{pt.Name}.x");
            RequireFormula(pt.Y, $"{pt.Name}.y");
        }
        // where the new coordinates come from, and what the old ones are called now
        ((char Axis, int Sign) x, (char Axis, int Sign) y) = turn switch
        {
            PieceTurn.FlipHorizontal => (('x', -1), ('y', 1)),
            PieceTurn.FlipVertical => (('x', 1), ('y', -1)),
            PieceTurn.RotateRight => (('y', -1), ('x', 1)),
            _ => (('y', 1), ('x', -1)),
        };
        Vec2 Turn(Vec2 v) => new(x.Sign * (x.Axis == 'x' ? v.X : v.Y), y.Sign * (y.Axis == 'x' ? v.X : v.Y));

        var name = piece.Name.Replace(" ", "");
        bool Means(string owner) => owner == piece.Id || owner == name && p.FindPiece(owner) == null && p.Pieces.First(z => z.Name.Replace(" ", "") == owner) == piece;
        (string, int)? Map(string id, bool inside)
        {
            var parts = id.Split('.');
            if (parts.Length == 3 ? !Means(parts[0]) : parts.Length != 2 || !inside) return null;
            var axis = parts[^1].ToLowerInvariant();
            if (axis is not ("x" or "y") || piece.FindPoint(parts[^2]) == null) return null;
            var (now, sign) = x.Axis == axis[0] ? ("x", x.Sign) : ("y", y.Sign);
            return now == axis && sign > 0 ? null : (string.Join('.', parts[..^1]) + "." + now, sign);
        }
        var own = new AxisRewriter(id => Map(id, inside: true));
        var others = new AxisRewriter(id => Map(id, inside: false));
        string Safely(AxisRewriter rewriter, string formula) => Expression.TryParse(formula, out _, out _) ? rewriter.Rewrite(formula) : formula;

        (string, string) Coordinates(string oldX, string oldY) =>
            (own.Rewrite(x.Axis == 'x' ? oldX : oldY, x.Sign), own.Rewrite(y.Axis == 'x' ? oldX : oldY, y.Sign));

        var notions = p.Accessories.Where(a => a.PieceId == piece.Id).ToList();
        foreach (var a in notions)
        {
            RequireFormula(a.X, "x");
            RequireFormula(a.Y, "y");
            (a.X, a.Y) = Coordinates(a.X, a.Y);
            if (a.X2 == null || a.Y2 == null) continue;
            RequireFormula(a.X2, "x2");
            RequireFormula(a.Y2, "y2");
            (a.X2, a.Y2) = Coordinates(a.X2, a.Y2);
        }
        foreach (var pt in piece.Points) (pt.X, pt.Y) = Coordinates(pt.X, pt.Y);
        piece.SeamAllowance = Safely(own, piece.SeamAllowance);
        foreach (var s in piece.Outline.Where(s => s.SeamAllowance != null)) s.SeamAllowance = Safely(own, s.SeamAllowance!);
        foreach (var v in p.Variables) v.Formula = Safely(others, v.Formula);
        foreach (var s in p.Seams.Where(s => s.Ease != null && !s.Ease.TrimEnd().EndsWith('%'))) s.Ease = Safely(others, s.Ease!);
        foreach (var other in p.Pieces.Where(z => z != piece)) Renaming.RewritePieceFormulas(p, other, f => Safely(others, f));

        foreach (var stroke in p.Embroideries.Where(e => e.PieceId == piece.Id).SelectMany(e => e.Strokes))
            for (var i = 0; i + 1 < stroke.Points.Count; i += 2)
                (stroke.Points[i], stroke.Points[i + 1]) = Turn(new Vec2(stroke.Points[i], stroke.Points[i + 1]));
        foreach (var mark in p.Instructions.SelectMany(s => s.Figures).SelectMany(f => f.Marks).Where(m => m.PieceId == piece.Id))
        {
            (mark.X, mark.Y) = Turn(new Vec2(mark.X, mark.Y));
            (mark.X2, mark.Y2) = Turn(new Vec2(mark.X2, mark.Y2));
        }

        var shift = before - ProjectEvaluator.Evaluate(p).Piece(piece.Id)!.Bounds.Center;
        piece.LayoutX = Math.Round(piece.LayoutX + shift.X, 2);
        piece.LayoutY = Math.Round(piece.LayoutY + shift.Y, 2);
    }
}
