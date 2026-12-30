using System.Text;
using System.Text.RegularExpressions;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Renames measurements and variables everywhere they are used (formulas, profiles, Markdown code spans).</summary>
public static partial class Renaming
{
    /// <summary>Replaces whole identifier tokens equal to <paramref name="oldName"/> in a formula.</summary>
    public static string ReplaceIdentifier(string formula, string oldName, string newName)
    {
        if (string.IsNullOrEmpty(formula) || !formula.Contains(oldName, StringComparison.Ordinal)) return formula;
        var sb = new StringBuilder(formula.Length + 8);
        var i = 0;
        while (i < formula.Length)
        {
            var c = formula[i];
            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < formula.Length && (char.IsLetterOrDigit(formula[i]) || formula[i] == '_' || formula[i] == '.')) i++;
                var token = formula[start..i];
                // trailing dots are not part of the identifier
                var trimmed = token.TrimEnd('.');
                if (trimmed == oldName) sb.Append(newName).Append(token, trimmed.Length, token.Length - trimmed.Length);
                else sb.Append(token);
            }
            else if (char.IsDigit(c))
            {
                // numbers (possibly with a decimal point/comma) are never identifiers
                while (i < formula.Length && (char.IsDigit(formula[i]) || formula[i] is '.' or ',' && i + 1 < formula.Length && char.IsDigit(formula[i + 1]))) sb.Append(formula[i++]);
            }
            else sb.Append(formula[i++]);
        }
        return sb.ToString();
    }

    [GeneratedRegex("`([^`\n]+)`")]
    private static partial Regex CodeSpan();

    /// <summary>Renames identifiers inside Markdown inline code spans (e.g. "`q = chest/4`").</summary>
    public static string ReplaceInMarkdownCode(string markdown, string oldName, string newName)
    {
        if (string.IsNullOrEmpty(markdown) || !markdown.Contains(oldName, StringComparison.Ordinal)) return markdown;
        return CodeSpan().Replace(markdown, m => "`" + ReplaceIdentifier(m.Groups[1].Value, oldName, newName) + "`");
    }

    /// <summary>
    /// Renames a measurement or variable and rewrites every formula that uses it.
    /// Throws <see cref="EditException"/> when the new name is invalid or already used.
    /// </summary>
    public static void RenameName(Project p, string oldName, string newName)
    {
        if (oldName == newName) return;
        if (!ProjectEditor.IsValidName(newName)) throw new EditException(CoreText.F("Invalid name '{0}'", newName));
        if (p.Measurements.Any(m => m.Name == newName) || p.Variables.Any(v => v.Name == newName))
            throw new EditException(CoreText.F("'{0}' already exists", newName));
        var measurement = p.Measurements.FirstOrDefault(m => m.Name == oldName);
        var variable = p.Variables.FirstOrDefault(v => v.Name == oldName);
        if (measurement == null && variable == null) throw new EditException(CoreText.F("Unknown identifier '{0}'", oldName));
        if (measurement != null)
        {
            measurement.Name = newName;
            foreach (var prof in p.Profiles)
                if (prof.Values.Remove(oldName, out var v)) prof.Values[newName] = v;
        }
        if (variable != null) variable.Name = newName;
        RewriteFormulas(p, f => ReplaceIdentifier(f, oldName, newName));
        p.Description = ReplaceInMarkdownCode(p.Description, oldName, newName);
        foreach (var s in p.Instructions) s.Body = ReplaceInMarkdownCode(s.Body, oldName, newName);
        foreach (var piece in p.Pieces) piece.Notes = ReplaceInMarkdownCode(piece.Notes, oldName, newName);
    }

    /// <summary>
    /// Renames a piece. Formulas may refer to it by its name without spaces ("Przód.B.x"); they get the new name, or the id when
    /// the new name cannot be written in a formula.
    /// </summary>
    public static void RenamePiece(Project p, Piece piece, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) throw new EditException(CoreText.T("Piece name is required"));
        static string InFormula(string name) => name.Replace(" ", "");
        Piece? Meant(string name) => p.Pieces.FirstOrDefault(x => x.Id == name) ?? p.Pieces.FirstOrDefault(x => InFormula(x.Name) == name);
        var old = InFormula(piece.Name);
        // an id wins over a name, and of two equal names the first
        var used = old != piece.Id && Meant(old) == piece;
        piece.Name = newName;
        var name = InFormula(newName);
        if (Meant(name) != piece || !ProjectEditor.IsValidName(name)) name = piece.Id;
        if (used && name != old) RewriteFormulas(p, f => ReplacePiece(f, old, name));
    }

    /// <summary>Replaces the piece in references like "front.A.x" and "front.A.len".</summary>
    internal static string ReplacePiece(string formula, string oldName, string newName)
    {
        foreach (var id in Expressions.Expression.TryParse(formula, out var e, out _) ? e!.Identifiers : new HashSet<string>())
            if (id.Split('.') is [var owner, var point, var part] && owner == oldName)
                formula = ReplaceIdentifier(formula, id, $"{newName}.{point}.{part}");
        return formula;
    }

    /// <summary>Applies <paramref name="rewrite"/> to every formula of the project.</summary>
    public static void RewriteFormulas(Project p, Func<string, string> rewrite)
    {
        foreach (var v in p.Variables) v.Formula = rewrite(v.Formula);
        foreach (var s in p.Seams)
            if (s.Ease != null) s.Ease = rewrite(s.Ease);
        foreach (var piece in p.Pieces) RewritePieceFormulas(p, piece, rewrite);
        foreach (var a in p.Accessories.Where(a => p.FindPiece(a.PieceId) == null)) RewriteAccessory(a, rewrite);
    }

    /// <summary>Applies <paramref name="rewrite"/> to the formulas of one piece and of the notions placed on it.</summary>
    public static void RewritePieceFormulas(Project p, Piece piece, Func<string, string> rewrite)
    {
        piece.SeamAllowance = rewrite(piece.SeamAllowance);
        foreach (var pt in piece.Points)
        {
            pt.X = rewrite(pt.X);
            pt.Y = rewrite(pt.Y);
        }
        foreach (var s in piece.Outline.Concat(piece.InternalLines))
            if (s.SeamAllowance != null) s.SeamAllowance = rewrite(s.SeamAllowance);
        foreach (var a in p.Accessories.Where(a => a.PieceId == piece.Id)) RewriteAccessory(a, rewrite);
    }

    private static void RewriteAccessory(Accessory a, Func<string, string> rewrite)
    {
        a.X = rewrite(a.X);
        a.Y = rewrite(a.Y);
        if (a.X2 != null) a.X2 = rewrite(a.X2);
        if (a.Y2 != null) a.Y2 = rewrite(a.Y2);
        if (a.CutLength != null) a.CutLength = rewrite(a.CutLength);
    }
}

