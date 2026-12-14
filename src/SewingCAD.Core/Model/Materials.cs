namespace SewingCAD.Core.Model;

/// <summary>Fabric or other material used by pieces.</summary>
public sealed class Material
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Cotton";
    /// <summary>Fabric type; selects the texture in the 3D preview. See <see cref="FabricTypes"/>.</summary>
    public string Fabric { get; set; } = FabricTypes.Cotton;
    /// <summary>Base colour (#RRGGBB).</summary>
    public string Color { get; set; } = "#FFFFFF";
    /// <summary>Optional secondary colour for patterns (stripes, checks).</summary>
    public string? PatternColor { get; set; }
    /// <summary>none, stripes, checks, dots, herringbone.</summary>
    public string Pattern { get; set; } = "none";
    /// <summary>Optional weight in g/m².</summary>
    public double? Gsm { get; set; }
    /// <summary>Fabric width in cm (used for yardage estimate).</summary>
    public double Width { get; set; } = 150;
    public string Notes { get; set; } = "";
}

public static class FabricTypes
{
    public const string Cotton = "cotton";
    public const string Denim = "denim";
    public const string Linen = "linen";
    public const string Wool = "wool";
    public const string Tweed = "tweed";
    public const string Silk = "silk";
    public const string Jersey = "jersey";
    public const string Fleece = "fleece";
    public const string Leather = "leather";
    public const string Corduroy = "corduroy";
    public const string Canvas = "canvas";
    public const string Oxford = "oxford";
    public const string Flannel = "flannel";
    public const string Satin = "satin";
    public const string Knit = "knit";

    public static readonly string[] All =
    [
        Cotton, Denim, Linen, Wool, Tweed, Silk, Jersey, Fleece, Leather, Corduroy, Canvas, Oxford, Flannel, Satin, Knit,
    ];
}

/// <summary>A seam joining two edges; used by instructions and to draw stitches in the 3D preview.</summary>
public sealed class Seam
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string PieceA { get; set; } = "";
    /// <summary>Index of the outline segment of piece A.</summary>
    public int EdgeA { get; set; }
    public string PieceB { get; set; } = "";
    public int EdgeB { get; set; }
    /// <summary>Thread colour (#RRGGBB), empty = project default.</summary>
    public string ThreadColor { get; set; } = "";
    /// <summary>Visible topstitching rows on the outside (0 = none).</summary>
    public int TopstitchRows { get; set; }
    /// <summary>Distance of topstitching from the seam, cm.</summary>
    public double TopstitchDistance { get; set; } = 0.6;
    /// <summary>Stitch length in mm.</summary>
    public double StitchLength { get; set; } = 2.5;
}

/// <summary>Buttons, zippers, ribbons, patches, snaps, fringes and other notions.</summary>
public sealed class Accessory
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    /// <summary>See <see cref="AccessoryTypes"/>.</summary>
    public string Type { get; set; } = AccessoryTypes.Button;
    public string Name { get; set; } = "";
    public string PieceId { get; set; } = "";
    /// <summary>Position on the piece (cm, piece coordinates) — formulas.</summary>
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    /// <summary>For linear accessories (zipper, ribbon, fringe): end position.</summary>
    public string? X2 { get; set; }
    public string? Y2 { get; set; }
    /// <summary>Size in cm (button diameter, ribbon width, patch size).</summary>
    public double Size { get; set; } = 1.2;
    public string Color { get; set; } = "#F2F2F2";
    /// <summary>plastic, metal, wood, horn, pearl, fabric, leather.</summary>
    public string Finish { get; set; } = "plastic";
    /// <summary>Repeat count along the line from (X,Y) to (X2,Y2) — e.g. 7 buttons on a placket.</summary>
    public int Count { get; set; } = 1;
    /// <summary>Optional text (patch label).</summary>
    public string Text { get; set; } = "";
}

public static class AccessoryTypes
{
    public const string Button = "button";
    public const string Zipper = "zipper";
    public const string Ribbon = "ribbon";
    public const string Patch = "patch";
    public const string Snap = "snap";
    public const string Clip = "clip";
    public const string Fringe = "fringe";
    public const string Rivet = "rivet";
    public const string Buckle = "buckle";
    public const string Drawstring = "drawstring";
    public const string Lace = "lace";
    public const string Label = "label";

    public static readonly string[] All = [Button, Zipper, Ribbon, Patch, Snap, Clip, Fringe, Rivet, Buckle, Drawstring, Lace, Label];
}

/// <summary>Free-hand embroidery on a piece. Strokes are in piece coordinates (cm).</summary>
public sealed class Embroidery
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Embroidery";
    public string PieceId { get; set; } = "";
    public List<EmbroideryStroke> Strokes { get; set; } = [];
}

public sealed class EmbroideryStroke
{
    /// <summary>running, backstitch, satin, chain, stem, cross, french-knot, fill.</summary>
    public string Stitch { get; set; } = "satin";
    public string Color { get; set; } = "#C0392B";
    /// <summary>Stroke width in mm (satin column width / thread thickness).</summary>
    public double Width { get; set; } = 2;
    /// <summary>Flat list of coordinates x0,y0,x1,y1,... in piece cm.</summary>
    public List<double> Points { get; set; } = [];
    /// <summary>Closed shape (for fill / outlines).</summary>
    public bool Closed { get; set; }
}

/// <summary>One step of the sewing instructions.</summary>
public sealed class InstructionStep
{
    public string Title { get; set; } = "";
    /// <summary>Markdown text.</summary>
    public string Body { get; set; } = "";
    /// <summary>Pieces involved in this step (shown/highlighted).</summary>
    public List<string> Pieces { get; set; } = [];
    /// <summary>Seams sewn in this step.</summary>
    public List<string> Seams { get; set; } = [];
    /// <summary>Optional 3D pose of pieces at this step: piece id -> transform.</summary>
    public Dictionary<string, PieceTransform> Poses { get; set; } = [];
}

public sealed class PieceTransform
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    /// <summary>Rotation in degrees around X, Y, Z axes.</summary>
    public double RotX { get; set; }
    public double RotY { get; set; }
    public double RotZ { get; set; }
    /// <summary>Show the piece flipped (wrong side up).</summary>
    public bool Flipped { get; set; }
}
