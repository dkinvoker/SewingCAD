using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SampleGenerator;

/// <summary>
/// The English texts of the samples, written in English/*.txt as entries
/// <code>
/// === Polish text (one or more lines)
/// --- English text (one or more lines)
/// </code>
/// shared by all samples, and in English/names.txt as "polishVariable englishVariable". The description is translated without the
/// fabric table, which is computed for each language.
/// </summary>
public sealed class English
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    public static English Read(string dir)
    {
        var english = new English();
        foreach (var file in Directory.EnumerateFiles(dir, "*.txt").Order(StringComparer.Ordinal))
        {
            var lines = File.ReadAllText(file).ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
            if (Path.GetFileName(file) == "names.txt")
            {
                foreach (var line in lines.Where(l => l.Length > 0))
                {
                    var pair = line.Split(' ');
                    english._names[pair[0]] = pair[1];
                }
                continue;
            }
            List<string> pl = [], en = [];
            var inEnglish = false;
            void Flush()
            {
                if (pl.Count > 0) english._texts[string.Join('\n', pl)] = string.Join('\n', en);
                pl = [];
                en = [];
            }
            foreach (var line in lines)
            {
                if (line.StartsWith("=== ", StringComparison.Ordinal))
                {
                    Flush();
                    inEnglish = false;
                    pl.Add(line[4..]);
                }
                else if (!inEnglish && line.StartsWith("--- ", StringComparison.Ordinal))
                {
                    inEnglish = true;
                    en.Add(line[4..]);
                }
                else (inEnglish ? en : pl).Add(line);
            }
            Flush();
        }
        return english;
    }

    /// <summary>The companion of a sample, or null when a text has no English yet (it is added to <paramref name="missing"/>).</summary>
    public SampleTranslation? Translate(Project project, string prose, List<string> missing)
    {
        var p = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));
        var full = p.Description;
        p.Description = prose;
        var used = new SampleTranslation();
        var complete = true;
        SampleTranslation.Visit(p, s =>
        {
            if (!s.Any(char.IsLetter)) return s;
            if (_texts.TryGetValue(s, out var en))
            {
                used.Texts[s] = en;
                return en;
            }
            missing.Add(s);
            complete = false;
            return s;
        });
        foreach (var v in p.Variables)
            if (_names.TryGetValue(v.Name, out var name) && NameLocalizer.Translate(v.Name, "en") == v.Name)
                used.Names[v.Name] = name;
        if (!complete) return null;
        // the description of the app's file ends with the fabric table
        var description = p.Description;
        used.Apply(p);
        p.Description = description;
        Kit.FabricTable(p, "en");
        used.Texts.Remove(prose);
        used.Texts[full] = p.Description;
        return used;
    }
}