/// <summary>
/// Polish / English names of the standard body measurements and of common drafting variables.
/// Projects opened in one language get their known names translated, so a Polish user sees "talia", "biodra"
/// and an English user sees "waist", "hip" — formulas are rewritten accordingly.
/// </summary>
public static class NameLocalizer
{
    /// <summary>(English, Polish) identifier pairs.</summary>
    public static readonly (string En, string Pl)[] Pairs =
    [
        // body measurements
        ("height", "wzrost"),
        ("chest", "klatka"),
        ("waist", "talia"),
        ("hip", "biodra"),
        ("neck", "szyja"),
        ("shoulder", "ramię"),
        ("backWidth", "szerokośćPleców"),
        ("backLength", "długośćPleców"),
        ("armLength", "długośćRęki"),
        ("upperArm", "obwódRamienia"),
        ("wrist", "nadgarstek"),
        ("inseam", "długośćNogi"),
        ("thigh", "udo"),
        ("rise", "głębokośćSiedzenia"),
        ("head", "głowa"),
        // common variables
        ("ease", "luz"),
        ("length", "długość"),
        ("neckW", "szerDekoltu"),
        ("armDepth", "głębPachy"),
        ("sw", "szerRękawa"),
        ("capX", "szczytGłówki"),
        ("capH", "wysGłówki"),
        ("armhole", "podkrójPachy"),
        ("sleeveLen", "dłRękawa"),
        ("hemW", "szerDołuRękawa"),
        ("pantLen", "dłSpodni"),
        ("kneeHalf", "połKolana"),
        ("hemHalf", "połDołu"),
        ("wbW", "szerPaska"),
        ("tail", "wydłużenieTyłu"),
        ("yokeD", "głębKarczka"),
        ("yokeDart", "zaszewkaKarczka"),
        ("yokeTurn", "obrótKarczka"),
        ("stand", "stójka"),
        ("placket", "listwa"),
        ("cuffH", "wysMankietu"),
        ("cuffW", "szerMankietu"),
        ("hoodH", "wysKaptura"),
        ("hoodW", "szerKaptura"),
        ("scarfW", "szerSzalika"),
        ("scarfL", "dłSzalika"),
        ("bibW", "szerNapierśnika"),
        ("bibH", "wysNapierśnika"),
        ("skirtW", "szerSpódnicy"),
        ("skirtLen", "dłSpódnicy"),
        ("apronL", "dłFartucha"),
        ("bagW", "szerTorby"),
        ("bagH", "wysTorby"),
        ("depth", "głębokość"),
        ("vDepth", "głębDekoltuV"),
        ("hipQ", "ćwiartkaBioder"),
        ("flare", "rozkloszowanie"),
        ("hipEase", "luzBioder"),
        ("circlePart", "częśćKoła"),
        ("dart", "zaszewka"),
        ("backDart", "zaszewkaTyłu"),
        ("hipDepth", "głębBioder"),
        ("bustEase", "luzBiustu"),
        ("bustQ", "ćwiartkaBiustu"),
        ("waistEase", "luzTalii"),
        ("bustDart", "zaszewkaPiersiowa"),
        ("waistDart", "zaszewkaTalii"),
        ("bodiceDepth", "głębPachyKorpusu"),
        ("bell", "poszerzenieRękawa"),
        ("bandW", "szerListwy"),
        ("neckHalf", "połDekoltu"),
        ("hoodTip", "szpicKaptura"),
        ("slit", "rozporek"),
        ("opening", "rozcięcie"),
        ("waistR", "promieńTalii"),
        ("hemR", "promieńDołu"),
        ("capeL", "dłPeleryny"),
        ("capeFlare", "poszerzeniePeleryny"),
        ("tabL", "dłZapięcia"),
        ("sockW", "szerCholewki"),
        ("sockH", "wysSkarpety"),
        ("footL", "dłStopy"),
        ("cuffTall", "wysokośćMankietu"),
    ];

    /// <summary>Name of a standard identifier in the requested language ("en"/"pl"); unknown names are returned unchanged.</summary>
    public static string Translate(string name, string language)
    {
        foreach (var (en, pl) in Pairs)
        {
            if (language == "pl" && name == en) return pl;
            if (language != "pl" && name == pl) return en;
        }
        return name;
    }

    /// <summary>Renames known measurements and variables to the given language. Returns the number of renamed names.</summary>
    public static int Localize(Project p, string language)
    {
        var count = 0;
        var names = p.Measurements.Select(m => m.Name).Concat(p.Variables.Select(v => v.Name)).ToList();
        foreach (var name in names)
        {
            var target = Translate(name, language);
            if (target == name) continue;
            if (p.Measurements.Any(m => m.Name == target) || p.Variables.Any(v => v.Name == target)) continue;
            Renaming.RenameName(p, name, target);
            count++;
        }
        return count;
    }
}
