using System.Globalization;
using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>
/// A first version of the sewing instructions of a project, worked out from what is in it: cutting, interfacing, darts,
/// one step for every seam, notions, hems. It also completes instructions that are there already: their steps stay, and what
/// they leave out is put where it belongs in the order of work. The author reorders and rewrites it.
/// </summary>
public static partial class InstructionDraft
{
    /// <summary>
    /// Puts the draft in the instructions; with <paramref name="replace"/> instead of the steps that are there. Steps written by an
    /// assistant (pocket, fly, zip, waistband) are kept, because the draft cannot know what they say.
    /// </summary>
    public static int Apply(Project p, bool pl, bool replace = false)
    {
        if (p.Instructions.Count > 0 && !replace) throw new EditException(CoreText.T("The project already has instructions"));
        if (p.Pieces.Count == 0) throw new EditException(CoreText.T("Draw or add a piece first"));
        p.Instructions.RemoveAll(s => !StepRoles.IsAssistant(s.Role) || s.Pieces.Count == 0);
        Complete(p, pl);
        return p.Instructions.Count;
    }

    /// <summary>
    /// Adds the steps that are missing and pieces missing in the list for cutting, and brings steps up to date that the program wrote
    /// and nobody has edited (see <see cref="Refresh"/>). Returns the number of steps added.
    /// </summary>
    public static int Complete(Project p, bool pl)
    {
        if (p.Pieces.Count == 0) throw new EditException(CoreText.T("Draw or add a piece first"));
        using var _ = CoreText.Use(pl ? "pl" : "en");
        RefreshWaistbands(p);
        var missing = Refresh(p, pl);
        UpdateCutting(p);
        foreach (var step in missing)
        {
            var stage = ProjectEditor.StageOf(p, step) ?? ProjectEditor.Stage.Seams;
            var seam = step.Seams.Count == 0 ? int.MaxValue : step.Seams.Min(id => p.Seams.FindIndex(s => s.Id == id));
            p.Instructions.Insert(ProjectEditor.PlaceFor(p, stage, seam), step);
        }
        return missing.Count;
    }

    /// <summary><see cref="Complete"/> would change nothing.</summary>
    public static bool IsComplete(Project p, bool pl)
    {
        var copy = IO.ProjectSerializer.Clone(p);
        return Complete(copy, pl) == 0 && copy.Instructions.Select(s => s.Body).SequenceEqual(p.Instructions.Select(s => s.Body));
    }

    // ---------------------------------------------------------------- the list for cutting

    /// <summary>The line about a piece in both languages.</summary>
    internal static string[] CuttingLines(Project p, Piece x) => [CuttingLine(p, x, true), CuttingLine(p, x, false)];

    private static string CuttingLine(Project p, Piece x, bool pl) =>
        $"- **{x.Name}** – {PatternRenderer.CutText(x, pl)}{(p.FindMaterial(x.MaterialId) is { } m ? $" ({m.Name})" : "")}";

    internal static void ReplaceCutting(Project p, string[] before, string[] after)
    {
        foreach (var step in p.Instructions.Where(s => s.Role == StepRoles.Cutting))
            foreach (var (old, now) in before.Zip(after)) step.Body = step.Body.Replace(old, now);
    }

    /// <summary>Lists pieces made after the draft in its cutting step as well; a step written by the author stays as it is.</summary>
    internal static void UpdateCutting(Project p)
    {
        if (p.Instructions.FirstOrDefault(s => s.Role == StepRoles.Cutting) is not { } step) return;
        var added = p.Pieces.Where(x => !step.Pieces.Contains(x.Id)).ToList();
        AddLines(step, added.Where(x => !step.Body.Contains($"**{x.Name}**", StringComparison.Ordinal)).Select(x => CuttingLine(p, x, CoreText.IsPolish)));
        foreach (var x in added)
        {
            step.Pieces.Add(x.Id);
            if (p.FindMaterial(x.MaterialId) != null && step.Figures.Where(f => f.Kind == FigureKinds.Cutting).All(f => f.MaterialId != null && f.MaterialId != x.MaterialId))
                step.Figures.Add(FigureFactory.Cutting(x.MaterialId));
        }
    }

