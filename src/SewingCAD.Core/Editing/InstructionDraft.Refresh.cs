using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Titles of the steps that a change of the instructions added, rewrote and removed.</summary>
public sealed record InstructionChanges(IReadOnlyList<InstructionStep> Added, IReadOnlyList<InstructionStep> Updated, IReadOnlyList<InstructionStep> Removed);

/// <summary>Steps the program wrote and nobody has edited follow the project.</summary>
public static partial class InstructionDraft
{
    private const string OtherPiecesEn = "No seam in the project joins these pieces yet. Describe here how they are sewn on: ";
    private const string OtherPiecesPl = "Tych elementów nie łączy jeszcze żaden szew w projekcie. Opisz tutaj, jak je przyszyć: ";

    /// <summary>What <paramref name="change"/> does to the instructions.</summary>
    public static InstructionChanges Track(Project p, Action change)
    {
        var before = p.Instructions.Select(s => (Step: s, s.Body)).ToList();
        change();
        return new InstructionChanges(
            [.. p.Instructions.Where(s => before.All(b => b.Step != s))],
            [.. before.Where(b => b.Step.Body != b.Body && p.Instructions.Contains(b.Step)).Select(b => b.Step)],
            [.. before.Select(b => b.Step).Where(s => !p.Instructions.Contains(s))]);
    }

