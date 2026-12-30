using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>
/// A first version of the sewing instructions of a project, worked out from what is in it: cutting, interfacing, darts,
/// one step for every seam in the order the seams are listed, notions, hems. The author reorders and completes it.
/// </summary>
public static class InstructionDraft
{
    /// <summary>Puts the draft in the instructions; with <paramref name="replace"/> instead of the steps that are there.</summary>
    public static int Apply(Project p, bool pl, bool replace = false)
    {
        if (p.Instructions.Count > 0 && !replace) throw new EditException(CoreText.T("The project already has instructions"));
        var steps = Create(p, pl);
        p.Instructions.Clear();
        p.Instructions.AddRange(steps);
        return steps.Count;
    }

    public static List<InstructionStep> Create(Project p, bool pl)
    {
        if (p.Pieces.Count == 0) throw new EditException(CoreText.T("Draw or add a piece first"));
        var ev = ProjectEvaluator.Evaluate(p);
        var culture = CultureInfo.GetCultureInfo(pl ? "pl-PL" : "en-US");
        string T(string en, string polish) => pl ? polish : en;
        string Q(string name) => pl ? $"„{name}”" : $"“{name}”";
        string Number(double v) => Math.Round(v, 1).ToString("0.#", culture);
        var steps = new List<InstructionStep>();

        InstructionStep Add(string title, string body, IEnumerable<string> pieces)
        {
            var step = new InstructionStep { Title = title, Body = body, Pieces = [.. pieces.Distinct()] };
            steps.Add(step);
            return step;
        }

        // cutting
        var cut = T("Wash and press the fabric first. Then cut out:", "Najpierw wypierz i wyprasuj tkaninę. Potem wykrój:") + "\n\n"
                  + string.Join("\n", p.Pieces.Select(x => $"- **{x.Name}** – {PatternRenderer.CutText(x, pl)}{(p.FindMaterial(x.MaterialId) is { } m ? $" ({m.Name})" : "")}"))
                  + "\n\n" + T("Transfer the notches and marks to the fabric.", "Przenieś na tkaninę nacięcia i oznaczenia.");
        var cutting = Add(T("Cutting", "Krojenie"), cut, p.Pieces.Select(x => x.Id));
        foreach (var material in p.Pieces.Select(x => x.MaterialId).Distinct().Where(id => p.FindMaterial(id) != null))
            cutting.Figures.Add(FigureFactory.Cutting(material));

        var interfacing = p.Pieces.Where(x => IsInterfacing(p, x)).ToList();
        if (interfacing.Count > 0)
            Add(T("Interfacing", "Flizelina"),
                T("Fuse the interfacing to the wrong side of the parts it was cut for: ", "Naprasuj flizelinę na lewą stronę części, dla których została wykrojona: ")
                + string.Join(", ", interfacing.Select(x => Q(x.Name))) + ".", interfacing.Select(x => x.Id));

        var darted = ev.Pieces.Where(x => Darts.Find(x).Count > 0).Select(x => x.Source).ToList();
        if (darted.Count > 0)
        {
            var step = Add(T("Darts", "Zaszewki"),
                T("Fold each dart right sides together and stitch from the edge to the tip. Tie off the threads at the tip and press. Pieces with darts: ",
                    "Każdą zaszewkę złóż prawymi stronami do środka i zszyj od brzegu do wierzchołka. Przy wierzchołku zawiąż nitki i zaprasuj. Elementy z zaszewkami: ")
                + string.Join(", ", darted.Select(x => Q(x.Name))) + ".", darted.Select(x => x.Id));
            step.Figures.Add(FigureFactory.ForPieces(p, step.Pieces, "wrong"));
        }

        // one step for a seam; seams of one name (left and right) are sewn together
        var seams = p.Seams.Where(s => s.AllEdges().All(e => p.FindPiece(e.Piece) is { } x && e.Edge >= 0 && e.Edge < x.Outline.Count)).ToList();
        var first = true;
        foreach (var group in seams.GroupBy(s => s.Name.Length > 0 ? s.Name : s.Id))
        {
            var seam = group.First();
            var a = Names(seam.SideA());
            var b = Names(seam.SideB());
            var plain = seam.Name.Length == 0 || seam.Name == $"{p.FindPiece(seam.PieceA)!.Name} + {p.FindPiece(seam.PieceB)!.Name}";
            var title = plain
                ? T("Sew: ", "Zszyj: ") + (seam.PieceA == seam.PieceB ? a : $"{a} + {b}")
                : T("Seam: ", "Szew: ") + seam.Name;

            var body = seam.IsSelfSeam()
                ? T($"Put the two cut parts of {Q(a)} right sides together and stitch the marked edge.", $"Złóż obie wykrojone części {Q(a)} prawymi stronami do siebie i zszyj zaznaczoną krawędź.")
                : seam.PieceA == seam.PieceB && seam.MoreA.Count == 0 && seam.MoreB.Count == 0
                    ? T($"Fold {Q(a)} right sides together so that the marked edges meet, pin and stitch.", $"Złóż {Q(a)} prawymi stronami do siebie tak, aby zaznaczone krawędzie się spotkały, spnij i zszyj.")
                    : T($"Lay {Q(a)} and {Q(b)} right sides together, match the notches and ends, pin and stitch.", $"Ułóż {Q(a)} i {Q(b)} prawymi stronami do siebie, dopasuj nacięcia i końce, spnij i zszyj.");

            var allowances = group.SelectMany(s => s.AllEdges()).Select(e => Allowance(e.Piece, e.Edge)).Distinct().ToList();
            if (allowances is [{ } width] && width > 0)
                body += T($" Seam allowance: {Number(width)} cm.", $" Naddatek na szew: {Number(width)} cm.");
            if (!string.IsNullOrWhiteSpace(seam.Ease))
                body += seam.Ease.TrimStart().StartsWith('-')
                    ? T($"\n\nThe side of {Q(a)} is shorter on purpose: stretch it evenly as you sew.", $"\n\nStrona {Q(a)} jest celowo krótsza: podczas szycia rozciągaj ją równomiernie.")
                    : T($"\n\nThe side of {Q(a)} is longer on purpose: ease the fullness in evenly.", $"\n\nStrona {Q(a)} jest celowo dłuższa: rozłóż nadmiar równomiernie.");
            body += "\n\n" + T("Finish the allowances and press the seam.", "Wykończ naddatki i zaprasuj szew.");
            if (seam.TopstitchRows > 0)
                body += T($" Topstitch from the right side, {Number(seam.TopstitchDistance)} cm from the seam (rows: {seam.TopstitchRows}).",
                    $" Przestebnuj z prawej strony, {Number(seam.TopstitchDistance)} cm od szwu (liczba rzędów: {seam.TopstitchRows}).");

            var step = Add(title, body, group.SelectMany(s => s.AllEdges()).Select(e => e.Piece));
            step.Seams = [.. group.Select(s => s.Id)];
            step.Figures.Add(FigureFactory.ForSeams(p, ev, [.. group]));
            if (first) step.Figures.Add(FigureFactory.Machine("straight", seam.StitchLength, needle: T("universal 80/12", "uniwersalna 80/12"), foot: T("standard", "standardowa")));
            first = false;
        }

        var sewn = seams.SelectMany(s => s.AllEdges()).Select(e => e.Piece).ToHashSet();
        var loose = p.Pieces.Where(x => !sewn.Contains(x.Id) && !interfacing.Contains(x)).ToList();
        if (loose.Count > 0 && p.Pieces.Count > 1)
            Add(T("Other pieces", "Pozostałe elementy"),
                T("No seam in the project joins these pieces yet. Describe here how they are sewn on: ", "Tych elementów nie łączy jeszcze żaden szew w projekcie. Opisz tutaj, jak je przyszyć: ")
                + string.Join(", ", loose.Select(x => Q(x.Name))) + ".", loose.Select(x => x.Id));

        var notions = p.Accessories.Where(x => p.FindPiece(x.PieceId) != null).ToList();
        if (notions.Count > 0)
            Add(T("Notions", "Dodatki"),
                T("Sew on at the marked places:", "Przyszyj w oznaczonych miejscach:") + "\n\n"
                + string.Join("\n", notions.Select(x => $"- {(x.Name.Length > 0 ? x.Name : Notion(x.Type, pl))}{(x.Count * x.Sets > 1 ? $" × {x.Count * x.Sets}" : "")} – {Q(p.FindPiece(x.PieceId)!.Name)}")),
                notions.Select(x => x.PieceId));

        // edges nothing is sewn to, with a wide allowance of their own, are hems
        var taken = seams.SelectMany(s => s.AllEdges()).ToHashSet();
        var hems = p.Pieces.SelectMany(x => x.Outline.Select((edge, i) => (Piece: x, Edge: edge, Index: i)))
            .Where(h => !h.Edge.IsFold && !string.IsNullOrWhiteSpace(h.Edge.SeamAllowance) && !taken.Contains((h.Piece.Id, h.Index)) && Allowance(h.Piece.Id, h.Index) >= 2)
            .GroupBy(h => h.Piece)
            .Select(g => (Piece: g.Key, Width: g.Max(h => Allowance(g.Key.Id, h.Index)!.Value))).ToList();
        var finish = string.Concat(hems.Select(h => T($"- Turn up the hem of {Q(h.Piece.Name)} ({Number(h.Width)} cm allowance), press and stitch.\n",
            $"- Podwiń brzeg elementu {Q(h.Piece.Name)} (naddatek {Number(h.Width)} cm), zaprasuj i przestebnuj.\n")));
        Add(T("Finishing", "Wykończenie"),
            (finish.Length > 0 ? finish + "\n" : "") + T("Trim the thread ends, press the whole thing and try it on.", "Obetnij końce nitek, wyprasuj całość i przymierz."),
            hems.Count > 0 ? hems.Select(h => h.Piece.Id) : p.Pieces.Select(x => x.Id));
        if (p.IsObject) steps[^1].Body = steps[^1].Body.Replace(T(" and try it on.", " i przymierz."), ".");
        return steps;

        string Names(IEnumerable<(string Piece, int Edge)> edges) => string.Join(" + ", edges.Select(e => p.FindPiece(e.Piece)!.Name).Distinct());

        double? Allowance(string pieceId, int edge)
        {
            var piece = p.FindPiece(pieceId)!;
            var formula = piece.Outline[edge].SeamAllowance is { Length: > 0 } own ? own : piece.SeamAllowance;
            try
            {
                var v = ProjectEvaluator.EvaluateFormula(p, formula);
                return double.IsFinite(v) ? v : null;
            }
            catch (Expressions.ExpressionException)
            {
                return null;
            }
        }
    }

