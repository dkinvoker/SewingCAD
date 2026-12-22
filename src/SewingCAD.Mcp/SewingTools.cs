using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Mcp;

/// <summary>State shared by all tool calls of one MCP session: the open project and its file.</summary>
public sealed class McpSession
{
    public Project? Project { get; set; }
    public string? Path { get; set; }
    public bool AutoSave { get; set; } = true;

    public Project Require() =>
        Project ?? throw new EditException("No project is open. Call new_project, open_project or open_sample first.");
}

/// <summary>
/// MCP tools exposing every SewingCAD feature to AI agents. All lengths are in centimetres; coordinates are y-down.
/// Mutating tools auto-save to the project file (so the desktop app, which watches the file, refreshes live).
/// </summary>
[McpServerToolType]
public sealed class SewingTools(McpSession session)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    // ------------------------------------------------------------------ helpers

    private string Mutate(Action<Project> action, Func<Project, object?>? result = null)
    {
        var p = session.Require();
        var backup = ProjectSerializer.Serialize(p);
        try
        {
            action(p);
        }
        catch (Exception ex) when (ex is EditException or Core.Expressions.ExpressionException or ArgumentException)
        {
            session.Project = ProjectSerializer.Deserialize(backup);
            return Error(ex.Message);
        }
        if (session.AutoSave && session.Path != null) ProjectSerializer.Save(p, session.Path);
        var ev = ProjectEvaluator.Evaluate(p);
        var obj = new JsonObject
        {
            ["ok"] = true,
            ["saved"] = session.AutoSave && session.Path != null,
        };
        if (result?.Invoke(p) is { } r) obj["result"] = JsonSerializer.SerializeToNode(r, r.GetType(), Json);
        var errors = ev.AllErrors.Select(e => e.ToString()).ToList();
        if (errors.Count > 0) obj["problems"] = new JsonArray(errors.Select(e => (JsonNode)e!).ToArray());
        return obj.ToJsonString();
    }

    private static string Error(string message) => new JsonObject { ["ok"] = false, ["error"] = message }.ToJsonString();

    private static string Ok(object value) => JsonSerializer.Serialize(value, value.GetType(), Json);

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ guide & files

    [McpServerTool(Name = "get_guide", ReadOnly = true)]
    [Description("Explains how SewingCAD projects work (coordinates, formulas, pieces, seams, materials, 3D placement) and the recommended workflow. Read this first.")]
    public static string GetGuide() => Guide.Text;

    [McpServerTool(Name = "list_samples", ReadOnly = true)]
    [Description("Lists the built-in sample projects (shirts, trousers, bags...). Studying a similar sample is the fastest way to learn the conventions.")]
    public static string ListSamples() => Ok(SampleLibrary.List());

    [McpServerTool(Name = "open_sample")]
    [Description("Opens a built-in sample as the current project. If savePath is given, it is saved there and further edits auto-save.")]
    public string OpenSample([Description("Sample id from list_samples")] string id, [Description("Optional .swcad path to save a copy to")] string? savePath = null)
    {
        try
        {
            session.Project = SampleLibrary.Load(id);
            session.Path = savePath;
            if (savePath != null) ProjectSerializer.Save(session.Project, savePath);
            return GetProject();
        }
        catch (FileNotFoundException ex)
        {
            return Error(ex.Message);
        }
    }

    [McpServerTool(Name = "new_project")]
    [Description("Creates a new project and makes it current. Standard body measurements (height, chest, waist, hip, neck, shoulder, backWidth, backLength, armLength, upperArm, wrist, inseam, thigh, rise, head) are added with average adult values.")]
    public string NewProject(
        [Description("Path of the .swcad file to create (auto-saved on every change). Use an absolute path.")] string path,
        [Description("Project name")] string name,
        [Description("men, women, unisex or kids")] string audience = "men",
        [Description("Language of descriptions: pl or en")] string language = "en")
    {
        var p = ProjectTemplates.Blank(language == "pl", audience);
        p.Name = name;
        p.Description = "";
        session.Project = p;
        session.Path = path;
        ProjectSerializer.Save(p, path);
        return GetProject();
    }

    [McpServerTool(Name = "open_project")]
    [Description("Opens an existing .swcad file and makes it current.")]
    public string OpenProject([Description("Absolute path of the .swcad file")] string path)
    {
        try
        {
            session.Project = ProjectSerializer.Load(path);
            session.Path = path;
            return GetProject();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return Error(ex.Message);
        }
    }

    [McpServerTool(Name = "save_project")]
    [Description("Saves the current project (optionally to a new path, which becomes the current file).")]
    public string SaveProject([Description("Optional new path")] string? path = null)
    {
        var p = session.Require();
        session.Path = path ?? session.Path ?? throw new EditException("No path: pass a path");
        ProjectSerializer.Save(p, session.Path);
        return Ok(new { ok = true, path = session.Path });
    }

    [McpServerTool(Name = "set_autosave")]
    [Description("Turns auto-saving after each change on or off (default on).")]
    public string SetAutoSave(bool enabled)
    {
        session.AutoSave = enabled;
        return Ok(new { ok = true, autosave = enabled });
    }

    [McpServerTool(Name = "get_project", ReadOnly = true)]
    [Description("Returns a compact overview of the current project with evaluated values: measurements, variables, pieces (points with formulas and evaluated coordinates, edges with lengths), materials, seams, notions and problems.")]
    public string GetProject()
    {
        var p = session.Require();
        var ev = ProjectEvaluator.Evaluate(p);
        var obj = new
        {
            file = session.Path,
            p.Name, p.Summary, p.Category, p.Audience, p.Difficulty, p.ActiveProfile,
            measurements = p.Measurements.Select(m => new { m.Name, value = ev.Values.GetValueOrDefault(m.Name, m.Value), m.Description }),
            variables = p.Variables.Select(v => new { v.Name, v.Formula, value = ev.Values.TryGetValue(v.Name, out var x) ? N(x) : "error" }),
            profiles = p.Profiles.Select(x => x.Name),
            materials = p.Materials.Select(m => new { m.Id, m.Name, m.Fabric, m.Color, m.Gsm, m.Pattern }),
            pieces = ev.Pieces.Select(ep => new
            {
                ep.Source.Id, ep.Source.Name, ep.Source.MaterialId, ep.Source.CutCount, ep.Source.CutOnFold, ep.Source.SeamAllowance,
                placement = ep.Source.Placement,
                size = $"{N(ep.Bounds.Width)} x {N(ep.Bounds.Height)} cm",
                points = ep.Source.Points.Select(pt => new
                {
                    pt.Name, pt.X, pt.Y, construction = pt.IsConstruction, hidden = pt.IsHidden,
                    at = ep.Points.TryGetValue(pt.Name, out var v) ? $"{N(v.X)}, {N(v.Y)}" : "error",
                }),
                outline = ep.Source.Outline.Select((s, i) => new
                {
                    index = i, s.From, s.To, kind = s.Kind.ToString(), s.Control1, s.Control2, s.SeamAllowance, fold = s.IsFold, s.Label,
                    length = ep.Edges.FirstOrDefault(e => e.Source == s) is { } e ? N(e.Length) : "error",
                }),
                internalLines = ep.Source.InternalLines.Select((s, i) => new { index = i, s.From, s.To, kind = s.Kind.ToString(), s.Control1, s.Control2, s.Label }),
                darts = Darts.Find(ep).Select(d => new { tip = d.Tip, edge = d.Edge, width = N(d.Width), depth = N(d.Depth) }),
                ep.Source.Notches, ep.Source.Grainline,
            }),
            seams = p.Seams.Select(s => new { s.Id, s.Name, s.PieceA, s.EdgeA, s.PieceB, s.EdgeB, s.MoreA, s.MoreB, s.Ease, s.ThreadColor, s.TopstitchRows }),
            accessories = p.Accessories.Select(a => new { a.Id, a.Type, a.Name, a.PieceId, a.X, a.Y, a.X2, a.Y2, a.Count, a.Size, a.Color, a.Finish }),
            embroideries = p.Embroideries.Select(e => new { e.Id, e.Name, e.PieceId, strokes = e.Strokes.Count }),
            instructions = p.Instructions.Select((s, i) => new { index = i, s.Title, s.Pieces }),
            problems = ev.AllErrors.Select(e => e.ToString()),
        };
        return Ok(obj);
    }

    [McpServerTool(Name = "get_project_json", ReadOnly = true)]
    [Description("Returns the complete project file content (JSON).")]
    public string GetProjectJson() => ProjectSerializer.Serialize(session.Require());

    [McpServerTool(Name = "replace_project_json")]
    [Description("Replaces the whole current project with the given JSON (same format as get_project_json). Useful for bulk edits.")]
    public string ReplaceProjectJson(string json)
    {
        try
        {
            var p = ProjectSerializer.Deserialize(json);
            session.Project = p;
            if (session.AutoSave && session.Path != null) ProjectSerializer.Save(p, session.Path);
            return Evaluate();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return Error(ex.Message);
        }
    }

    [McpServerTool(Name = "set_project_info")]
    [Description("Sets project metadata. Only given fields change. description and summary may use Markdown (description).")]
    public string SetProjectInfo(string? name = null, string? summary = null, string? category = null,
        [Description("men, women, unisex, kids")] string? audience = null, [Description("1-5")] int? difficulty = null,
        [Description("Markdown description / sewing notes")] string? description = null,
        [Description("Default thread colour #RRGGBB")] string? threadColor = null,
        [Description("male or female mannequin for 3D")] string? mannequin = null,
        [Description("3D: show the hood folded down on the back (true) or up over the head (false)")] bool? hoodDown = null,
        [Description("garment (worn, shown on the mannequin) or object (bag, pouch, pillow, toy, blanket: sewn up from exactly the listed seams, filled out and shown standing on its own)")] string? kind = null) =>
        Mutate(p =>
        {
            if (name != null) p.Name = name;
            if (summary != null) p.Summary = summary;
            if (category != null) p.Category = category;
            if (audience != null) p.Audience = audience;
            if (difficulty != null) p.Difficulty = Math.Clamp(difficulty.Value, 1, 5);
            if (description != null) p.Description = description;
            if (threadColor != null)
            {
                if (!ColorUtil.IsValid(threadColor)) throw new EditException("Invalid colour");
                p.ThreadColor = ColorUtil.Normalize(threadColor);
            }
            if (mannequin != null) p.Preview.Mannequin = mannequin;
            if (hoodDown != null) p.Preview.HoodDown = hoodDown.Value;
            if (kind != null)
            {
                if (!ProjectKinds.All.Contains(kind)) throw new EditException("kind must be garment or object");
                p.Kind = kind;
            }
        });

    // ------------------------------------------------------------------ measurements

    [McpServerTool(Name = "set_measurement")]
    [Description("Adds or updates a body measurement (cm). Names must be identifiers (letters, digits, _).")]
    public string SetMeasurement(string name, double value, string? description = null) =>
        Mutate(p => ProjectEditor.SetMeasurement(p, name, value, description));

    [McpServerTool(Name = "remove_measurement")]
    [Description("Removes a measurement.")]
    public string RemoveMeasurement(string name) => Mutate(p => ProjectEditor.RemoveMeasurement(p, name));

    [McpServerTool(Name = "set_variable")]
    [Description("Adds or updates a derived variable defined by a formula, e.g. name='ease' formula='8', or name='frontWidth' formula='chest/4 + ease/4'.")]
    public string SetVariable(string name, string formula, string? description = null) =>
        Mutate(p => ProjectEditor.SetVariable(p, name, formula, description));

    [McpServerTool(Name = "remove_variable")]
    [Description("Removes a variable.")]
    public string RemoveVariable(string name) => Mutate(p => ProjectEditor.RemoveVariable(p, name));

    [McpServerTool(Name = "set_profile")]
    [Description("Creates/updates a named measurement profile (a person or size) with values for some measurements, optionally making it active so the pattern is evaluated/printed for it.")]
    public string SetProfile(string name, [Description("Measurement values, e.g. {\"chest\": 104, \"waist\": 90}")] Dictionary<string, double> values, bool activate = true) =>
        Mutate(p => ProjectEditor.SetProfile(p, name, values, activate));

    [McpServerTool(Name = "set_active_profile")]
    [Description("Selects which profile is used for evaluation and printing. Empty string = default values.")]
    public string SetActiveProfile(string name) => Mutate(p => ProjectEditor.SetActiveProfile(p, name));

    [McpServerTool(Name = "evaluate_formula", ReadOnly = true)]
    [Description("Evaluates a formula in the project context (optionally within a piece so point references like A.x work).")]
    public string EvaluateFormula(string formula, string? piece = null)
    {
        var p = session.Require();
        try
        {
            var pc = piece == null ? null : ProjectEditor.GetPiece(p, piece);
            return Ok(new { ok = true, value = ProjectEvaluator.EvaluateFormula(p, formula, pc) });
        }
        catch (Exception ex) when (ex is EditException or Core.Expressions.ExpressionException)
        {
            return Error(ex.Message);
        }
    }

    // ------------------------------------------------------------------ pieces

    [McpServerTool(Name = "add_piece")]
    [Description("Adds an empty pattern piece. Give it a short identifier id (e.g. 'front') so other pieces can reference its points as front.A.x.")]
    public string AddPiece(string name, [Description("Identifier, e.g. front, back, sleeve")] string? id = null, string? materialId = null) =>
        Mutate(p => ProjectEditor.AddPiece(p, name, materialId, id), p => new { id = p.Pieces[^1].Id });

    [McpServerTool(Name = "add_rectangle_piece")]
    [Description("Adds a rectangular piece with points A(0,0) B(width,0) C(width,height) D(0,height) and a grainline. Width/height are formulas.")]
    public string AddRectanglePiece(string name, string width, string height, string? id = null, string? materialId = null) =>
        Mutate(p =>
        {
            var piece = ProjectTemplates.AddRectangle(p, name, width, height, id);
            if (materialId != null) ProjectEditor.AssignMaterial(p, piece.Id, materialId);
        }, p => new { id = p.Pieces[^1].Id });

    [McpServerTool(Name = "remove_piece")]
    [Description("Removes a piece (and its seams, notions, embroidery).")]
    public string RemovePiece(string piece) => Mutate(p => ProjectEditor.RemovePiece(p, piece));

    [McpServerTool(Name = "duplicate_piece")]
    [Description("Duplicates a piece under a new name.")]
    public string DuplicatePiece(string piece, string newName) =>
        Mutate(p => ProjectEditor.DuplicatePiece(p, piece, newName), p => new { id = p.Pieces[^1].Id });

    [McpServerTool(Name = "set_piece_properties")]
    [Description("Sets piece properties; only given values change. region (3D): front, back, sleeve-left, sleeve-right, collar, cuff-left, cuff-right, waistband, hood, leg-front, leg-back, pocket, neck (scarf around the neck), flat (not shown in 3D); for objects (kind=object) regions are ignored except flat and strap (a handle loop sewn to the top edge, offset = cm left/right of the middle; cut 2 = one handle per side). Objects: list every seam, a piece cut twice gives a front and a back copy; a seam between the same edge joins front to back, between two edges of one piece it closes that copy (boxed corners). Drafting conventions: torso/leg pieces have the centre line at x = 0; top = cm below the neck base of the piece's top edge (waist ≈ backLength); pocket offset = arc from centre front.")]
    public string SetPieceProperties(string piece, string? name = null, string? materialId = null, int? cutCount = null, bool? cutOnFold = null,
        bool? mirroredPair = null, [Description("Default seam allowance formula, cm")] string? seamAllowance = null, string? notes = null,
        [Description("Drafting canvas position")] double? layoutX = null, double? layoutY = null,
        string? region = null, [Description("cm below the neck base")] double? top = null, [Description("cm from body centre line")] double? offset = null,
        bool? mirror = null, bool? hidden3D = null,
        [Description("Folded in half lengthwise when sewn (rib bands, cuffs, waistbands): half height in 3D")] bool? folded = null) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            if (name != null) pc.Name = name;
            if (materialId != null) ProjectEditor.AssignMaterial(p, pc.Id, materialId);
            if (cutCount != null) pc.CutCount = Math.Max(1, cutCount.Value);
            if (cutOnFold != null) pc.CutOnFold = cutOnFold.Value;
            if (mirroredPair != null) pc.MirroredPair = mirroredPair.Value;
            if (seamAllowance != null)
            {
                if (!Core.Expressions.Expression.TryParse(seamAllowance, out _, out var err)) throw new EditException(err!);
                pc.SeamAllowance = seamAllowance;
            }
            if (notes != null) pc.Notes = notes;
            if (layoutX != null) pc.LayoutX = layoutX.Value;
            if (layoutY != null) pc.LayoutY = layoutY.Value;
            if (region != null) pc.Placement.Region = region;
            if (top != null) pc.Placement.Top = top.Value;
            if (offset != null) pc.Placement.Offset = offset.Value;
            if (mirror != null) pc.Placement.Mirror = mirror.Value;
            if (hidden3D != null) pc.Placement.Hidden = hidden3D.Value;
            if (region != null && !Core.Rendering.GarmentRenderer.Regions.Contains(region))
                throw new EditException($"Unknown region '{region}'. Known: {string.Join(", ", Core.Rendering.GarmentRenderer.Regions)}");
            if (folded != null) pc.Placement.Folded = folded.Value;
        });

    [McpServerTool(Name = "set_point")]
    [Description("Adds or updates a point of a piece. x and y are formulas using numbers, measurements, variables, other points of the piece (A.x, B.y) or of other pieces (back.A.x). Functions: sqrt abs min max sin cos tan (degrees) asin acos atan atan2 hypot round floor ceil pow clamp; constant pi. y grows downward.")]
    public string SetPoint(string piece, string name, string x, string y, [Description("Hidden helper/control point")] bool? construction = null) =>
        Mutate(p => ProjectEditor.SetPoint(p, piece, name, x, y, construction));

    [McpServerTool(Name = "set_points")]
    [Description("Adds or updates many points at once. points: list of {name, x, y, construction?}.")]
    public string SetPoints(string piece, List<PointInput> points) =>
        Mutate(p =>
        {
            foreach (var pt in points) ProjectEditor.SetPoint(p, piece, pt.Name, pt.X, pt.Y, pt.Construction);
        });

    [McpServerTool(Name = "move_points")]
    [Description("Moves several points of a piece together by dx, dy (cm; y grows downward). Formulas are kept and only shifted; points that depend on other moved points are not moved twice.")]
    public string MovePoints(string piece, List<string> names, double dx, double dy) => Mutate(p => ProjectEditor.MovePoints(p, piece, names, dx, dy));

    [McpServerTool(Name = "align_points")]
    [Description("Lines points up with a reference point: vertical=true gives them the same x (one above another), false the same y. They become references to that point, so they stay aligned in every size.")]
    public string AlignPoints(string piece, List<string> names, string reference, bool vertical) =>
        Mutate(p => ProjectEditor.AlignPoints(p, piece, names, reference, vertical));

    [McpServerTool(Name = "measure", ReadOnly = true)]
    [Description("Measures between two points of a piece in cm: straight, horizontal (dx) and vertical (dy) distance and, when both lie on the outline, along the edges both ways round.")]
    public string Measure(string piece, string from, string to)
    {
        try
        {
            var source = ProjectEditor.GetPiece(session.Require(), piece);
            var ev = ProjectEvaluator.Evaluate(session.Require()).Piece(source.Id)!;
            if (!ev.Points.TryGetValue(from, out var a)) return Error($"No point '{from}' in {source.Name}");
            if (!ev.Points.TryGetValue(to, out var b)) return Error($"No point '{to}' in {source.Name}");
            var m = PatternMeasure.Between(ev, a, b);
            double? R(double? v) => v is { } x ? Math.Round(x, 2) : null;
            return Ok(new { ok = true, straight = R(m.Straight), dx = R(m.Dx), dy = R(m.Dy), along = R(m.Along), alongOtherWay = R(m.AlongOther) });
        }
        catch (EditException ex)
        {
            return Error(ex.Message);
        }
    }

    [McpServerTool(Name = "remove_point")]
    [Description("Removes a point and every segment that uses it.")]
    public string RemovePoint(string piece, string name) => Mutate(p => ProjectEditor.RemovePoint(p, piece, name));

    [McpServerTool(Name = "rename_point")]
    [Description("Renames a point and updates all formulas and segments referencing it.")]
    public string RenamePoint(string piece, string oldName, string newName) => Mutate(p => ProjectEditor.RenamePoint(p, piece, oldName, newName));

    [McpServerTool(Name = "set_outline")]
    [Description("Replaces the piece outline with a closed loop of straight edges through the given point names (in order, clockwise recommended). Use set_edge afterwards to turn edges into curves or change allowances.")]
    public string SetOutline(string piece, List<string> points) => Mutate(p => ProjectEditor.SetOutlineFromPoints(p, piece, points));

    [McpServerTool(Name = "add_segment")]
    [Description("Appends an outline edge or (internal=true) an internal line such as a dart leg or pocket placement. kind: Line, Quadratic (control1) or Cubic (control1, control2). Outline edges must chain: each edge starts where the previous ended and the last ends at the first start.")]
    public string AddSegment(string piece, string from, string to, string kind = "Line", string? control1 = null, string? control2 = null,
        bool @internal = false, [Description("Allowance formula overriding the piece default; '0' for none")] string? seamAllowance = null,
        [Description("Edge lies on the fold")] bool fold = false, string? label = null) =>
        Mutate(p => ProjectEditor.AddSegment(p, piece, from, to, ParseKind(kind), control1, control2, @internal, seamAllowance, fold, label));

    [McpServerTool(Name = "list_blocks", ReadOnly = true)]
    [Description("Lists ready parametric blocks (bodice, sleeve, trousers, skirt, rectangle, circle) that insert_block can add.")]
    public static string ListBlocks() =>
        string.Join("\n", BlockLibrary.All.Select(b => $"{b.Id}: {b.NameEn} – {b.DescriptionEn}"));

    [McpServerTool(Name = "insert_block")]
    [Description("Inserts a parametric block from list_blocks as a new piece drafted from the project's measurements. Missing measurements and block variables (ease, lengths…) are added; Polish projects get Polish names. Returns the new piece id.")]
    public string InsertBlock(string blockId, string? name = null, string? materialId = null)
    {
        string? id = null;
        return Mutate(p => id = BlockLibrary.Insert(p, blockId, name, materialId).Id, _ => id);
    }

    [McpServerTool(Name = "split_edge")]
    [Description("Splits outline edge `index` (0-based) at parameter t (0..1) by inserting a new point. The point (and curve handles) are formulas of the edge points, so the pattern stays parametric. Returns the new point name.")]
    public string SplitEdge(string piece, int index, double t = 0.5)
    {
        string? name = null;
        return Mutate(p => name = ProjectEditor.SplitEdge(p, piece, index, t), _ => name);
    }

    [McpServerTool(Name = "add_dart")]
    [Description("Draws a dart whose opening is centred on outline edge `index` at parameter t (0..1). width and depth are formulas (cm). Returns the name of the dart's tip point.")]
    public string AddDart(string piece, int index, double t, string width, string depth)
    {
        string? tip = null;
        return Mutate(p => tip = ProjectEditor.AddDart(p, piece, new OutlineSpot(index, t), width, depth), _ => tip);
    }

    [McpServerTool(Name = "transfer_dart")]
    [Description("Moves a dart (identified by its tip point, `darts` of get_project) to another place of the outline: closes it and opens it at edge `toIndex`, parameter t (0 or 1 = a corner). The sewn shape does not change, formulas keep following the sizes and seams stay attached. Edge indexes change, read them again.")]
    public string TransferDart(string piece, string tip, int toIndex, double t) =>
        Mutate(p => ProjectEditor.TransferDart(p, piece, tip, new OutlineSpot(toIndex, t)));

    [McpServerTool(Name = "slash_and_spread")]
    [Description("Cuts a piece from edge openIndex (parameter openT) to edge endIndex (endT) and spreads the parts by amount (cm formula; negative overlaps). parallel=false opens it like a fan, closed at the end (flared hem, puff sleeve); parallel=true opens it evenly (pleats, gathers). Returns the project variable that holds the amount. Edge indexes change, read them again.")]
    public string SlashAndSpread(string piece, int openIndex, double openT, int endIndex, double endT, string amount, bool parallel = false)
    {
        string? variable = null;
        return Mutate(p => variable = ProjectEditor.SlashAndSpread(p, piece, new OutlineSpot(openIndex, openT), new OutlineSpot(endIndex, endT), amount, parallel), _ => variable);
    }

    [McpServerTool(Name = "curve_edge")]
    [Description("Turns straight outline edge `index` into a cubic curve with two new handle points (construction). bulge bends it sideways by that fraction of the edge length (0 = still straight). Returns the handle names.")]
    public string CurveEdge(string piece, int index, double bulge = 0.12)
    {
        string? names = null;
        return Mutate(p =>
        {
            var (c1, c2) = ProjectEditor.MakeEdgeCurve(p, piece, index, bulge);
            names = c1 + "," + c2;
        }, _ => names);
    }

    [McpServerTool(Name = "straighten_edge")]
    [Description("Turns curved outline edge `index` back into a straight line and removes its unused handle points.")]
    public string StraightenEdge(string piece, int index) => Mutate(p => ProjectEditor.MakeEdgeStraight(p, piece, index));

    [McpServerTool(Name = "set_edge")]
    [Description("Modifies outline edge number `index` (0-based): curve kind/control points, seam allowance, fold flag, label.")]
    public string SetEdge(string piece, int index, string? kind = null, string? control1 = null, string? control2 = null,
        string? seamAllowance = null, bool? fold = null, string? label = null) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            if (index < 0 || index >= pc.Outline.Count) throw new EditException($"Edge {index} out of range (0..{pc.Outline.Count - 1})");
            if (kind != null) ProjectEditor.SetEdgeCurve(p, pc.Id, index, ParseKind(kind), control1 ?? pc.Outline[index].Control1, control2 ?? pc.Outline[index].Control2);
            var s = pc.Outline[index];
            if (seamAllowance != null)
            {
                if (seamAllowance.Length == 0) s.SeamAllowance = null;
                else if (Core.Expressions.Expression.TryParse(seamAllowance, out _, out var err)) s.SeamAllowance = seamAllowance;
                else throw new EditException(err!);
            }
            if (fold != null) s.IsFold = fold.Value;
            if (label != null) s.Label = label;
        });

    [McpServerTool(Name = "remove_segment")]
    [Description("Removes outline edge (or internal line when internal=true) number `index` (0-based).")]
    public string RemoveSegment(string piece, int index, bool @internal = false) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            var list = @internal ? pc.InternalLines : pc.Outline;
            if (index < 0 || index >= list.Count) throw new EditException("Index out of range");
            if (@internal) list.RemoveAt(index);
            else
                ProjectEditor.EditOutline(p, pc, () =>
                {
                    list.RemoveAt(index);
                    return null;
                });
        });

    [McpServerTool(Name = "set_markings")]
    [Description("Sets notch points and/or the grainline (two point names, usually construction points).")]
    public string SetMarkings(string piece, List<string>? notches = null, List<string>? grainline = null) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            foreach (var n in (notches ?? []).Concat(grainline ?? []))
                if (pc.FindPoint(n) == null) throw new EditException($"No point '{n}'");
            if (notches != null) pc.Notches = [.. notches];
            if (grainline != null)
            {
                if (grainline.Count != 2) throw new EditException("Grainline needs exactly two points");
                pc.Grainline = [.. grainline];
            }
        });

    private static SegmentKind ParseKind(string kind) =>
        Enum.TryParse<SegmentKind>(kind, true, out var k) ? k : throw new EditException($"Unknown segment kind '{kind}' (Line, Quadratic, Cubic)");

    // ------------------------------------------------------------------ materials, seams, notions, embroidery, instructions

    [McpServerTool(Name = "add_material")]
    [Description("Adds a material. fabric: cotton, denim, linen, wool, tweed, silk, jersey, fleece, leather, corduroy, canvas, oxford, flannel, satin, knit. Optional pattern: none, stripes, checks, dots, herringbone with patternColor.")]
    public string AddMaterial(string name, string fabric, [Description("#RRGGBB")] string color, double? gsm = null, string? id = null,
        string? pattern = null, string? patternColor = null, double? width = null) =>
        Mutate(p =>
        {
            var m = ProjectEditor.AddMaterial(p, name, fabric, color, gsm, id);
            if (pattern != null) m.Pattern = pattern;
            if (patternColor != null) m.PatternColor = ColorUtil.Normalize(patternColor);
            if (width != null) m.Width = width.Value;
        }, p => new { id = p.Materials[^1].Id });

    [McpServerTool(Name = "update_material")]
    [Description("Changes material properties; only given values change.")]
    public string UpdateMaterial(string id, string? name = null, string? fabric = null, string? color = null, double? gsm = null,
        string? pattern = null, string? patternColor = null, double? width = null) =>
        Mutate(p =>
        {
            var m = p.FindMaterial(id) ?? throw new EditException($"No material '{id}'");
            if (name != null) m.Name = name;
            if (fabric != null)
            {
                if (!FabricTypes.All.Contains(fabric)) throw new EditException($"Unknown fabric '{fabric}'");
                m.Fabric = fabric;
            }
            if (color != null)
            {
                if (!ColorUtil.IsValid(color)) throw new EditException("Invalid colour");
                m.Color = ColorUtil.Normalize(color);
            }
            if (gsm != null) m.Gsm = gsm;
            if (pattern != null) m.Pattern = pattern;
            if (patternColor != null) m.PatternColor = ColorUtil.Normalize(patternColor);
            if (width != null) m.Width = width.Value;
        });

    [McpServerTool(Name = "remove_material")]
    [Description("Removes a material (pieces using it fall back to the first material).")]
    public string RemoveMaterial(string id) => Mutate(p => ProjectEditor.RemoveMaterial(p, id));

    [McpServerTool(Name = "add_seam")]
    [Description("Declares that outline edge edgeA of pieceA is sewn to edge edgeB of pieceB (0-based indexes). Thread colour and topstitch rows (0-3) appear in the 3D preview; check_pattern verifies the lengths in every size. A side made of several edges (waistband to front + back, sleeve to back + yoke): list the rest in moreA / moreB as pieceId:edgeIndex. ease = intended difference A - B: cm formula (3) or percent of B (-15% for stretched ribbing).")]
    public string AddSeam(string pieceA, int edgeA, string pieceB, int edgeB, string? threadColor = null, int topstitchRows = 0, string? name = null,
        List<string>? moreA = null, List<string>? moreB = null, string? ease = null) =>
        Mutate(p =>
        {
            var seam = ProjectEditor.AddSeam(p, pieceA, edgeA, pieceB, edgeB, threadColor, topstitchRows, name);
            foreach (var (list, sideA) in new[] { (moreA, true), (moreB, false) })
            foreach (var item in list ?? [])
            {
                var colon = item.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(item[(colon + 1)..], out var edge)) throw new EditException($"'{item}' is not pieceId:edgeIndex");
                ProjectEditor.AddSeamEdge(p, seam.Id, sideA, item[..colon], edge);
            }
            ProjectEditor.SetSeamEase(p, seam.Id, ease);
        }, p => new { id = p.Seams[^1].Id });

    [McpServerTool(Name = "add_accessory")]
    [Description("Adds a notion on a piece. type: button, zipper, ribbon, patch, snap, clip, fringe, rivet, buckle, drawstring, lace, label. Position x,y are formulas in piece coordinates; linear types (zipper, ribbon, fringe, lace, drawstring) also need x2,y2; count>1 repeats evenly from (x,y) to (x2,y2) (e.g. buttons on a placket). finish: plastic, metal, wood, horn, pearl, fabric, leather.")]
    public string AddAccessory(string type, string piece, string x, string y, string? x2 = null, string? y2 = null, int count = 1,
        [Description("Diameter / width in cm")] double size = 1.2, string color = "#F2F2F2", string finish = "plastic", string? name = null, string? text = null) =>
        Mutate(p => ProjectEditor.AddAccessory(p, type, piece, x, y, x2, y2, count, size, color, finish, name, text), p => new { id = p.Accessories[^1].Id });

    [McpServerTool(Name = "remove_accessory")]
    [Description("Removes a notion by id.")]
    public string RemoveAccessory(string id) =>
        Mutate(p =>
        {
            if (p.Accessories.RemoveAll(a => a.Id == id) == 0) throw new EditException($"No accessory '{id}'");
        });

    [McpServerTool(Name = "add_embroidery_stroke")]
    [Description("Adds a free-hand embroidery stroke on a piece. points: flat list x0,y0,x1,y1,... in piece cm. stitch: running, backstitch, satin, chain, stem, cross, french-knot, fill (closed shapes). width in mm.")]
    public string AddEmbroideryStroke(string piece, List<double> points, string color, string stitch = "satin", double width = 2, bool closed = false, string? embroideryName = null) =>
        Mutate(p => ProjectEditor.AddEmbroideryStroke(p, piece, points, color, stitch, width, closed, embroideryName));

    [McpServerTool(Name = "add_text_embroidery")]
    [Description("Embroiders text (monogram / lettering) on a piece using a built-in single-stroke font. x,y = top-left in piece cm, height in cm.")]
    public string AddTextEmbroidery(string piece, string text, double x, double y, double height, string color, string stitch = "satin", double width = 1.5) =>
        Mutate(p =>
        {
            foreach (var stroke in StrokeFont.Layout(text, x, y, height))
                ProjectEditor.AddEmbroideryStroke(p, piece, stroke, color, stitch, width, false, "Text: " + text);
        });

    [McpServerTool(Name = "clear_embroidery")]
    [Description("Removes all embroidery from a piece.")]
    public string ClearEmbroidery(string piece) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            p.Embroideries.RemoveAll(e => e.PieceId == pc.Id);
        });

    [McpServerTool(Name = "add_instruction_step")]
    [Description("Adds a sewing instruction step (Markdown body). pieces/seams list ids involved (shown in the 3D step view). index inserts at a position.")]
    public string AddInstructionStep(string title, string body, List<string>? pieces = null, List<string>? seams = null, int? index = null) =>
        Mutate(p => ProjectEditor.AddInstruction(p, title, body, pieces, seams, index));

    [McpServerTool(Name = "update_instruction_step")]
    [Description("Edits instruction step `index` (0-based). Only given values change.")]
    public string UpdateInstructionStep(int index, string? title = null, string? body = null, List<string>? pieces = null, List<string>? seams = null) =>
        Mutate(p =>
        {
            if (index < 0 || index >= p.Instructions.Count) throw new EditException("Index out of range");
            var s = p.Instructions[index];
            if (title != null) s.Title = title;
            if (body != null) s.Body = body;
            if (pieces != null) s.Pieces = pieces.Select(x => ProjectEditor.GetPiece(p, x).Id).ToList();
            if (seams != null) s.Seams = [.. seams];
        });

    [McpServerTool(Name = "add_step_figure")]
    [Description("Adds an illustration to instruction step `index` (0-based), like in sewing books. kind: auto (drawings of the step's seams), seam (seamId: the two pieces right sides together with stitching and pins), pieces (pieceIds laid flat, side 'right'/'wrong'), section (sectionType: seam-open, seam-side, seam-overlock, seam-french, seam-flat-felled, seam-topstitched, hem-double, hem-single, band-folded, facing-understitched, binding, enclosed-edge), machine (stitch: straight, zigzag, stretch, overlock, coverstitch, twin-needle, blind-hem, buttonhole, bartack; length/width mm, needle, foot, notes), cutting (materialId optional). caption is printed under the figure.")]
    public string AddStepFigure(int index, string kind, string? caption = null, string? seamId = null, List<string>? pieceIds = null, string side = "right",
        string? sectionType = null, string? stitch = null, double length = 2.5, double width = 0, string? needle = null, string? foot = null,
        string? notes = null, string? materialId = null) =>
        Mutate(p =>
        {
            if (index < 0 || index >= p.Instructions.Count) throw new EditException("Index out of range");
            var step = p.Instructions[index];
            var ev = ProjectEvaluator.Evaluate(p);
            List<StepFigure> figs = kind switch
            {
                "auto" => FigureFactory.ForStep(p, step),
                "seam" => [FigureFactory.ForSeam(p, p.Seams.FirstOrDefault(x => x.Id == seamId) ?? throw new EditException($"No seam '{seamId}'"))],
                "pieces" => [FigureFactory.ForPieces(p, (pieceIds ?? step.Pieces).Select(x => ProjectEditor.GetPiece(p, x).Id), side)],
                "section" => [FigureFactory.Section(sectionType ?? throw new EditException("sectionType is required"))],
                "machine" => [FigureFactory.Machine(stitch ?? "straight", length, width, needle ?? "", foot ?? "", notes: notes ?? "")],
                "cutting" => [FigureFactory.Cutting(materialId)],
                _ => throw new EditException($"Unknown figure kind '{kind}'"),
            };
            foreach (var f in figs)
            {
                if (caption != null) f.Caption = caption;
                ProjectEditor.AddFigure(p, index, f);
            }
            _ = ev;
        });

    [McpServerTool(Name = "add_step_image")]
    [Description("Adds a photo or drawing (JPEG/PNG file) as a figure of instruction step `index`.")]
    public string AddStepImage(int index, [Description("Absolute path of a .jpg or .png file")] string path, string? caption = null) =>
        Mutate(p =>
        {
            var img = ProjectEditor.AddImage(p, File.ReadAllBytes(path), Path.GetFileName(path));
            ProjectEditor.AddFigure(p, index, new StepFigure { Kind = FigureKinds.Image, ImageId = img.Id, Caption = caption ?? "" });
        });

    [McpServerTool(Name = "remove_step_figure")]
    [Description("Removes figure `figure` (0-based) from instruction step `index`.")]
    public string RemoveStepFigure(int index, int figure) =>
        Mutate(p =>
        {
            if (index < 0 || index >= p.Instructions.Count) throw new EditException("Index out of range");
            var figs = p.Instructions[index].Figures;
            if (figure < 0 || figure >= figs.Count) throw new EditException("Figure out of range");
            figs.RemoveAt(figure);
            ProjectEditor.RemoveUnusedImages(p);
        });

    [McpServerTool(Name = "set_step_pose")]
    [Description("Sets how a piece is posed in the 3D view at instruction step `index`: translation (cm) and rotation (degrees) relative to its place on the mannequin, and whether it is flipped (wrong side up). Used to show how pieces are put together.")]
    public string SetStepPose(int index, string piece, double x = 0, double y = 0, double z = 0, double rotX = 0, double rotY = 0, double rotZ = 0, bool flipped = false) =>
        Mutate(p =>
        {
            if (index < 0 || index >= p.Instructions.Count) throw new EditException("Index out of range");
            var pc = ProjectEditor.GetPiece(p, piece);
            p.Instructions[index].Poses[pc.Id] = new PieceTransform { X = x, Y = y, Z = z, RotX = rotX, RotY = rotY, RotZ = rotZ, Flipped = flipped };
        });

    [McpServerTool(Name = "remove_instruction_step")]
    [Description("Removes instruction step `index` (0-based).")]
    public string RemoveInstructionStep(int index) =>
        Mutate(p =>
        {
            if (index < 0 || index >= p.Instructions.Count) throw new EditException("Index out of range");
            p.Instructions.RemoveAt(index);
        });

    // ------------------------------------------------------------------ evaluation & export

    [McpServerTool(Name = "evaluate", ReadOnly = true)]
    [Description("Evaluates the pattern (optionally with temporary measurement overrides) and reports problems, piece sizes, areas, edge lengths and fabric usage. Use it to check your work.")]
    public string Evaluate([Description("Optional measurement overrides")] Dictionary<string, double>? measurements = null)
    {
        var p = session.Require();
        var ev = ProjectEvaluator.Evaluate(p, measurements);
        return Ok(new
        {
            ok = !ev.AllErrors.Any(),
            problems = ev.AllErrors.Select(e => e.ToString()),
            pieces = ev.Pieces.Select(x => new
            {
                x.Source.Id, x.Source.Name, valid = x.IsValid,
                width = N(x.Bounds.Width), height = N(x.Bounds.Height), areaCm2 = N(x.Area),
                edges = x.Edges.Select((e, i) => $"{i}: {e.Source.From}-{e.Source.To} {N(e.Length)} cm"),
            }),
            seams = p.Seams.Select(s =>
            {
                var m = SeamCheck.Measure(ev, s);
                return new { s.Name, lengthA = N(m.A), lengthB = N(m.B), ease = N(m.Ease), ok = m.Ok, error = m.Error };
            }),
            fabricCm2 = ev.FabricAreaByMaterial().ToDictionary(kv => kv.Key, kv => N(kv.Value)),
        });
    }

    [McpServerTool(Name = "check_pattern", ReadOnly = true)]
    [Description("Checks the pattern in the default measurements and in every size: formulas, closed outlines, seam lengths (several edges, darts and intended ease included), pieces wider than the fabric, missing grain lines, sizes lacking a measurement the pattern uses. Run it before exporting.")]
    public string CheckPattern()
    {
        var issues = PatternCheck.Run(session.Require());
        return Ok(new { ok = issues.Count == 0, issues = issues.Select(i => new { kind = i.Kind.ToString(), i.Message, i.PieceId, i.SeamId, sizes = i.AllSizes ? "all" : string.Join(", ", i.Sizes) }) });
    }

    [McpServerTool(Name = "export_pdf")]
    [Description("Exports the pattern as a printable 1:1 PDF (tiled on A4/A3/Letter sheets with an assembly map and a 5 cm test square, or one large Plotter page). Uses the active profile unless `profile` is given; with `nested` every measurement profile (size) is drawn on one nested pattern, each in its own colour and line style.")]
    public string ExportPdf(string path, [Description("A4, A3, Letter or Plotter")] string paper = "A4", bool landscape = false,
        string? profile = null, [Description("pl or en")] string language = "en",
        [Description("Print all sizes (measurement profiles) nested on one pattern")] bool nested = false)
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var ev = ProjectEvaluator.Evaluate(clone);
        var doc = PrintExporter.Export(ev, new PrintOptions
        {
            Paper = Enum.TryParse<PaperSize>(paper, true, out var ps) ? ps : PaperSize.A4,
            Landscape = landscape, Language = language,
            ProfileName = nested ? string.Join(", ", clone.Profiles.Select(x => x.Name)) : string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile,
            NestedSizes = nested ? (clone.Profiles.Count >= 2 ? NestedSizes.Evaluate(clone) : throw new EditException("Nested printing needs at least two measurement profiles.")) : null,
        });
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count });
    }

    [McpServerTool(Name = "export_projector_pdf")]
    [Description("Exports a PDF for cutting with a projector: a calibration grid, then one untiled 1:1 page per fabric with the cutting layout of every piece copy on the open fabric, in bold lines (pieces cut on the fold are shown whole).")]
    public string ExportProjectorPdf(string path, string? profile = null, [Description("Light lines on black, for dark fabric")] bool dark = false,
        [Description("Show stitching lines as well as cutting lines")] bool seamLines = true, [Description("pl or en")] string language = "en")
    {
        var clone = ProjectSerializer.Clone(session.Require());
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var doc = ProjectorExporter.Export(ProjectEvaluator.Evaluate(clone), new ProjectorOptions
        {
            Dark = dark, ShowSeamLine = seamLines, Language = language, ProfileName = string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile,
        });
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count });
    }

    [McpServerTool(Name = "export_dxf")]
    [Description("Exports the pieces as a 1:1 DXF (R12, millimetres) for plotters, cutting machines and other CAD programs: one block per piece, layers 1 cutting line, 4 notches, 7 grain, 8 internal lines, 14 stitching line, 15 texts. With `allSizes` every measurement profile is written, one block per piece and size.")]
    public string ExportDxf(string path, string? profile = null, bool allSizes = false)
    {
        var clone = ProjectSerializer.Clone(session.Require());
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        if (allSizes && clone.Profiles.Count == 0) throw new EditException("The project has no measurement profiles.");
        var sizes = allSizes ? NestedSizes.Evaluate(clone) : [new SizeVariant(clone.ActiveProfile, ProjectEvaluator.Evaluate(clone))];
        DxfExporter.Save(sizes, path);
        return Ok(new { ok = true, path, sizes = sizes.Select(s => s.Name) });
    }

    [McpServerTool(Name = "export_booklet_pdf")]
    [Description("Exports an A4 sewing booklet PDF: cover with 3D renders, shopping list (fabric lengths from a cutting layout, notions, threads), measurements, cutting plan, the project description and every instruction step illustrated in 3D.")]
    public string ExportBookletPdf(string path, string? profile = null, [Description("pl or en")] string language = "en")
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var doc = BookletExporter.Export(ProjectEvaluator.Evaluate(clone), new BookletOptions
        {
            Language = language, ProfileName = string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile,
        });
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count });
    }

    [McpServerTool(Name = "get_shopping_list")]
    [Description("Bill of materials: fabric needed per material (length to buy from a cutting layout on the fabric width, area), notions with quantities and thread colours.")]
    public string GetShoppingList(string? profile = null)
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var bom = BillOfMaterials.Compute(ProjectEvaluator.Evaluate(clone));
        return Ok(new
        {
            fabrics = bom.Fabrics.Select(f => new { material = f.Material.Name, id = f.Material.Id, fabric = f.Material.Fabric, color = f.Material.Color,
                widthCm = f.Material.Width, lengthToBuyCm = f.LengthCm, areaM2 = Math.Round(f.AreaM2, 2) }),
            notions = bom.Notions.Select(n => new { n.Type, n.Name, n.Color, n.Finish, sizeCm = n.Size, n.Quantity }),
            threads = bom.ThreadColors,
        });
    }

    [McpServerTool(Name = "export_svg")]
    [Description("Exports all pieces as a 1:1 SVG (cm units). showPointNames helps when reviewing construction.")]
    public string ExportSvg(string path, bool showPointNames = false)
    {
        var ev = ProjectEvaluator.Evaluate(session.Require());
        SvgExporter.Save(PatternRenderer.Render(ev, new RenderOptions { Title = ev.Source.Name, ShowPointNames = showPointNames, ShowConstruction = showPointNames }), path);
        return Ok(new { ok = true, path });
    }

    [McpServerTool(Name = "render_preview")]
    [Description("Renders a PNG image: view='pattern' (2D pieces with point names) or view='3d' (garment on the mannequin with fabric textures, stitches, notions and embroidery). angle = rotation around the body in degrees (0 = front, 180 = back). Returns the path; read the image to check your design visually.")]
    public string RenderPreview(string path, string view = "3d", double angle = 20, int width = 900, int height = 1100, int? step = null)
    {
        var p = session.Require();
        try
        {
            var png = view == "pattern"
                ? Core.Rendering.PatternImage.RenderPng(ProjectEvaluator.Evaluate(p), width, height)
                : Core.Rendering.GarmentRenderer.RenderPng(p, width, height, angle, step);
            File.WriteAllBytes(path, png);
            return Ok(new { ok = true, path });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error(ex.Message);
        }
    }
}

public sealed class PointInput
{
    public string Name { get; set; } = "";
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    public bool? Construction { get; set; }
}
