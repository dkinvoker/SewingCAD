namespace SewingCAD.Core.Model;

/// <summary>
/// Root of a SewingCAD project (.swcad file). All lengths are in centimetres.
/// Coordinates use a y-down system (like the screen and like paper pattern drafting).
/// </summary>
public sealed class Project
{
    public const int CurrentFormatVersion = 1;
    public const string FileExtension = ".swcad";

    public int FormatVersion { get; set; } = CurrentFormatVersion;
    /// <summary>Set at the first save; the saved versions of the project are found by it when the file is renamed or moved.</summary>
    public string? Id { get; set; }
    public string Name { get; set; } = "Untitled";
    public string Author { get; set; } = "";
    /// <summary>Category, e.g. "Shirt", "Trousers".</summary>
    public string Category { get; set; } = "";
    /// <summary>"men", "women", "unisex", "kids".</summary>
    public string Audience { get; set; } = "unisex";
    /// <summary>
    /// What is being sewn: <see cref="ProjectKinds.Garment"/> (worn, shown on the mannequin) or
    /// <see cref="ProjectKinds.Object"/> (a bag, pouch, pillow, toy, blanket…: sewn up and shown standing on its own).
    /// </summary>
    public string Kind { get; set; } = ProjectKinds.Garment;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsObject => Kind == ProjectKinds.Object;
    /// <summary>1 (easy) .. 5 (expert).</summary>
    public int Difficulty { get; set; } = 1;
    /// <summary>Short summary shown on the start page (plain text).</summary>
    public string Summary { get; set; } = "";
    /// <summary>Formatted (Markdown) description / sewing notes for the whole project.</summary>
    public string Description { get; set; } = "";

    /// <summary>Body measurements (inputs) such as waist, chest. Values are defaults.</summary>
    public List<Measurement> Measurements { get; set; } = [];
    /// <summary>Derived values (formulas), e.g. "ease = 6", "frontWidth = chest/4 + ease/4".</summary>
    public List<Variable> Variables { get; set; } = [];
    /// <summary>Named sets of measurement values (people / sizes).</summary>
    public List<MeasurementProfile> Profiles { get; set; } = [];
    /// <summary>Name of the profile currently used for evaluation; empty means defaults.</summary>
    public string ActiveProfile { get; set; } = "";

    public List<Piece> Pieces { get; set; } = [];
    public List<Material> Materials { get; set; } = [];
    public List<Accessory> Accessories { get; set; } = [];
    public List<Embroidery> Embroideries { get; set; } = [];
    public List<Seam> Seams { get; set; } = [];
    public List<InstructionStep> Instructions { get; set; } = [];
    /// <summary>Pictures used by instruction figures.</summary>
    public List<ProjectImage> Images { get; set; } = [];
    /// <summary>A photo or scan under the drawing, to be traced; null when there is none.</summary>
    public Underlay? Underlay { get; set; }

    /// <summary>Default thread colour (hex #RRGGBB) for seams that do not define their own.</summary>
    public string ThreadColor { get; set; } = "#2B2B2B";
    /// <summary>Mannequin / garment fit settings used by the 3D preview.</summary>
    public PreviewSettings Preview { get; set; } = new();

    /// <summary>A shallow copy whose pictures have no data. It has no id either: that belongs to the file, not to a state of the pattern.</summary>
    internal Project WithoutPictures()
    {
        var copy = (Project)MemberwiseClone();
        copy.Id = null;
        copy.Images = [.. Images.Select(i => new ProjectImage { Id = i.Id, Name = i.Name, MimeType = i.MimeType, Width = i.Width, Height = i.Height })];
        return copy;
    }

    public Piece? FindPiece(string id) => Pieces.FirstOrDefault(p => p.Id == id);
    public Material? FindMaterial(string id) => Materials.FirstOrDefault(m => m.Id == id);
    public ProjectImage? FindImage(string? id) => id == null ? null : Images.FirstOrDefault(i => i.Id == id);
    public MeasurementProfile? FindProfile(string name) => Profiles.FirstOrDefault(p => p.Name == name);
}

public sealed class Measurement
{
    public string Name { get; set; } = "";
    public double Value { get; set; }
    /// <summary>Human description, e.g. "Waist circumference at the narrowest point".</summary>
    public string Description { get; set; } = "";
}

public sealed class Variable
{
    public string Name { get; set; } = "";
    public string Formula { get; set; } = "0";
    public string Description { get; set; } = "";
}

public sealed class MeasurementProfile
{
    public string Name { get; set; } = "";
    public Dictionary<string, double> Values { get; set; } = [];
    /// <summary>Set on a profile made from "My measurements": the name of that person. Sizes have none.</summary>
    public string? Person { get; set; }
}

public sealed class PreviewSettings
{
    /// <summary>"male" or "female" mannequin.</summary>
    public string Mannequin { get; set; } = "male";
    /// <summary>Background colour of the 3D view.</summary>
    public string Background { get; set; } = "#ECEFF3";
    /// <summary>Show a hood folded down on the back instead of up over the head.</summary>
    public bool HoodDown { get; set; }
}

public static class ProjectKinds
{
    public const string Garment = "garment";
    public const string Object = "object";
    public static readonly string[] All = [Garment, Object];
}