    private static bool IsInterfacing(Project p, Piece piece) =>
        new[] { piece.Name, p.FindMaterial(piece.MaterialId)?.Name ?? "" }
            .Any(n => n.Contains("flizelin", StringComparison.OrdinalIgnoreCase) || n.Contains("interfacing", StringComparison.OrdinalIgnoreCase));

    private static string Notion(string type, bool pl) => type switch
    {
        AccessoryTypes.Button => pl ? "guzik" : "button",
        AccessoryTypes.Zipper => pl ? "zamek" : "zip",
        AccessoryTypes.Ribbon => pl ? "taśma" : "ribbon",
        AccessoryTypes.Patch => pl ? "naszywka" : "patch",
        AccessoryTypes.Snap => pl ? "zatrzask" : "snap",
        AccessoryTypes.Clip => pl ? "klamerka" : "clip",
        AccessoryTypes.Fringe => pl ? "frędzle" : "fringe",
        AccessoryTypes.Rivet => pl ? "nit" : "rivet",
        AccessoryTypes.Buckle => pl ? "klamra" : "buckle",
        AccessoryTypes.Drawstring => pl ? "sznurek" : "drawstring",
        AccessoryTypes.Lace => pl ? "koronka" : "lace",
        AccessoryTypes.Label => pl ? "metka" : "label",
        AccessoryTypes.Elastic => pl ? "guma" : "elastic",
        _ => type,
    };
}