    /// <summary>Continues the last list of a step.</summary>
    private static void AddLines(InstructionStep step, IEnumerable<string> lines)
    {
        var text = string.Join("\n", lines);
        if (text.Length == 0) return;
        var body = step.Body.Replace("\r\n", "\n");
        var last = body.StartsWith("- ", StringComparison.Ordinal) ? Math.Max(0, body.LastIndexOf("\n- ", StringComparison.Ordinal) + 1) : body.LastIndexOf("\n- ", StringComparison.Ordinal) + 1;
        var isList = last > 0 || body.StartsWith("- ", StringComparison.Ordinal);
        var end = isList ? body.IndexOf('\n', last) : -1;
        step.Body = !isList ? $"{body.TrimEnd()}\n\n{text}" : end < 0 ? $"{body}\n{text}" : $"{body[..end]}\n{text}{body[end..]}";
    }

    // ---------------------------------------------------------------- the steps

    /// <summary>The steps the instructions of the project do not have yet; all of them when it has none.</summary>
    public static List<InstructionStep> Create(Project p, bool pl) => Create(p, pl, finishing: false);

    /// <param name="finishing">The instructions had a finishing step: write it also when there is little to say.</param>
    private static List<InstructionStep> Create(Project p, bool pl, bool finishing)
    {
        if (p.Pieces.Count == 0) throw new EditException(CoreText.T("Draw or add a piece first"));
        using var _ = CoreText.Use(pl ? "pl" : "en");
        var ev = ProjectEvaluator.Evaluate(p);
        var culture = CultureInfo.GetCultureInfo(pl ? "pl-PL" : "en-US");
        string T(string en, string polish) => pl ? polish : en;
        string Q(string name) => pl ? $"„{name}”" : $"“{name}”";
        string Number(double v) => Math.Round(v, 1).ToString("0.#", culture);
        var steps = new List<InstructionStep>();

        // what the steps that are there say already
        var written = p.Instructions;
        var stages = written.Select(s => ProjectEditor.StageOf(p, s)).ToList();
        bool Mentions(Regex words) => written.Any(s => !StepRoles.IsAssistant(s.Role) && s.Role != StepRoles.Cutting && (words.IsMatch(s.Title) || words.IsMatch(s.Body)));
        var sewnAlready = written.SelectMany(s => s.Seams).ToHashSet();
        var treated = written.Where((s, i) => stages[i] != ProjectEditor.Stage.Cutting && s.Role is not (StepRoles.Notions or StepRoles.Finishing)).SelectMany(s => s.Pieces).ToHashSet();

        InstructionStep Add(string role, string title, string body, IEnumerable<string> pieces, int? at = null)
        {
            var step = new InstructionStep { Role = role, Title = title, Body = body, Pieces = [.. pieces.Distinct()] };
            steps.Insert(at ?? steps.Count, step);
            return step;
        }

        if (!stages.Contains(ProjectEditor.Stage.Cutting))
        {
            var cut = T("Wash and press the fabric first. Then cut out:", "Najpierw wypierz i wyprasuj tkaninę. Potem wykrój:") + "\n\n"
                      + string.Join("\n", p.Pieces.Select(x => CuttingLine(p, x, pl)))
                      + "\n\n" + T("Transfer the notches and marks to the fabric.", "Przenieś na tkaninę nacięcia i oznaczenia.");
            var cutting = Add(StepRoles.Cutting, T("Cutting", "Krojenie"), cut, p.Pieces.Select(x => x.Id));
            foreach (var material in p.Pieces.Select(x => x.MaterialId).Distinct().Where(id => p.FindMaterial(id) != null))
                cutting.Figures.Add(FigureFactory.Cutting(material));
        }
        var afterCutting = steps.Count;

        var darted = ev.Pieces.Where(x => Darts.Find(x).Count > 0).Select(x => x.Source)
            .Where(x => !written.Any(s => s.Role == StepRoles.Darts && s.Pieces.Contains(x.Id))).ToList();
        if (darted.Count > 0 && !written.Where(s => s.Role != StepRoles.Darts).Any(s => s.Role == null && (InstructionWords.Dart(pl).IsMatch(s.Title) || InstructionWords.Dart(pl).IsMatch(s.Body))))
        {
            var step = Add(StepRoles.Darts, T("Darts", "Zaszewki"),
                T("Fold each dart right sides together and stitch from the edge to the tip. Tie off the threads at the tip and press. Pieces with darts: ",
                    "Każdą zaszewkę złóż prawymi stronami do środka i zszyj od brzegu do wierzchołka. Przy wierzchołku zawiąż nitki i zaprasuj. Elementy z zaszewkami: ")
                + string.Join(", ", darted.Select(x => Q(x.Name))) + ".", darted.Select(x => x.Id));
            step.Figures.Add(FigureFactory.ForPieces(p, step.Pieces, "wrong"));
        }

        // one step for a seam; the left and the right one are sewn together
        var seams = p.Seams.Where(s => s.AllEdges().All(e => p.FindPiece(e.Piece) is { } x && e.Edge >= 0 && e.Edge < x.Outline.Count)).ToList();
        var first = !written.Any(s => s.Figures.Any(f => f.Kind == FigureKinds.Machine));
        var done = new HashSet<string>(sewnAlready);
        // a waistband closes its own ends in its step
        var bands = seams.Where(s => !done.Contains(s.Id)).Select(s => (Seam: s, Step: BandStep(p, ev, s))).Where(x => x.Step != null).ToList();
        done.UnionWith(bands.SelectMany(b => b.Step!.Seams));
        var groups = new List<List<Seam>>();
        foreach (var s in seams.Where(s => !done.Contains(s.Id) || bands.Any(b => b.Seam == s)))
        {
            if (s.Name.Length > 0 && bands.All(b => b.Seam != s) && groups.Find(g => g[0].Name == s.Name && bands.All(b => b.Seam != g[0]) && AreOneJob(g[0], s)) is { } same) same.Add(s);
            else groups.Add([s]);
        }
        foreach (var group in groups)
        {
            var seam = group[0];
            if (bands.FirstOrDefault(b => b.Seam == seam).Step is { } made)
            {
                steps.Add(made);
                continue;
            }
            var a = Names(seam.SideA());
            var b = Names(seam.SideB());
            var plain = seam.Name.Length == 0 || seam.Name == $"{p.FindPiece(seam.PieceA)!.Name} + {p.FindPiece(seam.PieceB)!.Name}";
            var title = plain
                ? T("Sew: ", "Zszyj: ") + (seam.PieceA == seam.PieceB ? a : $"{a} + {b}")
                : T("Seam: ", "Szew: ") + seam.Name;
            // the side seam and the inseam join the same two pieces
            if ((plain || groups.Count(g => g[0].Name == seam.Name) > 1) && PlaceOf(seam) is { Length: > 0 } place) title += " – " + place;

            var body = seam.IsSelfSeam()
                ? T($"Put the two cut parts of {Q(a)} right sides together and stitch the marked edge.", $"Złóż obie wykrojone części {Q(a)} prawymi stronami do siebie i zszyj zaznaczoną krawędź.")
                : seam.PieceA == seam.PieceB && seam.MoreA.Count == 0 && seam.MoreB.Count == 0
                    ? T($"Fold {Q(a)} right sides together so that the marked edges meet, pin and stitch.", $"Złóż {Q(a)} prawymi stronami do siebie tak, aby zaznaczone krawędzie się spotkały, spnij i zszyj.")
                    : T($"Lay {Q(a)} and {Q(b)} right sides together, match the notches and ends, pin and stitch.", $"Ułóż {Q(a)} i {Q(b)} prawymi stronami do siebie, dopasuj nacięcia i końce, spnij i zszyj.");

            var allowances = group.SelectMany(s => s.AllEdges()).Select(e => Allowance(e.Piece, e.Edge)).Distinct().ToList();
            if (allowances is [{ } width] && width > 0)
                body += T($" Seam allowance: {Number(width)} cm.", $" Naddatek na szew: {Number(width)} cm.");
            body += EaseText(seam, a, b);
            body += "\n\n" + T("Finish the allowances and press the seam.", "Wykończ naddatki i zaprasuj szew.");
            if (seam.TopstitchRows > 0)
                body += T($" Topstitch from the right side, {Number(seam.TopstitchDistance)} cm from the seam (rows: {seam.TopstitchRows}).",
                    $" Przestebnuj z prawej strony, {Number(seam.TopstitchDistance)} cm od szwu (liczba rzędów: {seam.TopstitchRows}).");

            var step = Add(StepRoles.Seam, title, body, group.SelectMany(s => s.AllEdges()).Select(e => e.Piece));
            step.Seams = [.. group.Select(s => s.Id)];
            step.Figures.Add(FigureFactory.ForSeams(p, ev, group));
            if (first) step.Figures.Add(FigureFactory.Machine("straight", seam.StitchLength, needle: T("universal 80/12", "uniwersalna 80/12"), foot: T("standard", "standardowa")));
            first = false;
        }

        // interfacing goes on before anything is sewn, except for what a waistband step says itself
        var inBands = bands.SelectMany(b => b.Step!.Pieces).ToHashSet();
        var allInterfacing = p.Pieces.Where(x => IsInterfacing(p, x)).ToList();
        var interfacing = allInterfacing.Where(x => !treated.Contains(x.Id) && !inBands.Contains(x.Id)).ToList();
        if (interfacing.Count > 0 && !Mentions(InstructionWords.Interfacing))
            Add(StepRoles.Interfacing, T("Interfacing", "Flizelina"),
                T("Fuse the interfacing to the wrong side of the parts it was cut for: ", "Naprasuj flizelinę na lewą stronę części, dla których została wykrojona: ")
                + string.Join(", ", interfacing.Select(x => Q(x.Name))) + ".", interfacing.Select(x => x.Id), afterCutting)
                // without a drawing the step would show the mannequin with nothing on
                .Figures.Add(FigureFactory.ForPieces(p, interfacing.Select(x => x.Id)));

        var sewn = seams.SelectMany(s => s.AllEdges()).Select(e => e.Piece).ToHashSet();
        var loose = p.Pieces.Where(x => !sewn.Contains(x.Id) && !allInterfacing.Contains(x) && !treated.Contains(x.Id)
            // an author names a piece without ticking it for the step
            && !Mentions(InstructionWords.Name(x.Name, pl))).ToList();
        if (loose.Count > 0 && p.Pieces.Count > 1)
            Add(StepRoles.OtherPieces, T("Other pieces", "Pozostałe elementy"),
                T(OtherPiecesEn, OtherPiecesPl)
                + string.Join(", ", loose.Select(x => Q(x.Name))) + ".", loose.Select(x => x.Id))
                .Figures.Add(FigureFactory.ForPieces(p, loose.Select(x => x.Id)));

        var notions = p.Accessories.Where(x => p.FindPiece(x.PieceId) != null && !IsSewnOn(x)).ToList();
        if (notions.Count > 0)
        {
            var lines = notions.Select(x => $"- {(x.Name.Length > 0 ? x.Name : Notion(x.Type, pl))}{(x.Count * x.Sets > 1 ? $" × {x.Count * x.Sets}" : "")} – {Q(p.FindPiece(x.PieceId)!.Name)}");
            // no pieces: the picture shows the whole garment, not the few pieces the notions are on
            Add(StepRoles.Notions, T("Notions", "Dodatki"), T("Sew on at the marked places:", "Przyszyj w oznaczonych miejscach:") + "\n\n" + string.Join("\n", lines), []);
        }

        // edges nothing is sewn to, with a wide allowance of their own, are hems
        if (ProjectEditor.BeforeFinishing(p) == written.Count && !written.Any(s => !StepRoles.IsAssistant(s.Role) && s.Role != StepRoles.Cutting
            // the title of a drafted seam names the edge
            && (s.Role != StepRoles.Seam && InstructionWords.Hem.IsMatch(s.Title) || InstructionWords.Hem.IsMatch(s.Body))))
        {
            var taken = seams.SelectMany(s => s.AllEdges()).ToHashSet();
            var hems = p.Pieces.SelectMany(x => x.Outline.Select((edge, i) => (Piece: x, Edge: edge, Index: i)))
                .Where(h => !h.Edge.IsFold && !string.IsNullOrWhiteSpace(h.Edge.SeamAllowance) && !taken.Contains((h.Piece.Id, h.Index)) && Allowance(h.Piece.Id, h.Index) >= 2)
                .GroupBy(h => h.Piece)
                .Select(g => (Piece: g.Key, Width: g.Max(h => Allowance(g.Key.Id, h.Index)!.Value))).ToList();
            var finish = string.Concat(hems.Select(h => T($"- Turn up the hem of {Q(h.Piece.Name)} ({Number(h.Width)} cm allowance), press and stitch.\n",
                $"- Podwiń brzeg elementu {Q(h.Piece.Name)} (naddatek {Number(h.Width)} cm), zaprasuj i przestebnuj.\n")));
            // an author who hems nothing knows how to press
            if (hems.Count == 0 && !finishing && written.Any(s => s.Role == null)) return Signed(steps);
            var last = Add(StepRoles.Finishing, T("Finishing", "Wykończenie"),
                (finish.Length > 0 ? finish + "\n" : "") + T("Trim the thread ends, press the whole thing and try it on.", "Obetnij końce nitek, wyprasuj całość i przymierz."), []);
            if (p.IsObject) last.Body = last.Body.Replace(T(" and try it on.", " i przymierz."), ".");
        }
        return Signed(steps);

        // seams called the same by hand are; the name a seam gets from its pieces is shared by all seams between them
        bool AreOneJob(Seam one, Seam other)
        {
            if (!one.Name.Contains(" + ", StringComparison.Ordinal)) return true;
            var (a, b) = (PlaceOf(one), PlaceOf(other));
            if (a.Length + b.Length > 0) return a == b;
            var (x, y) = (SeamCheck.Measure(ev, one), SeamCheck.Measure(ev, other));
            return x.Error == null && y.Error == null && Math.Abs(x.A - y.A) < 0.5 && Math.Abs(x.B - y.B) < 0.5;
        }

        // what the sewn edges are called: "side", "inseam"
        string PlaceOf(Seam seam)
        {
            string Labels(IEnumerable<(string Piece, int Edge)> side) => string.Join(", ", side.Select(e => p.FindPiece(e.Piece)!.Outline[e.Edge].Label.Trim()).Where(l => l.Length > 0).Distinct());
            return Labels(seam.SideA()) is { Length: > 0 } own ? own : Labels(seam.SideB());
        }

        string Names(IEnumerable<(string Piece, int Edge)> edges) => string.Join(" + ", edges.Select(e => p.FindPiece(e.Piece)!.Name).Distinct());

        // a step of an assistant or of the author already sews it on
        bool IsSewnOn(Accessory x)
        {
            bool Has(IEnumerable<InstructionStep> of, string role) => of.Any(s => s.Role == role && s.Pieces.Contains(x.PieceId));
            if (x.Type == AccessoryTypes.Zipper && (Has(written, StepRoles.Zip) || Has(written, StepRoles.Fly)) && ProjectEditor.IsOpeningZip(ev, x)) return true;
            if (x.Type == AccessoryTypes.Button && p.FindPiece(x.PieceId)!.Placement.Region == "waistband" && (Has(written, StepRoles.Waistband) || Has(steps, StepRoles.Waistband))) return true;
            // a list of notions that was edited
            var listed = InstructionWords.Name(x.Name.Length > 0 ? x.Name : Notion(x.Type, pl), pl);
            if (written.Any(s => s.Role == StepRoles.Notions && listed.IsMatch(s.Body))) return true;
            var names = NamesOf(x, pl);
            return names.Length > 0 && Mentions(names[0]) || written.Any(s => s.Role == null) && (Mentions(InstructionWords.Notion(x.Type, pl)) || names.Any(Mentions));
        }

        // what to do with a difference that is meant: an overlap is left free, a stretchy band is stretched, fullness is eased in
        string EaseText(Seam seam, string a, string b)
        {
            var measured = string.IsNullOrWhiteSpace(seam.Ease) ? null : SeamCheck.Measure(ev, seam);
            if (measured is not { Error: null } || Math.Abs(measured.Ease) < 0.05) return "";
            var (longer, shorter, side) = measured.Ease > 0 ? (a, b, seam.SideA()) : (b, a, seam.SideB());
            var amount = Number(Math.Abs(measured.Ease)) + " cm";
            if (side.All(e => IsBand(p.FindPiece(e.Piece)!)))
                return T($"\n\n{Q(longer)} is {amount} longer on purpose: this is the overlap for the closing. Let it reach beyond the edge of {Q(shorter)} and do not ease it in.",
                    $"\n\nElement {Q(longer)} jest celowo dłuższy o {amount}: to zapas na zapięcie. Ma wystawać poza brzeg elementu {Q(shorter)} – nie wdawaj go w szew.");
            var other = measured.Ease > 0 ? seam.SideB() : seam.SideA();
            if (other.All(e => p.FindPiece(e.Piece) is { } x && IsBand(x) && p.FindMaterial(x.MaterialId)?.Fabric is FabricTypes.Knit or FabricTypes.Jersey))
                return T($"\n\nThe side of {Q(shorter)} is shorter on purpose: stretch it evenly as you sew.", $"\n\nStrona {Q(shorter)} jest celowo krótsza: podczas szycia rozciągaj ją równomiernie.");
            return T($"\n\nThe side of {Q(longer)} is longer on purpose: ease the fullness in evenly.", $"\n\nStrona {Q(longer)} jest celowo dłuższa: rozłóż nadmiar równomiernie.");
        }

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

    /// <summary>A strip that finishes an opening: what it is longer than the opening is its overlap.</summary>
    private static bool IsBand(Piece piece) => piece.Placement.Region is "waistband" or "collar" || piece.Placement.Region.StartsWith("cuff", StringComparison.Ordinal);

    internal static bool IsInterfacing(Project p, Piece piece) => NamesInterfacing(piece.Name) || p.FindMaterial(piece.MaterialId) is { } m && IsInterfacing(m);

    internal static bool IsInterfacing(Material material) => material.Fabric == FabricTypes.Interfacing || NamesInterfacing(material.Name);

    private static bool NamesInterfacing(string name) =>
        name.Contains("flizelin", StringComparison.OrdinalIgnoreCase) || name.Contains("interfacing", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// How a text may speak of a notion called this: by its whole name, without the number of the second one ("Waist tie 2"), and by
    /// its main word ("Pasek na szyję": "paski", "Neck strap": "straps"). A name that only tells the type says nothing more than the type.
    /// </summary>
    private static Regex[] NamesOf(Accessory x, bool pl)
    {
        bool IsType(string word) => word.Equals(x.Type, StringComparison.OrdinalIgnoreCase) || InstructionWords.Name(Notion(x.Type, pl), pl).IsMatch(word);
        var plain = x.Name.TrimEnd(' ', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (plain.Length == 0 || plain.All(char.IsLetter) && IsType(plain)) return [];
        var whole = InstructionWords.Name(x.Name, pl);
        if (plain.Length < 4) return [whole];
        // Polish begins with the main word, English ends with it, before "for", "on" or a dash
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeWhile(w => w is not ("for" or "on" or "of" or "with" or "–" or "-")).Where(w => w.All(char.IsLetter)).ToList();
        var main = pl ? words.FirstOrDefault() : words.LastOrDefault();
        return main is { Length: > 3 } && !IsType(main) ? [whole, InstructionWords.Name(plain, pl), InstructionWords.Name(main, pl)] : [whole, InstructionWords.Name(plain, pl)];
    }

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
