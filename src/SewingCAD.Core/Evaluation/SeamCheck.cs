using SewingCAD.Core.Expressions;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>Lengths of the two sides of a seam (cm, darts closed). With <see cref="Whole"/> the lengths are of the whole
/// garment (a band around it), otherwise of one half.</summary>
public sealed record SeamLengths(double A, double B, double Ease, bool Whole, string? Error = null)
{
    /// <summary>The error is a consequence of another formula that is reported on its own.</summary>
    public bool ErrorIsDerived { get; init; }
    /// <summary>Difference that is not intended.</summary>
    public double Excess => A - B - Ease;
    public bool Ok => Error == null && Math.Abs(Excess) <= Tolerance;
    /// <summary>0.5 cm, or 1 % on long seams: what disappears when pinning.</summary>
    public double Tolerance => Math.Max(0.5, 0.01 * Math.Max(A, B));
}

/// <summary>An edge against what it is sewn to (cm). <see cref="Own"/> may be more than the edge: its seam can have several edges a side
/// and be measured around the whole garment.</summary>
public sealed record PartnerLength(string Partner, double Own, double Other, bool Fits)
{
    public double Difference => Own - Other;
}

/// <summary>Compares the sides of seams, counting fold halves, mirrored pairs and darts.</summary>
public static class SeamCheck
{
    public static SeamLengths Measure(EvaluatedProject ev, Seam seam)
    {
        var a = Side(ev, seam.SideA(), out var error);
        var b = Side(ev, seam.SideB(), out var errorB);
        error ??= errorB;
        if (error != null) return new SeamLengths(0, 0, 0, false, error);

        double lenA, lenB;
        bool whole;
        if (seam.PieceA == seam.PieceB && a.Count == 1 && b.Count == 1)
        {
            (lenA, lenB, whole) = (a[0].Length, b[0].Length, false);
        }
        else if (a.Concat(b).All(e => e.Copies == Copies.Pair))
        {
            // the same seam on the left and on the right
            (lenA, lenB, whole) = (a.Sum(e => e.Length), b.Sum(e => e.Length), false);
        }
        else
        {
            // "cut 2" without "mirrored pair" may mean one per side (cuffs) or two layers (a collar): take what fits
            var best = (A: 0.0, B: 0.0, D: double.MaxValue);
            foreach (var ka in Options(a))
            foreach (var kb in Options(b))
            {
                double la = Total(a, ka), lb = Total(b, kb), d = Math.Abs(la - lb) / Math.Max(1e-6, Math.Max(la, lb));
                if (d < best.D) best = (la, lb, d);
            }
            (lenA, lenB, whole) = (best.A, best.B, true);
            // one cuff per sleeve: report a single one
            if (a.Concat(b).All(e => e.Copies != Copies.One) && a.Any(e => e.Copies == Copies.Pair) == b.Any(e => e.Copies == Copies.Many))
                if (Math.Abs(lenA - Total(a, 2)) < 1e-9 && Math.Abs(lenB - Total(b, 2)) < 1e-9)
                    (lenA, lenB, whole) = (lenA / 2, lenB / 2, false);
        }

        double ease = 0;
        if (!string.IsNullOrWhiteSpace(seam.Ease))
        {
            var text = seam.Ease.Trim();
            var percent = text.EndsWith('%');
            try
            {
                ease = ProjectEvaluator.EvaluateFormula(ev.Source, percent ? text[..^1] : text, measurementOverrides: ev.Overrides);
                if (percent) ease = ease / 100 * lenB;
            }
            catch (ExpressionException ex)
            {
                return new SeamLengths(lenA, lenB, 0, whole, ex.Message) { ErrorIsDerived = ex.Origin != null };
            }
        }
        return new SeamLengths(lenA, lenB, ease, whole);
    }

    /// <summary>What the other side of the seam of an edge measures; null when it is not sewn, or only to its mirror image.</summary>
    public static PartnerLength? Partner(EvaluatedProject ev, string pieceId, int edge)
    {
        if (ev.Source.Seams.FirstOrDefault(s => !s.IsSelfSeam() && s.AllEdges().Contains((pieceId, edge))) is not { } seam) return null;
        var m = Measure(ev, seam);
        if (m.Error != null) return null;
        var isA = seam.SideA().Contains((pieceId, edge));
        var others = (isA ? seam.SideB() : seam.SideA()).Select(e => ev.Piece(e.Piece)?.Source).OfType<Piece>().Distinct().ToList();
        // two edges of one piece: its name would say nothing
        var name = others is [var only] && only.Id == pieceId && (isA ? seam.EdgeB : seam.EdgeA) is var i && i < only.Outline.Count
            ? $"{only.Outline[i].From}–{only.Outline[i].To}" : string.Join(" + ", others.Select(o => o.Name));
        return isA ? new PartnerLength(name, m.A, m.B, m.Ok) : new PartnerLength(name, m.B, m.A, m.Ok);
    }

    private enum Copies { One, Pair, Many }

    private static int[] Options(List<(double Length, Copies Copies)> side) => side.Any(e => e.Copies == Copies.Many) ? [1, 2] : [1];

    private static double Total(List<(double Length, Copies Copies)> side, int many) =>
        side.Sum(e => e.Length * e.Copies switch { Copies.Pair => 2, Copies.Many => many, _ => 1 });

    private static List<(double Length, Copies Copies)> Side(EvaluatedProject ev, IEnumerable<(string Piece, int Edge)> edges, out string? error)
    {
        error = null;
        var list = new List<(double, Copies)>();
        foreach (var (id, edge) in edges)
        {
            var piece = ev.Piece(id);
            if (piece == null || edge < 0 || edge >= piece.Source.Outline.Count)
            {
                error = CoreText.T("The seam refers to an edge that no longer exists");
                return list;
            }
            var evaluated = piece.Edges.FindIndex(e => e.Source == piece.Source.Outline[edge]);
            if (evaluated < 0)
            {
                error = CoreText.F("{0} edge {1}", piece.Source.Name, edge + 1);
                return list;
            }
            var src = piece.Source;
            var copies = src.MirroredPair || src.CutOnFold || src.Outline.Any(s => s.IsFold) ? Copies.Pair : src.CutCount > 1 ? Copies.Many : Copies.One;
            list.Add((Darts.SewnLength(piece, evaluated), copies));
        }
        return list;
    }
}
