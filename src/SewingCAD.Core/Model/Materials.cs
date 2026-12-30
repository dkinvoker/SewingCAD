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
    /// <summary>The fabric is cut folded lengthwise, two layers at once; the cutting plan shows it folded.</summary>
    public bool CutFolded { get; set; }
    /// <summary>How folded fabric is laid, see <see cref="FoldLayouts"/>; null = whichever needs less fabric in the size being cut.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? FoldLayout { get; set; }
    /// <summary>How much the fabric shrinks in the first wash, %; the length to buy grows by it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Shrinkage { get; set; }
    public string Notes { get; set; } = "";
}

/// <summary>Ways of laying fabric that is cut folded (<see cref="Material.CutFolded"/>).</summary>
public static class FoldLayouts
{
    /// <summary>Folded once, selvedge on selvedge.</summary>
    public const string Half = "half";
    /// <summary>Both selvedges folded in to the middle: two folds, so that front and back lie side by side on a fold.</summary>
    public const string Middle = "middle";

    public static readonly string[] All = [Half, Middle];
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
    /// <summary>Fusible interfacing: bought by the metre, ironed to the wrong side.</summary>
    public const string Interfacing = "interfacing";

    public static readonly string[] All =
    [
        Cotton, Denim, Linen, Wool, Tweed, Silk, Jersey, Fleece, Leather, Corduroy, Canvas, Oxford, Flannel, Satin, Knit, Interfacing,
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
    /// <summary>Further edges on side A, in sewing order (e.g. a waistband sewn to the front and the back).</summary>
    public List<SeamEdge> MoreA { get; set; } = [];
    /// <summary>Further edges on side B, in sewing order.</summary>
    public List<SeamEdge> MoreB { get; set; } = [];
    /// <summary>
    /// Intended difference between side A and side B: a formula in cm ("3") or a percentage of side B ("-15%", stretched
    /// ribbing). Empty = the sides should have the same length.
    /// </summary>
    public string? Ease { get; set; }
    /// <summary>Thread colour (#RRGGBB), empty = project default.</summary>
    public string ThreadColor { get; set; } = "";
    /// <summary>Visible topstitching rows on the outside (0 = none).</summary>
    public int TopstitchRows { get; set; }
    /// <summary>Distance of topstitching from the seam, cm.</summary>
    public double TopstitchDistance { get; set; } = 0.6;
    /// <summary>Stitch length in mm.</summary>
    public double StitchLength { get; set; } = 2.5;
}

/// <summary>An outline edge taking part in a seam.</summary>
public sealed class SeamEdge
{
    public string Piece { get; set; } = "";
    /// <summary>Index of the outline segment.</summary>
    public int Edge { get; set; }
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
    /// <summary>For linear accessories (zipper, ribbon, fringe, elastic): end position.</summary>
    public string? X2 { get; set; }
    public string? Y2 { get; set; }
    /// <summary>
    /// Formula of the length to cut of a cord, ribbon, lace, fringe or elastic when it is not the drawn one: a cord runs on through its
    /// tunnel. "0" when there is nothing to buy (a bow of the fabric). Null = the distance between its ends.
    /// </summary>
    public string? CutLength { get; set; }
    /// <summary>Size in cm (button diameter, ribbon width, patch size).</summary>
    public double Size { get; set; } = 1.2;
    public string Color { get; set; } = "#F2F2F2";
    /// <summary>plastic, metal, wood, horn, pearl, fabric, leather.</summary>
    public string Finish { get; set; } = "plastic";
    /// <summary>Repeat count along the line from (X,Y) to (X2,Y2) — e.g. 7 buttons on a placket.</summary>
    public int Count { get; set; } = 1;
    /// <summary>
    /// How many finished parts get these (2 for a button on each of two cuffs): the shopping list counts
    /// <see cref="Count"/> × this. Not the cut count: a cuff or flap may be cut in two layers.
    /// </summary>
    public int Sets { get; set; } = 1;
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
    /// <summary>Elastic: placed from (X,Y) to (X2,Y2); that distance is the length to cut unless <see cref="Accessory.CutLength"/> gives another, <see cref="Accessory.Size"/> its width.</summary>
    public const string Elastic = "elastic";

    /// <summary>Runs from one place to another, so it needs an end as well as a start.</summary>
    public static bool IsLinear(string type) => type is Zipper || IsCutToLength(type);

    /// <summary>Bought and cut by length; its <see cref="Accessory.Size"/> is only the width.</summary>
    public static bool IsCutToLength(string type) => type is Ribbon or Fringe or Lace or Drawstring or Elastic;