    /// <summary>Tells later whether a text is still the one the program wrote.</summary>
    internal static string Signature(string body) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body.Replace("\r\n", "\n").TrimEnd())))[..8].ToLowerInvariant();

    private static List<InstructionStep> Signed(List<InstructionStep> steps)
    {
        foreach (var step in steps.Where(s => FollowsTheProject(s.Role))) step.Drafted = Signature(step.Body);
        return steps;
    }

    private static bool FollowsTheProject(string? role) => role is StepRoles.OtherPieces or StepRoles.Notions or StepRoles.Finishing;

    // files of older versions have no signature; this text only stands in the draft
    private static bool IsUntouched(InstructionStep s) => s.Drafted != null ? s.Drafted == Signature(s.Body)
        : s.Role == StepRoles.OtherPieces && Regex.IsMatch(s.Body, $@"^({Regex.Escape(OtherPiecesEn)}|{Regex.Escape(OtherPiecesPl)})[^\n]*\.\s*$");

    private static bool IsInPolish(InstructionStep s) =>
        Regex.IsMatch(s.Body, @"^(Tych elementów|Przyszyj w oznaczonych|1\. (Podklej|Zszyj))|Obetnij końce nitek", RegexOptions.CultureInvariant);

    /// <summary>
    /// Rewrites the lists of loose pieces, notions and hems that nobody has edited, in their own language, and removes those with
    /// nothing left to say. Returns the steps that are missing.
    /// </summary>
    private static List<InstructionStep> Refresh(Project p, bool pl)
    {
        var before = p.Instructions.ToList();
        var old = before.Where(s => FollowsTheProject(s.Role) && IsUntouched(s)).ToList();
        p.Instructions.RemoveAll(old.Contains);
        var finishing = old.Any(s => s.Role == StepRoles.Finishing);
        var missing = Create(p, pl, finishing);
        var gone = new List<InstructionStep>();
        foreach (var group in old.GroupBy(s => s.Role))
        {
            var step = group.First();
            var now = (IsInPolish(step) == pl ? missing : Create(p, !pl, finishing)).FirstOrDefault(s => s.Role == group.Key);
            missing.RemoveAll(s => s.Role == group.Key);
            if (now == null)
            {
                // steps of the author hem now; what else the finishing says stays true
                if (group.Key != StepRoles.Finishing) gone.AddRange(group);
                continue;
            }
            gone.AddRange(group.Skip(1));
            if (step.Body == now.Body) continue;
            (step.Body, step.Drafted) = (now.Body, now.Drafted);
            if (group.Key != StepRoles.OtherPieces) continue;
            step.Pieces = now.Pieces;
            if (step.Figures.Count == 1) step.Figures = now.Figures;
        }
        p.Instructions.Clear();
        p.Instructions.AddRange(before.Except(gone));
        return missing;
    }

    /// <summary>The steps of the waistband assistant quote its height and overlap: after a change of these the numbers follow.</summary>
    private static void RefreshWaistbands(Project p)
    {
        var steps = p.Instructions.Where(s => s.Role == StepRoles.Waistband).ToList();
        if (steps.Count == 0) return;
        var ev = ProjectEvaluator.Evaluate(p);
        foreach (var step in steps)
        {
            using var _ = CoreText.Use(IsInPolish(step) ? "pl" : "en");
            var opening = Enum.GetValues<WaistbandOpening>().Where(o => ProjectEditor.WaistbandPlace(o) is { Length: > 0 } place && step.Body.Contains(place, StringComparison.Ordinal))
                .Select(o => (WaistbandOpening?)o).FirstOrDefault();
            if (step.Seams.Select(id => p.Seams.Find(s => s.Id == id)).OfType<Seam>().Select(s => BandStep(p, ev, s, opening)).FirstOrDefault(s => s != null) is not { } now) continue;
            static string WithoutSizes(string text) => Regex.Replace(text, @"\d+([.,]\d+)? cm", "cm").Replace("\r\n", "\n").TrimEnd();
            if (step.Drafted == null ? WithoutSizes(step.Body) == WithoutSizes(now.Body) : IsUntouched(step)) (step.Body, step.Drafted) = (now.Body, now.Drafted);
        }
    }

    /// <summary>The step of the waistband assistant suits every folded band sewn round a waist; null for other seams.</summary>
    private static InstructionStep? BandStep(Project p, EvaluatedProject ev, Seam seam, WaistbandOpening? opening = null)
    {
        var ids = seam.AllEdges().Select(e => e.Piece).Distinct().ToList();
        var band = ids.Select(p.FindPiece).FirstOrDefault(x => x is { Placement: { Region: "waistband", Folded: true } });
        if (band == null || ids.Count < 2 || ev.Piece(band.Id) is not { IsValid: true } made) return null;
        var waist = seam.AllEdges().Where(e => e.Piece != band.Id).ToList();
        if (waist.Any(e => ev.Piece(e.Piece) is not { IsValid: true } panel || !WaistEdge.Is(panel, e.Edge))) return null;
        var closed = p.Seams.Any(s => s != seam && s.AllEdges().All(e => e.Piece == band.Id));
        var measured = SeamCheck.Measure(ev, seam);
        // negative: the band is stretched; how it closes is not known
        var overlap = band.Id == seam.PieceA ? measured.Ease : -measured.Ease;
        if (measured.Error != null || !closed && overlap <= 0) return null;
        var box = made.Bounds;
        return ProjectEditor.WaistbandStep(p, band, seam, closed ? WaistbandOpening.None : opening ?? ProjectEditor.OpeningOf(p, waist), Cm(Math.Min(box.Width, box.Height) / 2), Cm(overlap));
    }

    // as the assistant writes it, so that an unchanged step stays unchanged
    private static string Cm(double v) => v.ToString("0.#", CultureInfo.GetCultureInfo(CoreText.IsPolish ? "pl-PL" : "en-US")) + " cm";

    /// <summary>Takes a piece that is removed out of the list for cutting, with the cutting plan of its fabric when nothing else is cut from it.</summary>
    internal static void RemoveFromCutting(Project p, Piece piece)
    {
        var last = p.Pieces.All(x => x == piece || x.MaterialId != piece.MaterialId);
        var line = new Regex($@"^- \*\*{Regex.Escape(piece.Name)}\*\* – [^\n]*(\n|\z)", RegexOptions.Multiline);
        foreach (var step in p.Instructions.Where(s => s.Role == StepRoles.Cutting && s.Pieces.Contains(piece.Id)))
        {
            step.Body = line.Replace(step.Body.Replace("\r\n", "\n"), "", 1);
            if (last && piece.MaterialId.Length > 0) step.Figures.RemoveAll(f => f.Kind == FigureKinds.Cutting && f.MaterialId == piece.MaterialId);
        }
    }
}
