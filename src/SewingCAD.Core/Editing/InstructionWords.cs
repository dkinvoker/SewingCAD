using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>
/// How a written step speaks of a thing: whole words in the forms they take in a sentence. A part of a word tells nothing: "them" is
/// no hem, "place" no lace and "nitki" no rivet.
/// </summary>
internal static class InstructionWords
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    /// <summary>Endings of Polish nouns and adjectives after a stem.</summary>
    private const string PolishEndings = "(a|ą|e|ę|o|u|y|i|ia|ią|ie|ię|iem|iom|iami|iach|em|om|ów|owi|ami|ach|ego|emu|ej|ym|ych|ymi|im|ich|imi)?";
    private static readonly ConcurrentDictionary<string, Regex> Known = new();

    private static Regex Words(string pattern, RegexOptions options = Options) =>
        Known.GetOrAdd($"{(int)options} {pattern}", _ => new Regex($@"(?<!\w)(?:{pattern})(?!\w)", options));

    /// <summary>A step hems the edges; in either language.</summary>
    public static readonly Regex Hem = Words(@"hem(s|med|ming)?|podwi[nńj]\w*|podłoż(y\w*|eni\w*|on\w*)|podłóż");
    /// <summary>The title of a step that only hems, neatens or presses.</summary>
    public static readonly Regex Finishing = Words(@"hem(s|med|ming|line)?|finish(es|ed|ing)?|press(ing)?|podwi[nńj]\w*|podłoż\w*|podłóż|wykończ\w*|\w*prasowan\w*|dół|dołu");
    public static readonly Regex Interfacing = Words(@"interfac\w*|flizelin\w*");

    public static Regex Dart(bool pl) => Words(pl ? @"zaszew\w*" : "darts?");

    /// <summary>A notion of this type, whatever it is called.</summary>
    public static Regex Notion(string type, bool pl) => Words((type, pl) switch
    {
        (AccessoryTypes.Button, true) => @"guzi(k\w*|cz\w*)",
        (AccessoryTypes.Button, _) => "button(s|ed|ing)?",
        // "zamknij" is not a zip
        (AccessoryTypes.Zipper, true) => @"zam(ek|ka|ku|kiem|kowi|ki|ków|kom|kami|kach|ecz\w*)|suwak\w*",
        (AccessoryTypes.Zipper, _) => "zip(s|ped|pers?)?",
        (AccessoryTypes.Ribbon, true) => @"taśm\w*|tasiem\w*",
        (AccessoryTypes.Ribbon, _) => "ribbons?",
        (AccessoryTypes.Patch, true) => @"naszyw(k\w*|ek|ecz\w*)",
        (AccessoryTypes.Patch, _) => @"patch(es)?(?!\s+pocket)",
        (AccessoryTypes.Snap, true) => @"zatrzask\w*",
        (AccessoryTypes.Snap, _) => "snaps?",
        // sewing clips hold the layers, and to clip is to cut into an allowance
        (AccessoryTypes.Clip, true) => @"klamer(ka|ki|kę|ką|ce|kom|kach|ek|ecz\w*)",
        (AccessoryTypes.Clip, _) => @"(?<!\b(with|or|use|using)\s+)clips|(?<=\b(the|an?|each|every|both|one|first|second|other|metal|plastic|suspender)\s+)clip",
        (AccessoryTypes.Fringe, true) => @"frędz\w*",
        (AccessoryTypes.Fringe, _) => "fring(e|es|ed|ing)",
        // "nitki" are threads
        (AccessoryTypes.Rivet, true) => @"nit(u|em|owi|y|ów|om|ami|ach|owa\w*|uj\w*)?",
        (AccessoryTypes.Rivet, _) => "rivet(s|ed|ing)?",
        (AccessoryTypes.Buckle, true) => @"klam(r\w*|er)",
        (AccessoryTypes.Buckle, _) => "buckles?",
        (AccessoryTypes.Drawstring, true) => @"sznur\w*",
        (AccessoryTypes.Drawstring, _) => "(draw)?(strings?|cords?)",
        (AccessoryTypes.Lace, true) => @"koron(k\w*|ek|ecz\w*)",
        (AccessoryTypes.Lace, _) => "laces?",
        (AccessoryTypes.Label, true) => @"met(k\w*|ek)|wszyw(k\w*|ek)",
        (AccessoryTypes.Label, _) => "label(s|led)?",
        (AccessoryTypes.Elastic, true) => @"gum(a|y|ie|ę|ą|o|om|ami|ach|k\w*|ek)?",
        (AccessoryTypes.Elastic, _) => "elastic(s|ated)?",
        _ => Regex.Escape(type),
    });

    /// <summary>The name of a piece or a notion, inflected: "Kieszeń tylna" is also "kieszenie tylne", "Neck strap" also "neck straps".</summary>
    public static Regex Name(string name, bool pl)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // "A" is not the article
        if (name.Trim().Length < 3) return Words(Regex.Escape(name.Trim()), RegexOptions.CultureInvariant);
        return Words(string.Join(@"\s+", words.Select((w, i) => w.Length < 3 || !w.All(char.IsLetter) ? Regex.Escape(w)
            : pl ? Polish(w) : i == words.Length - 1 ? w + "(s|es)?" : w)));
    }

    private static string Polish(string word)
    {
        // "pasek", "paska"; "kołnierzec", "kołnierzca"
        if (word.Length > 3 && (word.EndsWith("ek", StringComparison.OrdinalIgnoreCase) || word.EndsWith("ec", StringComparison.OrdinalIgnoreCase)))
            return Vowel(word[..^2]) + $"(e{word[^1]}|{word[^1]}{PolishEndings})";
        var stem = word.TrimEnd('a', 'ą', 'e', 'ę', 'i', 'o', 'u', 'y');
        if (stem.Length < 2) return word;
        return char.ToLowerInvariant(stem[^1]) switch
        {
            'k' => $"{Vowel(stem[..^1])}(k{PolishEndings}|ek|ce)", // "listewka", "listewek", "listewce"
            'ń' => $"{Vowel(stem[..^1])}(ń|n{PolishEndings})", // "kieszeń", "kieszeni"
            'ć' => $"{Vowel(stem[..^1])}(ć|c{PolishEndings})",
            'ś' => $"{Vowel(stem[..^1])}(ś|s{PolishEndings})",
            'ź' => $"{Vowel(stem[..^1])}(ź|z{PolishEndings})",
            _ => Vowel(stem) + PolishEndings,
        };

        // "przód", "przodu"
        static string Vowel(string s) => s.Replace("ó", "[óo]");
    }
}
