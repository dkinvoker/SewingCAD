using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>How the lower edge of a shape piece ends.</summary>
public enum ShapeBottom { Straight, Pointed, Rounded }

/// <summary>A simple piece given by its finished size: pocket, flap, tab, yoke, bag panel.</summary>
/// <param name="Width">Finished width (formula, cm), also when only half is drawn.</param>
/// <param name="Height">Finished height including the point (formula, cm).</param>
public sealed record ShapeSpec(string Width, string Height)
{
    public ShapeBottom Bottom { get; init; }
    /// <summary>Height of the point or radius of the corners (formula, cm).</summary>
    public string BottomSize { get; init; } = "3";
    /// <summary>Draw only half of the piece, with its left edge on the fold.</summary>
    public bool HalfOnFold { get; init; }
    /// <summary>Width and height become variables of the project, to be changed in one place and used by other pieces.</summary>
    public bool NamedVariables { get; init; } = true;
}

public static partial class ProjectEditor
{
    /// <summary>How far a handle reaches so that a cubic curve looks like a quarter of a circle.</summary>
    private const string RoundHandle = "0.5523";

    /// <summary>Adds a piece of a simple shape. All its points follow the width and the height.</summary>
    public static Piece AddShape(Project p, string name, ShapeSpec spec, string? materialId = null, string? id = null)
    {
        double Size(string formula, string what, double max)
        {
            RequireFormula(formula, CoreText.T(what));
            var v = ProjectEvaluator.EvaluateFormula(p, formula);
            if (!(v > 0 && v <= max)) throw new EditException(CoreText.F("The {0} of the piece must be between 0 and {1} cm", CoreText.T(what), Expression.FormatNumber(max)));
            return v;
        }
        var (w, h) = (Size(spec.Width, "width", 1000), Size(spec.Height, "height", 1000));
        if (spec.Bottom == ShapeBottom.Pointed) Size(spec.BottomSize, "height of the point", h);
        if (spec.Bottom == ShapeBottom.Rounded) Size(spec.BottomSize, "radius of the corners", Math.Min(w / 2, h));

        var piece = AddPiece(p, name, materialId, id);
        var polish = BlockLibrary.UsesPolishNames(p);
        var width = spec.NamedVariables ? Named(p, piece, spec.Width, polish ? "_szer" : "_width", CoreText.F("Width of {0}", name)) : Factor(spec.Width);
        var height = spec.NamedVariables ? Named(p, piece, spec.Height, polish ? "_wys" : "_height", CoreText.F("Height of {0}", name)) : spec.Height;

        void Point(string n, string x, string y, bool handle = false) => SetPoint(p, piece.Id, n, x, y, handle ? true : null);
        void Edge(string from, string to, bool fold = false) => AddSegment(p, piece.Id, from, to, fold: fold);
        void Corner(string from, string to, string c1, string c2) => AddSegment(p, piece.Id, from, to, SegmentKind.Cubic, c1, c2);

        var half = spec.HalfOnFold;
        Point("A", "0", "0");
        Point("B", half ? $"{width}/2" : spec.NamedVariables ? width : spec.Width, "0");
        Edge("A", "B");
        switch (spec.Bottom)
        {
            case ShapeBottom.Straight:
                Point("C", "B.x", height);
                Point("D", "0", "C.y");
                Edge("B", "C");
                Edge("C", "D");
                Edge("D", "A", half);
                break;
            case ShapeBottom.Pointed:
                Point("P", half ? "0" : "B.x/2", height);
                Point("C", "B.x", $"P.y - {Factor(spec.BottomSize)}");
                Edge("B", "C");
                Edge("C", "P");
                if (half) Edge("P", "A", true);
                else
                {
                    Point("D", "0", "C.y");
                    Edge("P", "D");
                    Edge("D", "A");
                }
                break;
            case ShapeBottom.Rounded:
                // the radius is C2.y - C1.y; the other corner is the mirror image
                Point("C2", $"B.x - {Factor(spec.BottomSize)}", height);
                Point("C1", "B.x", "C2.y - (B.x - C2.x)");
                Point("h1", "B.x", $"C1.y + (C2.y - C1.y)*{RoundHandle}", handle: true);
                Point("h2", $"C2.x + (B.x - C2.x)*{RoundHandle}", "C2.y", handle: true);
                Edge("B", "C1");
                Corner("C1", "C2", "h1", "h2");
                if (half)
                {
                    Point("D", "0", "C2.y");
                    Edge("C2", "D");
                    Edge("D", "A", true);
                }
                else
                {
                    Point("D1", "B.x - C2.x", "C2.y");
                    Point("D2", "0", "C1.y");
                    Point("h3", "B.x - h2.x", "C2.y", handle: true);
                    Point("h4", "0", "h1.y", handle: true);
                    Edge("C2", "D1");
                    Corner("D1", "D2", "h3", "h4");
                    Edge("D2", "A");
                }
                break;
        }
        // rounding by exactly half the width leaves an edge without length
        var points = ProjectEvaluator.EvaluatePoints(p, piece);
        foreach (var empty in piece.Outline.Where(s => Geometry.Vec2.Distance(points[s.From], points[s.To]) < 1e-6).ToList())
        {
            var i = piece.Outline.IndexOf(empty);
            piece.Outline[(i + piece.Outline.Count - 1) % piece.Outline.Count].To = empty.To;
            piece.Outline.Remove(empty);
            if (!IsPointReferenced(p, piece, empty.From)) piece.Points.RemoveAll(x => x.Name == empty.From);
            else piece.FindPoint(empty.From)!.IsConstruction = true;
        }

        var bottom = spec.Bottom switch { ShapeBottom.Pointed => "C.y", ShapeBottom.Rounded => "C1.y", _ => "C.y" };
        Point("G1", "B.x/2", $"{bottom}*0.2", handle: true);
        Point("G2", "B.x/2", $"{bottom}*0.8", handle: true);
        piece.Grainline.AddRange(["G1", "G2"]);
        piece.CutOnFold = half;
        return piece;
    }

    /// <summary>The piece <see cref="AddShape"/> would make, or null when the sizes do not make a piece. The project stays as it is.</summary>
    public static EvaluatedPiece? PreviewShape(Project p, ShapeSpec spec)
    {
        try
        {
            var copy = new Project { Measurements = p.Measurements, Variables = p.Variables, Profiles = p.Profiles, ActiveProfile = p.ActiveProfile, Pieces = [.. p.Pieces] };
            var piece = AddShape(copy, "?", spec with { NamedVariables = false });
            return ProjectEvaluator.Evaluate(copy).Piece(piece.Id);
        }
        catch (Exception ex) when (ex is EditException or ExpressionException)
        {
            return null;
        }
    }

    /// <summary>A formula that can be multiplied, divided or subtracted.</summary>
    private static string Factor(string formula)
    {
        formula = formula.Trim();
        return FormulaMath.IsNumber(formula) || IsValidName(formula) ? formula : $"({formula})";
    }

    /// <summary>A variable for the formula, named after the piece; the name of an existing value is used as it is.</summary>
    private static string Named(Project p, Piece piece, string formula, string suffix, string description)
    {
        formula = formula.Trim();
        if (NameTaken(p, formula)) return formula;
        var stem = new string(piece.Name.Normalize().Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        stem = stem.Length == 0 || !char.IsLetter(stem[0]) ? "p" + stem : char.ToLowerInvariant(stem[0]) + stem[1..];
        var name = stem + suffix;
        for (var i = 2; NameTaken(p, name); i++) name = $"{stem}{suffix}{i}";
        SetVariable(p, name, formula, description);
        return name;
    }
}
