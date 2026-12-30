using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Standard measurement sets and new-project templates.</summary>
public static class ProjectTemplates
{
    public sealed record StandardMeasurement(string Name, double Male, double Female, string En, string Pl);

    /// <summary>Common body measurements (cm) with average adult defaults.</summary>
    public static readonly StandardMeasurement[] Standard =
    [
        new("height", 178, 166, "Body height", "Wzrost"),
        new("chest", 100, 92, "Chest / bust circumference", "Obwód klatki piersiowej / biustu"),
        new("waist", 86, 74, "Waist circumference", "Obwód talii"),
        new("hip", 100, 100, "Hip circumference", "Obwód bioder"),
        new("neck", 40, 35, "Neck circumference", "Obwód szyi"),
        new("shoulder", 15.5, 13, "Shoulder length (neck to shoulder point)", "Długość ramienia (od szyi do barku)"),
        new("backWidth", 40, 35, "Back width", "Szerokość pleców"),
        new("backLength", 45, 41, "Nape to waist", "Długość pleców (od karku do talii)"),
        new("armLength", 63, 58, "Arm length (shoulder to wrist)", "Długość ręki (od barku do nadgarstka)"),
        new("upperArm", 32, 28, "Upper arm circumference", "Obwód ramienia"),
        new("wrist", 18, 16, "Wrist circumference", "Obwód nadgarstka"),
        new("inseam", 81, 76, "Inside leg length", "Długość nogawki wewnętrzna"),
        new("thigh", 58, 56, "Thigh circumference", "Obwód uda"),
        new("rise", 27, 26, "Crotch depth (seated)", "Głębokość siedzenia"),
        new("head", 57, 55, "Head circumference", "Obwód głowy"),
    ];

    /// <param name="localizedNames">Use Polish measurement names ("talia") when <paramref name="polish"/> is set.</param>
    public static Project Blank(bool polish, string audience = "men", bool localizedNames = true)
    {
        var p = new Project
        {
            Name = polish ? "Nowy projekt" : "New project",
            Audience = audience,
            Description = polish
                ? "# Opis projektu\n\nOpisz tutaj swój projekt."
                : "# Project description\n\nDescribe your project here.",
        };
        AddStandardMeasurements(p, polish, audience == "women", localizedNames: localizedNames);
        // a child's project starts with a child's body (the size 128), not an adult's
        if (audience == "kids")
        {
            var child = SizeTables.Values(SizeTables.Children, "128");
            foreach (var m in p.Measurements) m.Value = child[NameLocalizer.Translate(m.Name, "en")];
        }
        p.Materials.Add(new Material { Id = "main", Name = polish ? "Tkanina główna" : "Main fabric", Fabric = FabricTypes.Cotton, Color = "#F4F1EA", Gsm = 140 });
        return p;
    }

    /// <summary>
    /// A new project for a size of the standard table (women 34–52, men XS–3XL, children 80–164): its measurements are the defaults,
    /// and the size is the active one.
    /// </summary>
    public static Project ForSize(bool polish, string audience, string size, bool localizedNames = true)
    {
        var p = Blank(polish, audience, localizedNames);
        var table = SizeTables.For(p);
        var name = SizeTables.Add(p, table, [size]).Added.Single();
        var values = SizeTables.Values(table, name);
        foreach (var m in p.Measurements) m.Value = values[NameLocalizer.Translate(m.Name, "en")];
        p.ActiveProfile = name;
        return p;
    }

    /// <summary>A new project for somebody from "My measurements"; somebody with the body of a child gets the defaults of a child.</summary>
    public static Project ForPerson(bool polish, IO.Person person)
    {
        var p = Blank(polish, IsChild(person) ? "kids" : person.Female ? "women" : "men");
        IO.PeopleLibrary.Apply(p, person);
        return p;
    }

    /// <summary>
    /// Height alone does not tell: a woman of 148 cm is no child, a boy of 155 cm still is one. Up to the tallest size for children the
    /// girths decide (from 130 cm), and anybody with the chest or the hips of an adult is an adult. Without either only a height below 150 cm counts.
    /// </summary>
    internal static bool IsChild(IO.Person person)
    {
        if (!person.Values.TryGetValue("height", out var height) || height >= 165) return false;
        if (height < 130) return true;
        double? Girth(string name) => person.Values.TryGetValue(name, out var v) && v > 0 ? v : null;
        var (chest, hip) = (Girth("chest"), Girth("hip"));
        if (chest == null && hip == null) return height < 150;
        // just below the smallest adult sizes; the tallest boys reach the hips of a man long before his chest
        return person.Female ? !(chest >= 78 || hip >= 84) : chest < 82 || chest == null && hip < 88;
    }

    /// <summary>Adds the standard measurements that are missing (in either language). <paramref name="only"/> uses English names.</summary>
    public static void AddStandardMeasurements(Project p, bool polish, bool female, IEnumerable<string>? only = null, bool localizedNames = true)
    {
        var set = only?.ToHashSet();
        foreach (var m in Standard)
        {
            if (set != null && !set.Contains(m.Name)) continue;
            var pl = NameLocalizer.Translate(m.Name, "pl");
            if (p.Measurements.Any(x => x.Name == m.Name || x.Name == pl) || p.Variables.Any(x => x.Name == m.Name || x.Name == pl)) continue;
            var name = polish && localizedNames ? pl : m.Name;
            p.Measurements.Add(new Measurement { Name = name, Value = female ? m.Female : m.Male, Description = polish ? m.Pl : m.En });
        }
    }

    /// <summary>Adds a rectangular piece with points A (top-left), B, C, D (clockwise) defined by formulas.</summary>
    public static Piece AddRectangle(Project p, string name, string width, string height, string? id = null)
    {
        var piece = ProjectEditor.AddPiece(p, name, id: id);
        ProjectEditor.SetPoint(p, piece.Id, "A", "0", "0");
        ProjectEditor.SetPoint(p, piece.Id, "B", width, "0");
        ProjectEditor.SetPoint(p, piece.Id, "C", "B.x", height);
        ProjectEditor.SetPoint(p, piece.Id, "D", "0", "C.y");
        ProjectEditor.SetOutlineFromPoints(p, piece.Id, ["A", "B", "C", "D"]);
        ProjectEditor.SetPoint(p, piece.Id, "G1", "B.x/2", "C.y*0.2", construction: true);
        ProjectEditor.SetPoint(p, piece.Id, "G2", "B.x/2", "C.y*0.8", construction: true);
        piece.Grainline.AddRange(["G1", "G2"]);
        return piece;
    }
}
