using System.Text.Json;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>
/// The English companion of a sample. Samples are authored in Polish; the companion holds their texts in English, keyed by the
/// Polish text, and English names for the variables that only this sample has. Geometry is shared with the Polish file.
/// </summary>
public sealed class SampleTranslation
{
    public Dictionary<string, string> Texts { get; set; } = [];
    /// <summary>Polish variable name → English (the standard names are translated by <see cref="NameLocalizer"/>).</summary>
    public Dictionary<string, string> Names { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json).ReplaceLineEndings("\n") + "\n";

    public static SampleTranslation FromJson(string json) => JsonSerializer.Deserialize<SampleTranslation>(json, Json)!;

    /// <summary>Puts the English texts and names into a Polish sample.</summary>
    public void Apply(Project p)
    {
        Visit(p, s => Texts.GetValueOrDefault(s, s));
        NameLocalizer.Localize(p, "en");
        foreach (var (pl, en) in Names)
            if (p.Variables.Any(v => v.Name == pl))
                Renaming.RenameName(p, pl, en);
    }

    /// <summary>Passes every text a person reads through <paramref name="map"/>. Ids, names used by formulas and formulas are left alone.</summary>
    public static void Visit(Project p, Func<string, string> map)
    {
        string T(string s) => string.IsNullOrEmpty(s) ? s : map(s);
        p.Name = T(p.Name);
        p.Category = T(p.Category);
        p.Summary = T(p.Summary);
        p.Description = T(p.Description);
        foreach (var m in p.Measurements) m.Description = T(m.Description);
        foreach (var v in p.Variables) v.Description = T(v.Description);
        foreach (var piece in p.Pieces)
        {
            piece.Name = T(piece.Name);
            piece.Notes = T(piece.Notes);
            foreach (var s in piece.Outline.Concat(piece.InternalLines)) s.Label = T(s.Label);
        }
        foreach (var m in p.Materials)
        {
            m.Name = T(m.Name);
            m.Notes = T(m.Notes);
        }
        foreach (var a in p.Accessories)
        {
            a.Name = T(a.Name);
            a.Text = T(a.Text);
        }
        foreach (var e in p.Embroideries) e.Name = T(e.Name);
        foreach (var s in p.Seams) s.Name = T(s.Name);
        foreach (var step in p.Instructions)
        {
            step.Title = T(step.Title);
            step.Body = T(step.Body);
            foreach (var f in step.Figures)
            {
                f.Caption = T(f.Caption);
                foreach (var mark in f.Marks) mark.Text = T(mark.Text);
                if (f.Machine is { } machine)
                {
                    machine.Foot = T(machine.Foot);
                    machine.Needle = T(machine.Needle);
                    machine.Thread = T(machine.Thread);
                    machine.Notes = T(machine.Notes);
                }
            }
        }
    }
}
