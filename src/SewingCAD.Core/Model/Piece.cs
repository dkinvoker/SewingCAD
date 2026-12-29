namespace SewingCAD.Core.Model;

/// <summary>A single pattern piece (e.g. "Front", "Sleeve").</summary>
public sealed class Piece
{
    /// <summary>Starts with a letter, so that formulas can refer to the piece by it.</summary>
    public string Id { get; set; } = NewId();
    public string Name { get; set; } = "Piece";
    /// <summary>Material used for this piece (id in <see cref="Project.Materials"/>).</summary>
    public string MaterialId { get; set; } = "";
    /// <summary>How many times to cut the piece.</summary>
    public int CutCount { get; set; } = 1;
    /// <summary>Cut on fold along the segment marked <see cref="Segment.IsFold"/>.</summary>
    public bool CutOnFold { get; set; }
    /// <summary>Cut mirrored pairs (left/right).</summary>
    public bool MirroredPair { get; set; }
    /// <summary>Default seam allowance (formula, cm).</summary>
    public string SeamAllowance { get; set; } = "1";
    public string Notes { get; set; } = "";
    /// <summary>Where the piece is drawn on the drafting canvas (cm). Does not change the shape.</summary>
    public double LayoutX { get; set; }
    public double LayoutY { get; set; }

    /// <summary>Named points. Coordinates are formulas.</summary>
    public List<PatternPoint> Points { get; set; } = [];
    /// <summary>Outline segments in order; consecutive segments share end/start points, forming a closed loop.</summary>
    public List<Segment> Outline { get; set; } = [];
    /// <summary>Internal lines: darts, pocket placement, fold lines, etc.</summary>
    public List<Segment> InternalLines { get; set; } = [];
    /// <summary>Point names where notches are placed.</summary>
    public List<string> Notches { get; set; } = [];
    /// <summary>Two point names defining the grainline arrow.</summary>
    public List<string> Grainline { get; set; } = [];
    /// <summary>Where on the body the piece sits (used by the 3D preview).</summary>
    public Placement Placement { get; set; } = new();

    public static string NewId() => "p" + Guid.NewGuid().ToString("N")[..7];

    public PatternPoint? FindPoint(string name) => Points.FirstOrDefault(p => p.Name == name);
}

/// <summary>A point of a piece. X and Y are formulas that may reference measurements, variables and
/// other points of the same piece (<c>A.x</c>, <c>A.y</c>) or of other pieces (<c>Front.A.x</c>).</summary>
public sealed class PatternPoint
{
    public string Name { get; set; } = "";
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    /// <summary>Construction/control points are hidden on printouts.</summary>
    public bool IsConstruction { get; set; }
    /// <summary>Only a formula for other points (the original of a moved point, an angle); never drawn.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsHidden { get; set; }
}

public enum SegmentKind
{
    Line,
    /// <summary>Quadratic Bézier with one control point (<see cref="Segment.Control1"/>).</summary>
    Quadratic,
    /// <summary>Cubic Bézier with two control points.</summary>
    Cubic,
}

public sealed class Segment
{
    public SegmentKind Kind { get; set; } = SegmentKind.Line;
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string? Control1 { get; set; }
    public string? Control2 { get; set; }
    /// <summary>Overrides the piece seam allowance for this edge (formula). "0" = no allowance (e.g. hem finished edge).</summary>
    public string? SeamAllowance { get; set; }
    /// <summary>Edge lies on the fabric fold (no allowance, mirrored when cut).</summary>
    public bool IsFold { get; set; }
    /// <summary>Optional label, e.g. "side seam", "hem".</summary>
    public string Label { get; set; } = "";
}

/// <summary>Placement of a piece on the mannequin for the 3D preview.</summary>
public sealed class Placement
{
    /// <summary>
    /// Body region used by the 3D preview: front, back, sleeve-left, sleeve-right, collar, cuff-left, cuff-right, waistband,
    /// hood, leg-front, leg-back, pocket (anything sewn on top of the torso) or flat (not shown).
    /// For objects (<see cref="Project.IsObject"/>) the region is ignored except: flat (not shown) and strap (a handle:
    /// a loop whose ends are sewn to the top edge of the object, <see cref="Offset"/> cm left and right of its middle).
    /// </summary>
    public string Region { get; set; } = "front";
    /// <summary>Vertical position of the piece top on the body, in cm from the neck base (positive = down).</summary>
    public double Top { get; set; }
    /// <summary>Horizontal offset in cm from the body centre line (for pockets: arc length from centre front to the piece's left edge).</summary>
    public double Offset { get; set; }
    /// <summary>Mirror the piece horizontally when placed (e.g. left front).</summary>
    public bool Mirror { get; set; }
    /// <summary>Hide in the 3D preview (e.g. interfacing).</summary>
    public bool Hidden { get; set; }
    /// <summary>The piece is folded in half lengthwise when sewn (rib bands, cuffs, waistbands): shown at half height in 3D.</summary>
    public bool Folded { get; set; }
}