    public static readonly string[] All = [Button, Zipper, Ribbon, Patch, Snap, Clip, Fringe, Rivet, Buckle, Drawstring, Lace, Label, Elastic];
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
    /// <summary>Illustrations of the step (drawn from the pattern, cross-sections, machine settings, pictures).</summary>
    public List<StepFigure> Figures { get; set; } = [];
    /// <summary>What the step was written for, see <see cref="StepRoles"/>; null for a step of the author.</summary>
    public string? Role { get; set; }
    /// <summary>
    /// Signature of the text as the program wrote it. While it fits <see cref="Body"/>, nobody has edited the step and completing the
    /// instructions may bring it up to date.
    /// </summary>
    public string? Drafted { get; set; }
}

/// <summary>What a step written by the program is about. It finds the step again to complete it, also when it was renamed.</summary>
public static class StepRoles
{
    public const string Cutting = "cutting";
    public const string Interfacing = "interfacing";
    public const string Darts = "darts";
    public const string Pocket = "pocket";
    public const string Zip = "zip";
    public const string Fly = "fly";
    public const string Waistband = "waistband";
    public const string Seam = "seam";
    public const string OtherPieces = "pieces";
    public const string Notions = "notions";
    public const string Finishing = "finishing";

    /// <summary>Written by an assistant that made the pieces: a new draft cannot replace what it says.</summary>
    public static bool IsAssistant(string? role) => role is Pocket or Zip or Fly or Waistband;
}

/// <summary>Kinds of <see cref="StepFigure"/>.</summary>
public static class FigureKinds
{
    /// <summary>Pieces drawn from the pattern: right/wrong side, stitching lines, pins, arrows.</summary>
    public const string Diagram = "diagram";
    /// <summary>Schematic cross-section of a seam or hem (see <see cref="SectionTypes"/>).</summary>
    public const string Section = "section";
    /// <summary>Sewing machine settings card.</summary>
    public const string Machine = "machine";
    /// <summary>A picture stored in the project (<see cref="Project.Images"/>).</summary>
    public const string Image = "image";
    /// <summary>Cutting plan of one material (or all).</summary>
    public const string Cutting = "cutting";

    public static readonly string[] All = [Diagram, Section, Machine, Image, Cutting];
}

/// <summary>An illustration of an instruction step.</summary>
public sealed class StepFigure
{
    /// <summary>See <see cref="FigureKinds"/>.</summary>
    public string Kind { get; set; } = FigureKinds.Diagram;
    public string Caption { get; set; } = "";
    /// <summary>For <see cref="FigureKinds.Image"/>: id of the picture in <see cref="Project.Images"/>.</summary>
    public string? ImageId { get; set; }
    /// <summary>For diagrams: pieces shown.</summary>
    public List<FigurePiece> Pieces { get; set; } = [];
    /// <summary>For diagrams: stitching lines.</summary>
    public List<FigureStitch> Stitches { get; set; } = [];
    /// <summary>For diagrams: arrows, labels, fold and press marks.</summary>
    public List<FigureMark> Marks { get; set; } = [];
    /// <summary>For diagrams: draw pins along stitched edges.</summary>
    public bool Pins { get; set; }
    /// <summary>For <see cref="FigureKinds.Section"/>: see <see cref="SectionTypes"/>.</summary>
    public string? Section { get; set; }
    /// <summary>For <see cref="FigureKinds.Machine"/>.</summary>
    public MachineSettings? Machine { get; set; }
    /// <summary>For <see cref="FigureKinds.Cutting"/>: material id (empty = first material).</summary>
    public string? MaterialId { get; set; }
}

/// <summary>A piece drawn in a step diagram.</summary>
public sealed class FigurePiece
{
    public string PieceId { get; set; } = "";
    /// <summary>"right" (right side of the fabric up, shaded) or "wrong" (wrong side up, white).</summary>
    public string Side { get; set; } = "right";
    /// <summary>
    /// Optional "pieceId:edgeIndex": lay this piece on top of that edge, right sides together, with its own <see cref="Edge"/>
    /// on the edge (start matched to start). Otherwise the piece is placed automatically next to the previous one.
    /// </summary>
    public string? AlignTo { get; set; }
    /// <summary>Outline edge index used with <see cref="AlignTo"/>.</summary>
    public int Edge { get; set; } = -1;
    /// <summary>Rotation in degrees (multiples of 90 are typical).</summary>
    public double Rotation { get; set; }
    /// <summary>Mirror horizontally (the other piece of a pair).</summary>
    public bool Mirror { get; set; }
    /// <summary>Show fusible interfacing (dotted) on the piece.</summary>
    public bool Interfacing { get; set; }
    /// <summary>Extra manual offset (cm) after automatic placement.</summary>
    public double DX { get; set; }
    public double DY { get; set; }
}

/// <summary>A stitching line along an outline edge.</summary>
public sealed class FigureStitch
{
    public string PieceId { get; set; } = "";
    public int Edge { get; set; }
    /// <summary>Distance from the cut edge in cm; negative = the seam allowance of the edge.</summary>
    public double Offset { get; set; } = -1;
    /// <summary>See <see cref="StitchStyles"/>.</summary>
    public string Style { get; set; } = StitchStyles.Seam;
    /// <summary>Part of the edge stitched (0..1).</summary>
    public double From { get; set; }
    public double To { get; set; } = 1;
}

public static class StitchStyles
{
    public const string Seam = "seam";
    public const string Topstitch = "topstitch";
    public const string Edgestitch = "edgestitch";
    public const string Zigzag = "zigzag";
    public const string Overlock = "overlock";
    public const string Baste = "baste";
    public const string Gather = "gather";
    public const string TwinNeedle = "twin-needle";

    public static readonly string[] All = [Seam, Topstitch, Edgestitch, Zigzag, Overlock, Baste, Gather, TwinNeedle];
}

/// <summary>Annotation of a step diagram. Coordinates are in cm of the piece given by <see cref="PieceId"/> (or of the figure).</summary>
public sealed class FigureMark
{
    /// <summary>"arrow", "label", "fold" (dash-dot line), "press" (iron hint), "match" (notch match).</summary>
    public string Type { get; set; } = "arrow";
    public string PieceId { get; set; } = "";
    /// <summary>Optional point name used as the start (piece coordinates).</summary>
    public string? Point { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Cross-section drawings of common seams and hems.</summary>
public static class SectionTypes
{
    public const string PlainSeamOpen = "seam-open";
    public const string PlainSeamSide = "seam-side";
    public const string OverlockedSeam = "seam-overlock";
    public const string FrenchSeam = "seam-french";
    public const string FlatFelledSeam = "seam-flat-felled";
    public const string TopstitchedSeam = "seam-topstitched";
    public const string DoubleFoldHem = "hem-double";
    public const string SingleFoldHem = "hem-single";
    /// <summary>Hem turned up once and held by a stitch that does not show on the right side.</summary>
    public const string BlindHem = "hem-blind";
    public const string FoldedBand = "band-folded";
    public const string Facing = "facing-understitched";
    public const string Binding = "binding";
    public const string Enclosed = "enclosed-edge";
    /// <summary>An enclosed edge with interfacing on the upper side (collar, stand, cuff, flap).</summary>
    public const string EnclosedInterfaced = "enclosed-interfaced";
    public const string WaistBand = "band-waist";
    public const string CuffBand = "band-cuff";
    public const string PlacketBand = "band-placket";
    public const string Strap = "strap";
    /// <summary>Crotch seam of trousers: one leg turned right side out inside the other.</summary>
    public const string LegInLeg = "leg-in-leg";
    public const string InvisibleZip = "zip-invisible";
    public const string TopstitchedZip = "zip-topstitched";

    public static readonly string[] All =
    [
        PlainSeamOpen, PlainSeamSide, OverlockedSeam, FrenchSeam, FlatFelledSeam, TopstitchedSeam,
        DoubleFoldHem, SingleFoldHem, BlindHem, FoldedBand, Facing, Binding, Enclosed,
        EnclosedInterfaced, WaistBand, CuffBand, PlacketBand, Strap, LegInLeg, InvisibleZip, TopstitchedZip,
    ];
}

/// <summary>Sewing machine settings shown as a card in the instructions.</summary>
public sealed class MachineSettings
{
    /// <summary>"straight", "zigzag", "stretch", "overlock", "coverstitch", "twin-needle", "blind-hem", "buttonhole", "bartack".</summary>
    public string Stitch { get; set; } = "straight";
    /// <summary>Stitch length in mm (0 = not applicable).</summary>
    public double Length { get; set; } = 2.5;
    /// <summary>Stitch width in mm (0 = not applicable).</summary>
    public double Width { get; set; }
    /// <summary>Needle, e.g. "80/12 universal", "90/14 jeans".</summary>
    public string Needle { get; set; } = "";
    /// <summary>Presser foot, e.g. "standard", "zipper", "edge".</summary>
    public string Foot { get; set; } = "";
    /// <summary>Thread, e.g. "polyester 120".</summary>
    public string Thread { get; set; } = "";
    /// <summary>Extra hint (tension, differential feed...).</summary>
    public string Notes { get; set; } = "";
}

public static class MachineStitches
{
    public static readonly string[] All = ["straight", "zigzag", "stretch", "overlock", "coverstitch", "twin-needle", "blind-hem", "buttonhole", "bartack"];
}

/// <summary>A picture embedded in the project (JPEG or PNG, base64).</summary>
public sealed class ProjectImage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    /// <summary>"image/jpeg" or "image/png".</summary>
    public string MimeType { get; set; } = "image/jpeg";
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Base64 encoded file contents.</summary>
    public string Data { get; set; } = "";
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
