using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Mcp;

/// <summary>
/// MCP tools exposing every SewingCAD feature to AI agents. All lengths are in centimetres; coordinates are y-down.
/// Mutating tools auto-save to the project file (so the desktop app, which watches the file, refreshes live).
/// </summary>
[McpServerToolType]
public sealed partial class SewingTools(McpSession session)
{
    /// <summary>Compact answers: camelCase, no nulls, no \u escapes (Polish text costs an agent three times as much with them).</summary>
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private const int MaxProblems = 12;

    // ------------------------------------------------------------------ helpers

    private string Mutate(Action<Project> action, Func<Project, object?>? result = null)
    {
        if (_batch != null)
        {
            // Batch() holds the snapshot, saves and evaluates once
            action(session.Require());
            _batch.Add(result?.Invoke(session.Require()));
            return "";
        }
        var before = Formulas(session.Require()).ToHashSet();
        var (ev, saved) = session.Commit(() => action(session.Require()));
        var warnings = CommaWarnings(Formulas(session.Require()).Where(f => !before.Contains(f)));
        return Ok(new { ok = true, saved, notSaved = session.NotSaved, result = result?.Invoke(session.Require()), warnings, problems = Problems(ev) });
    }

    private static List<string> Formulas(Project p)
    {
        var all = new List<string>();
        Renaming.RewriteFormulas(p, f =>
        {
            all.Add(f);
            return f;
        });
        return all;
    }

    /// <summary>Formulas in which a comma was read as a separator but may have been meant as a decimal comma.</summary>
    private static List<string>? CommaWarnings(IEnumerable<string> formulas)
    {
        var list = formulas.Distinct().Select(f => Core.Expressions.Expression.AmbiguousComma(f)).OfType<(string Call, string Left, string Right)>()
            .Select(c => $"In {c.Call} the comma separates two values, {c.Left} and {c.Right}. For the number {c.Left}.{c.Right} write a point; separate values with ';' to be clear.").Distinct().ToList();
        return list.Count == 0 ? null : list.Count <= MaxProblems ? list : [.. list.Take(MaxProblems), $"… and {list.Count - MaxProblems} more"];
    }

    private static List<string>? Problems(EvaluatedProject ev)
    {
        var all = ev.AllErrors.Select(e => e.ToString()).ToList();
        if (all.Count == 0) return null;
        return all.Count <= MaxProblems ? all : [.. all.Take(MaxProblems), $"… and {all.Count - MaxProblems} more"];
    }

    private static string Ok(object value) => JsonSerializer.Serialize(value, value.GetType(), Json);

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ guide & files

    [McpServerTool(Name = "get_guide", ReadOnly = true)]
    [Description("Explains how SewingCAD projects work (coordinates, formulas, pieces, seams, materials, 3D placement) and the recommended workflow. Read this first.")]
    public static string GetGuide() => Guide.Text;

    [McpServerTool(Name = "list_samples", ReadOnly = true)]
    [Description("Lists the built-in sample projects (shirts, trousers, bags...). Studying a similar sample is the fastest way to learn the conventions.")]
    public static string ListSamples([Description("en or pl: language of names and summaries")] string language = "en") =>
        Ok(SampleLibrary.List(OneOf(language, "language", ["pl", "en"])).Select(s => new
        {
            s.Id, s.Name, Category = s.CategoryName, s.Audience, s.Difficulty, s.Summary, s.Fits,
            InPolishOnly = s.Translated ? (bool?)null : true,
        }));

    [McpServerTool(Name = "open_sample")]
    [Description("Opens a copy of a built-in sample as the current project. With savePath it is saved there and further edits auto-save.")]
    public string OpenSample([Description("Sample id from list_samples")] string id, [Description("Optional .swcad path")] string? savePath = null,
        [Description("Replace an existing file")] bool overwrite = false,
        [Description("en or pl: language of the texts and variable names. Use pl for a Polish user.")] string language = "en")
    {
        language = OneOf(language, "language", ["pl", "en"]);
        var samples = SampleLibrary.List();
        if (samples.All(s => s.Id != id)) throw new EditException($"No sample '{id}'. Known: {string.Join(", ", samples.Select(s => s.Id))}");
        session.Start(SampleLibrary.Load(id, language), savePath, overwrite);
        return Summary();
    }

    [McpServerTool(Name = "new_project")]
    [Description("Creates a new project file and makes it current. The standard body measurements are added with average adult values.")]
    public string NewProject(
        [Description("Absolute path of the .swcad file (auto-saved on every change)")] string path,
        [Description("Project name")] string name,
        [Description("men, women, unisex or kids")] string audience = "men",
        [Description("pl or en: language of names (chest / klatka), descriptions, block names and exports")] string language = "en",
        [Description("Replace an existing file")] bool overwrite = false,
        [Description("Size to draft for: women 34-52, men and unisex XS-3XL, kids 80-164 (height). Its body measurements become the defaults and it is the active size. Default: average values without a size")] string? size = null)
    {
        var (pl, whom) = (OneOf(language, "language", ["pl", "en"]) == "pl", OneOf(audience, "audience", Audiences));
        var p = string.IsNullOrWhiteSpace(size) ? ProjectTemplates.Blank(pl, whom) : ProjectTemplates.ForSize(pl, whom, size);
        p.Name = name;
        p.Description = "";
        session.Start(p, path, overwrite);
        return Summary();
    }

    [McpServerTool(Name = "open_project")]
    [Description("Opens an existing .swcad file and makes it current.")]
    public string OpenProject([Description("Absolute path of the .swcad file")] string path)
    {
        session.Open(path);
        return Summary();
    }

    [McpServerTool(Name = "save_project")]
    [Description("Saves the current project (optionally to a new path, which becomes the current file).")]
    public string SaveProject([Description("Optional new path")] string? path = null, [Description("Replace an existing or meanwhile changed file")] bool overwrite = false)
    {
        session.Save(path, overwrite);
        return Ok(new { ok = true, path = session.Path });
    }

    [McpServerTool(Name = "set_autosave")]
    [Description("Turns auto-saving after each change on or off (default on). Turning it on writes pending changes.")]
    public string SetAutoSave(bool enabled)
    {
        session.SetAutoSave(enabled);
        return Ok(new { ok = true, autosave = enabled, notSaved = session.NotSaved });
    }

    [McpServerTool(Name = "get_project", ReadOnly = true)]
    [Description("Overview of the project: measurements, variables, pieces, materials, seams, notions, steps and problems. detail=full adds the points and edges of every piece (long; get_piece returns one piece).")]
    public string GetProject([Description("summary or full")] string detail = "summary") =>
        OneOf(detail, "detail", ["summary", "full"]) == "full" ? Overview(true) : Summary();

    [McpServerTool(Name = "get_piece", ReadOnly = true)]
    [Description("One piece in full: points (formulas and evaluated coordinates), numbered edges with lengths, internal lines, darts, notches, placement and its seams.")]
    public string GetPiece(string piece)
    {
        var p = session.Require();
        var ev = ProjectEvaluator.Evaluate(p);
        return Ok(PieceDetails(p, ev.Piece(ProjectEditor.GetPiece(p, piece).Id)!));
    }

    private string Summary() => Overview(false);

    private string Overview(bool full)
    {
        var p = session.Require();
        var ev = ProjectEvaluator.Evaluate(p);
        return Ok(new
        {
            file = session.Path, notSaved = session.NotSaved,
            p.Name, p.Summary, p.Category, p.Audience, p.Kind, p.Difficulty, p.ActiveProfile, session.Language,
            measurements = p.Measurements.ToDictionary(m => m.Name, m => Math.Round(ev.Values.GetValueOrDefault(m.Name, m.Value), 2)),
            variables = p.Variables.Select(v => $"{v.Name} = {v.Formula}" + (ev.Values.TryGetValue(v.Name, out var x) ? $" → {N(x)}" : " → error") + (full && v.Description.Length > 0 ? $" ({v.Description})" : "")),
            profiles = p.Profiles.Select(x => x.Name),
            materials = p.Materials.Select(m => new { m.Id, m.Name, m.Fabric, m.Color, m.Gsm, m.Pattern, m.Width }),
            pieces = ev.Pieces.Select(ep => full ? PieceDetails(p, ep) : new
            {
                ep.Source.Id, ep.Source.Name, material = ep.Source.MaterialId, cut = CutText(ep.Source), ep.Source.Placement.Region, size = SizeText(ep), edges = ep.Source.Outline.Count,
            }),
            seams = p.Seams.Select(SeamInfo),
            accessories = p.Accessories.Select(a => new { a.Id, a.Type, a.Name, piece = a.PieceId, a.X, a.Y, a.X2, a.Y2, length = a.CutLength, a.Count, a.Size, a.Color, a.Finish }),
            embroideries = p.Embroideries.Select(e => new { e.Id, e.Name, piece = e.PieceId, strokes = e.Strokes.Count }),
            instructions = p.Instructions.Select((s, i) => $"{i}: {s.Title}"),
            underlay = UnderlayInfo(p),
            problems = Problems(ev),
        });
    }

    private static string CutText(Piece piece) => $"{piece.CutCount}×" + (piece.CutOnFold ? " on fold" : "") + (piece.MirroredPair ? " mirrored" : "");

    private static string SizeText(EvaluatedPiece piece) => $"{N(piece.Bounds.Width)} x {N(piece.Bounds.Height)} cm";

    /// <summary>Sides as the lists of pieceId:edgeIndex that add_seam and update_seam take.</summary>
    private static object SeamInfo(Seam s) => new
    {
        s.Id, s.Name, a = s.SideA().Select(e => $"{e.Piece}:{e.Edge}"), b = s.SideB().Select(e => $"{e.Piece}:{e.Edge}"), s.Ease,
        threadColor = s.ThreadColor.Length > 0 ? s.ThreadColor : null, topstitchRows = s.TopstitchRows > 0 ? s.TopstitchRows : (int?)null,
    };

    private static IEnumerable<object> EdgeInfo(EvaluatedPiece piece) => piece.Source.Outline.Select((s, i) => new
    {
        index = i, s.From, s.To, kind = s.Kind == SegmentKind.Line ? null : s.Kind.ToString(), s.Control1, s.Control2, s.SeamAllowance, fold = s.IsFold ? true : (bool?)null,
        label = s.Label.Length > 0 ? s.Label : null, length = piece.Edges.FirstOrDefault(e => e.Source == s) is { } e ? N(e.Length) : "error",
    });

    private static object PieceDetails(Project p, EvaluatedPiece ep)
    {
        var src = ep.Source;
        return new
        {
            src.Id, src.Name, material = src.MaterialId, src.CutCount, src.CutOnFold, src.MirroredPair, src.SeamAllowance, notes = src.Notes.Length > 0 ? src.Notes : null,
            src.Placement, size = SizeText(ep),
            points = src.Points.Where(pt => !pt.IsHidden).Select(pt => new
            {
                pt.Name, pt.X, pt.Y, at = ep.Points.TryGetValue(pt.Name, out var v) ? $"{N(v.X)}, {N(v.Y)}" : "error", construction = pt.IsConstruction ? true : (bool?)null,
            }),
            outline = EdgeInfo(ep),
            internalLines = src.InternalLines.Select((s, i) => new { index = i, s.From, s.To, kind = s.Kind == SegmentKind.Line ? null : s.Kind.ToString(), s.Control1, s.Control2, label = s.Label.Length > 0 ? s.Label : null }),
            darts = Darts.Find(ep).Select(d => new { tip = d.Tip, edge = d.Edge, width = N(d.Width), depth = N(d.Depth) }),
            src.Notches, src.Grainline,
            seams = p.Seams.Where(s => s.AllEdges().Any(e => e.Piece == src.Id)).Select(SeamInfo),
        };
    }

    [McpServerTool(Name = "get_project_json", ReadOnly = true)]
    [Description("The complete project file (long JSON; photos are left out and kept by replace_project_json).")]
    public string GetProjectJson()
    {
        var node = JsonNode.Parse(ProjectSerializer.Serialize(session.Require()))!;
        foreach (var image in node["images"] as JsonArray ?? []) image!["data"] = "";
        return node.ToJsonString(Json);
    }

    [McpServerTool(Name = "replace_project_json")]
    [Description("Replaces the whole current project with the given JSON (same format as get_project_json). Can be undone.")]
    public string ReplaceProjectJson(string json)
    {
        var old = session.Require();
        var p = McpSession.Parse(json);
        foreach (var image in (p.Images ?? []).Where(i => i is { Data: "" or null }))
            image.Data = old.FindImage(image.Id)?.Data ?? throw new EditException($"Image '{image.Id}' has no data");
        session.Replace(p);
        return Evaluate();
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
            if (audience != null) p.Audience = OneOf(audience, "audience", Audiences);
            if (difficulty != null) p.Difficulty = InRange(difficulty.Value, "difficulty", 1, 5);
            if (description != null) p.Description = description;
            if (threadColor != null) p.ThreadColor = Colour(threadColor, "threadColor");
            if (mannequin != null) p.Preview.Mannequin = OneOf(mannequin, "mannequin", ["male", "female"]);
            if (hoodDown != null) p.Preview.HoodDown = hoodDown.Value;
            if (kind != null) p.Kind = OneOf(kind, "kind", ProjectKinds.All);
        });

    // ------------------------------------------------------------------ measurements

    [McpServerTool(Name = "set_measurement")]
    [Description("Adds or updates a body measurement (cm). Names must be identifiers (letters, digits, _).")]
    public string SetMeasurement(string name, double value, string? description = null) =>
        Mutate(p =>
        {
            RefuseTwin(p, name);
            CheckMeasurement(name, value);
            ProjectEditor.SetMeasurement(p, name, value, description);
        }, p => p.FindProfile(p.ActiveProfile) is { } active && active.Values.ContainsKey(name)
            ? $"Default changed, but the active profile '{active.Name}' has its own {name}: change it with set_profile" : null);

    [McpServerTool(Name = "remove_measurement")]
    [Description("Removes a measurement.")]
    public string RemoveMeasurement(string name) => Mutate(p => ProjectEditor.RemoveMeasurement(p, name));

    [McpServerTool(Name = "set_variable")]
    [Description("Adds or updates a derived variable defined by a formula, e.g. name='ease' formula='8', or name='frontWidth' formula='chest/4 + ease/4'.")]
    public string SetVariable(string name, string formula, string? description = null) =>
        Mutate(p =>
        {
            RefuseTwin(p, name);
            ProjectEditor.SetVariable(p, name, formula, description);
        });

    [McpServerTool(Name = "remove_variable")]
    [Description("Removes a variable.")]
    public string RemoveVariable(string name) => Mutate(p => ProjectEditor.RemoveVariable(p, name));

    [McpServerTool(Name = "set_profile")]
    [Description("Creates/updates a named measurement profile (a person or size) with values for some measurements, optionally making it active so the pattern is evaluated/printed for it.")]
    public string SetProfile(string name, [Description("Measurement values, e.g. {\"chest\": 104, \"waist\": 90}")] Dictionary<string, double> values, bool activate = true) =>
        Mutate(p =>
        {
            foreach (var (measurement, value) in values) CheckMeasurement(measurement, value);
            ProjectEditor.SetProfile(p, name, values, activate);
        });

    [McpServerTool(Name = "remove_profile")]
    [Description("Removes a measurement profile (size).")]
    public string RemoveProfile(string name) =>
        Mutate(p =>
        {
            if (p.Profiles.RemoveAll(x => x.Name == name) == 0) throw new EditException($"No profile '{name}'");
            if (p.ActiveProfile == name) p.ActiveProfile = "";
        });

    [McpServerTool(Name = "set_active_profile")]
    [Description("Selects which profile is used for evaluation and printing. Empty string = default values.")]
    public string SetActiveProfile(string name) => Mutate(p => ProjectEditor.SetActiveProfile(p, name));

    [McpServerTool(Name = "evaluate_formula", ReadOnly = true)]
    [Description("Evaluates a formula in the project context (optionally within a piece so point references like A.x work).")]
    public string EvaluateFormula(string formula, string? piece = null)
    {
        var p = session.Require();
        var pc = piece == null ? null : ProjectEditor.GetPiece(p, piece);
        return Ok(new { ok = true, value = ProjectEvaluator.EvaluateFormula(p, formula, pc), warnings = CommaWarnings([formula]) });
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

    [McpServerTool(Name = "add_shape_piece")]
    [Description("Adds a simple piece from its finished size: pocket, flap, tab, bag panel. width, height and bottomSize are formulas (cm); height includes the point. bottom: Straight, Pointed (bottomSize = height of the point) or Rounded (bottomSize = radius of the corners). halfOnFold draws half of the width with the left edge on the fold. namedVariables stores width and height as project variables (named after the piece) that every point follows; a plain variable name given as width or height is used as it is. Returns the piece id and its numbered edges.")]
    public string AddShapePiece(string name, string width, string height, string bottom = "Straight", string bottomSize = "3", bool halfOnFold = false,
        bool namedVariables = true, string? id = null, string? materialId = null)
    {
        Piece? made = null;
        return Mutate(p => made = ProjectEditor.AddShape(p, name, new ShapeSpec(width, height)
        {
            Bottom = Enum.Parse<ShapeBottom>(OneOf(bottom, "bottom", Enum.GetNames<ShapeBottom>())),
            BottomSize = bottomSize, HalfOnFold = halfOnFold, NamedVariables = namedVariables,
        }, materialId, id), p => new { made!.Id, made.Name, edges = EdgeInfo(ProjectEvaluator.Evaluate(p).Piece(made.Id)!) });
    }

    [McpServerTool(Name = "set_edge_length")]
    [Description("Gives the straight outline edge `index` (0-based) a length by moving one end along it (the end on the fold or centre line stays). A number shifts the formulas of that end; a formula such as `waist/4 + 2` ties it to the other end in every size. Returns the moved point.")]
    public string SetEdgeLength(string piece, int index, string length)
    {
        string? moved = null;
        return Mutate(p => moved = ProjectEditor.SetEdgeLength(p, piece, index, length), _ => moved);
    }

    [McpServerTool(Name = "remove_piece")]
    [Description("Removes a piece (and its seams, notions, embroidery).")]
    public string RemovePiece(string piece)
    {
        List<Piece> before = [];
        return Mutate(p =>
        {
            before = [.. p.Pieces];
            ProjectEditor.RemovePiece(p, piece);
        }, p => new { removed = before.Except(p.Pieces).Select(x => x.Id) });
    }

    [McpServerTool(Name = "duplicate_piece")]
    [Description("Copies a piece with its notions and embroidery under a new name and puts it beside the original. Seams are not copied.")]
    public string DuplicatePiece(string piece, string newName) =>
        Mutate(p => ProjectEditor.DuplicatePiece(p, piece, newName), p => new { id = p.Pieces[^1].Id });

    [McpServerTool(Name = "turn_piece")]
    [Description("Turns a piece over or by 90 degrees, in place on the canvas. Its formulas (points, notions, embroidery) and those of other pieces that use its points are rewritten, so it still follows every size. The 3D view expects garment pieces with x = 0 as the centre line and the hem down: only flip-horizontal keeps it right.")]
    public string TurnPiece(string piece, [Description("flip-horizontal, flip-vertical, rotate-right or rotate-left")] string turn) =>
        Mutate(p => ProjectEditor.TurnPiece(p, piece, turn switch
        {
            "flip-horizontal" => PieceTurn.FlipHorizontal,
            "flip-vertical" => PieceTurn.FlipVertical,
            "rotate-right" => PieceTurn.RotateRight,
            "rotate-left" => PieceTurn.RotateLeft,
            _ => throw new EditException($"Unknown turn '{turn}': use flip-horizontal, flip-vertical, rotate-right or rotate-left."),
        }));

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
            if (name != null) Renaming.RenamePiece(p, pc, name);
            if (materialId != null) ProjectEditor.AssignMaterial(p, pc.Id, materialId);
            if (cutCount != null) pc.CutCount = InRange(cutCount.Value, "cutCount", 1, 100);
            if (cutOnFold != null) pc.CutOnFold = cutOnFold.Value;
            if (mirroredPair != null) pc.MirroredPair = mirroredPair.Value;
            if (seamAllowance != null) pc.SeamAllowance = Formula(seamAllowance, "seamAllowance");
            if (notes != null) pc.Notes = notes;
            if (layoutX != null) pc.LayoutX = layoutX.Value;
            if (layoutY != null) pc.LayoutY = layoutY.Value;
            if (region != null) pc.Placement.Region = OneOf(region, "region", Core.Rendering.GarmentRenderer.Regions);
            if (top != null) pc.Placement.Top = InRange(top.Value, "top", -Core.Drape.GarmentDrape.MaxPlacement, Core.Drape.GarmentDrape.MaxPlacement);
            if (offset != null) pc.Placement.Offset = InRange(offset.Value, "offset", -Core.Drape.GarmentDrape.MaxPlacement, Core.Drape.GarmentDrape.MaxPlacement);
            if (mirror != null) pc.Placement.Mirror = mirror.Value;
            if (hidden3D != null) pc.Placement.Hidden = hidden3D.Value;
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
    [Description("Moves several points of a piece together by dx, dy (cm; y grows downward). Formulas are kept and only shifted; points that depend on other moved points are not moved twice. Curve handles of a moved point go with it; a handle moved at a smooth joint turns the opposite one unless breakHandles.")]
    public string MovePoints(string piece, List<string> names, double dx, double dy, bool breakHandles = false) =>
        Mutate(p => ProjectEditor.DragPoints(p, piece, names, dx, dy, breakHandles));

    [McpServerTool(Name = "align_points")]
    [Description("Lines points up with a reference point: vertical=true gives them the same x (one above another), false the same y. They become references to that point, so they stay aligned in every size.")]
    public string AlignPoints(string piece, List<string> names, string reference, bool vertical) =>
        Mutate(p => ProjectEditor.AlignPoints(p, piece, names, reference, vertical));

    [McpServerTool(Name = "measure", ReadOnly = true)]
    [Description("Measures between two points of a piece in cm: straight, horizontal (dx) and vertical (dy) distance and, when both lie on the outline, along the edges both ways round.")]
    public string Measure(string piece, string from, string to)
    {
        var source = ProjectEditor.GetPiece(session.Require(), piece);
        var ev = ProjectEvaluator.Evaluate(session.Require()).Piece(source.Id)!;
        if (!ev.Points.TryGetValue(from, out var a)) throw new EditException($"No point '{from}' in {source.Name}");
        if (!ev.Points.TryGetValue(to, out var b)) throw new EditException($"No point '{to}' in {source.Name}");
        var m = PatternMeasure.Between(ev, a, b);
        double? R(double? v) => v is { } x ? Math.Round(x, 2) : null;
        return Ok(new { ok = true, straight = R(m.Straight), dx = R(m.Dx), dy = R(m.Dy), along = R(m.Along), alongOtherWay = R(m.AlongOther) });
    }

    [McpServerTool(Name = "remove_point")]
    [Description("Removes a point and every segment that uses it.")]
    public string RemovePoint(string piece, string name) => Mutate(p => ProjectEditor.RemovePoint(p, piece, name));

    [McpServerTool(Name = "rename_point")]
    [Description("Renames a point and updates all formulas and segments referencing it.")]
    public string RenamePoint(string piece, string oldName, string newName) => Mutate(p => ProjectEditor.RenamePoint(p, piece, oldName, newName));

    [McpServerTool(Name = "set_outline")]
    [Description("Replaces the piece outline with a closed loop through the given point names (in order, clockwise recommended). Edges between points that were neighbours before keep their curve, allowance, label and seam; new ones are straight: turn them into curves with set_edge.")]
    public string SetOutline(string piece, List<string> points) => Mutate(p => ProjectEditor.SetOutlineFromPoints(p, piece, points));

    [McpServerTool(Name = "add_segment")]
    [Description("Appends an outline edge or (internal=true) an internal line such as a dart leg or pocket placement. With `index` the outline edge is inserted as that number between two edges, which then meet its ends (the edge before ends at `from`, the one after starts at `to`), so the outline stays closed and seams keep their edges. kind: Line, Quadratic (control1) or Cubic (control1, control2). Outline edges must chain: each edge starts where the previous ended and the last ends at the first start.")]
    public string AddSegment(string piece, string from, string to, string kind = "Line", string? control1 = null, string? control2 = null,
        bool @internal = false, [Description("Allowance formula overriding the piece default; '0' for none")] string? seamAllowance = null,
        [Description("Edge lies on the fold")] bool fold = false, string? label = null, [Description("Insert into the outline as this edge (0-based)")] int? index = null) =>
        Mutate(p => ProjectEditor.AddSegment(p, piece, from, to, ParseKind(kind), control1, control2, @internal, seamAllowance, fold, label, index));

    [McpServerTool(Name = "list_blocks", ReadOnly = true)]
    [Description("Lists ready parametric blocks (bodice, women's fitted bodice with bust and waist darts, sleeve, trousers, skirt, …) for insert_block.")]
    public static string ListBlocks() =>
        string.Join("\n", BlockLibrary.All.Select(b => $"{b.Id}: {b.NameEn} – {b.DescriptionEn}"));

    [McpServerTool(Name = "insert_block")]
    [Description("Inserts a block from list_blocks as a new piece drafted from the project's measurements; missing measurements and variables (ease, lengths…) are added, named in the project's language. Returns the piece id and its numbered edges, ready for add_seam. Insert bodice blocks before the sleeve so that its cap fits. The fitted bodice ends in the waist, which has the length of the waist of the skirt blocks: sew them together for a dress and open it with add_zip. A circle-skirt block (full, three-quarter, half, quarter) also makes the back (`also`) and the side seam.")]
    public string InsertBlock(string blockId, string? name = null, string? materialId = null)
    {
        Piece? piece = null;
        List<Piece> also = [];
        return Mutate(p =>
        {
            OneOf(blockId, "block", BlockLibrary.All.Select(b => b.Id));
            if (materialId != null && p.FindMaterial(materialId) == null) throw new EditException($"No material '{materialId}'");
            var before = p.Pieces.ToHashSet();
            piece = BlockLibrary.Insert(p, blockId, name, materialId);
            also = p.Pieces.Where(x => x != piece && !before.Contains(x)).ToList();
        }, p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            object Made(Piece x) => new { x.Id, x.Name, edges = EdgeInfo(ev.Piece(x.Id)!) };
            return also.Count == 0 ? Made(piece!) : new { piece!.Id, piece.Name, edges = EdgeInfo(ev.Piece(piece.Id)!), also = also.Select(Made) };
        });
    }

    [McpServerTool(Name = "add_facing")]
    [Description("Makes a facing for neighbouring outline edges of a piece (0-based indexes; a neckline, armhole, front edge or a waist without a waistband): a new piece `width` cm wide (formula) that follows the piece in every size. Its ends run along the edges next to the chosen ones, an end on the fold stays on the fold. Make one for the front and one for the back. Returns the piece id and its numbered edges.")]
    public string AddFacing(string piece, List<int> edges, string width = "5", string? name = null)
    {
        Piece? facing = null;
        return Mutate(p => facing = ProjectEditor.FacingFromEdges(p, piece, edges, width, name),
            p => new { facing!.Id, facing.Name, edges = EdgeInfo(ProjectEvaluator.Evaluate(p).Piece(facing.Id)!) });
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
            if (kind != null || control1 != null || control2 != null)
            {
                var k = kind != null ? ParseKind(kind) : pc.Outline[index].Kind;
                var (c1, c2) = (control1 ?? pc.Outline[index].Control1, control2 ?? pc.Outline[index].Control2);
                if (k == SegmentKind.Quadratic && c1 == null) throw new EditException("Quadratic needs control1");
                if (k == SegmentKind.Cubic && (c1 == null || c2 == null)) throw new EditException("Cubic needs control1 and control2 (curve_edge creates them for you)");
                if (k == SegmentKind.Line && (control1 ?? control2) != null) throw new EditException("Line has no control points: pass kind Quadratic or Cubic");
                ProjectEditor.SetEdgeCurve(p, pc.Id, index, k, c1, c2);
            }
            var s = pc.Outline[index];
            if (seamAllowance != null) s.SeamAllowance = seamAllowance.Length == 0 ? null : Formula(seamAllowance, "seamAllowance");
            if (fold != null) s.IsFold = fold.Value;
            if (label != null) s.Label = label;
        });

    [McpServerTool(Name = "remove_segment")]
    [Description("Removes outline edge (or internal line when internal=true) number `index` (0-based). joinNeighbours takes the edge out and lets the edges beside it meet in one point, so the outline stays closed.")]
    public string RemoveSegment(string piece, int index, bool @internal = false, bool joinNeighbours = false) =>
        Mutate(p =>
        {
            if (joinNeighbours && !@internal)
            {
                ProjectEditor.RemoveEdge(p, piece, index);
                return;
            }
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
        Enum.Parse<SegmentKind>(OneOf(kind, "segment kind", Enum.GetNames<SegmentKind>()));

    // ------------------------------------------------------------------ materials, seams, notions, embroidery, instructions

    [McpServerTool(Name = "add_material")]
    [Description("Adds a material. fabric: cotton, denim, linen, wool, tweed, silk, jersey, fleece, leather, corduroy, canvas, oxford, flannel, satin, knit. Optional pattern: none, stripes, checks, dots, herringbone with patternColor.")]
    public string AddMaterial(string name, string fabric, [Description("#RRGGBB")] string color, double? gsm = null, string? id = null,
        string? pattern = null, string? patternColor = null, double? width = null,
        [Description("The fabric is cut folded lengthwise (two layers); the cutting plan shows it so")] bool? cutFolded = null,
        [Description("% the fabric shrinks in the wash (0-20); the length to buy grows by it")] double? shrinkage = null,
        [Description("How folded fabric is laid: half (one fold) or middle (both selvedges to the middle, two folds); auto = what needs less fabric")] string? foldLayout = null) =>
        Mutate(p =>
        {
            var m = ProjectEditor.AddMaterial(p, name, fabric, color, gsm, id);
            MaterialLook(m, pattern, patternColor, gsm, width, shrinkage);
            m.CutFolded = cutFolded ?? false;
            if (foldLayout != null) m.FoldLayout = ParseFoldLayout(foldLayout);
        }, p => new { id = p.Materials[^1].Id });

    private static string? ParseFoldLayout(string value) => OneOf(value, "foldLayout", [.. FoldLayouts.All, "auto"]) is var way && way == "auto" ? null : way;

    private static void MaterialLook(Material m, string? pattern, string? patternColor, double? gsm, double? width, double? shrinkage)
    {
        if (shrinkage != null) m.Shrinkage = InRange(shrinkage.Value, "shrinkage", 0, Core.Export.MaterialLayout.MaxShrinkage);
        if (pattern != null) m.Pattern = OneOf(pattern, "pattern", Patterns);
        if (patternColor != null) m.PatternColor = Colour(patternColor, "patternColor");
        if (gsm != null) m.Gsm = InRange(gsm.Value, "gsm", 5, 2000);
        if (width != null) m.Width = InRange(width.Value, "width", 10, 500);
    }

    [McpServerTool(Name = "update_material")]
    [Description("Changes material properties; only given values change.")]
    public string UpdateMaterial(string id, string? name = null, string? fabric = null, string? color = null, double? gsm = null,
        string? pattern = null, string? patternColor = null, double? width = null,
        [Description("% the fabric shrinks in the wash (0-20)")] double? shrinkage = null, bool? cutFolded = null, [Description("half, middle or auto")] string? foldLayout = null) =>
        Mutate(p =>
        {
            var m = p.FindMaterial(id) ?? throw new EditException($"No material '{id}'");
            if (name != null) m.Name = name;
            if (fabric != null) m.Fabric = OneOf(fabric, "fabric", FabricTypes.All);
            if (color != null) m.Color = Colour(color, "color");
            if (cutFolded != null) m.CutFolded = cutFolded.Value;
            if (foldLayout != null) m.FoldLayout = ParseFoldLayout(foldLayout);
            MaterialLook(m, pattern, patternColor, gsm, width, shrinkage);
        });

    [McpServerTool(Name = "remove_material")]
    [Description("Removes a material (pieces using it fall back to the first material).")]
    public string RemoveMaterial(string id) => Mutate(p => ProjectEditor.RemoveMaterial(p, id));

    [McpServerTool(Name = "add_seam")]
    [Description("Sews outline edge edgeA of pieceA to edgeB of pieceB (0-based). One seam per real seam; an edge can be sewn once. A side made of several edges (waistband to front + back): the rest in moreA / moreB as pieceId:edgeIndex. ease = intended difference A - B in cm (3) or percent of B (-15% for stretched ribbing). check_pattern compares the lengths.")]
    public string AddSeam(string pieceA, int edgeA, string pieceB, int edgeB, string? threadColor = null, [Description("0-3")] int topstitchRows = 0, string? name = null,
        List<string>? moreA = null, List<string>? moreB = null, string? ease = null)
    {
        List<Seam>? parts = null;
        return Mutate(p =>
        {
            var seam = ProjectEditor.AddSeam(p, pieceA, edgeA, pieceB, edgeB, null, 0, name);
            var (a, b) = (seam.SideA().Concat(Edges(p, moreA ?? [])).ToList(), seam.SideB().Concat(Edges(p, moreB ?? [])).ToList());
            // a whole crotch sewn to its mirror image: split below
            if (a.Count > 1 && a.ToHashSet().SetEquals(b)) seam.SetEdges(a, b);
            else
                foreach (var (list, sideA) in new[] { (a, true), (b, false) })
                foreach (var (piece, edge) in list.Skip(1))
                    ProjectEditor.AddSeamEdge(p, seam.Id, sideA, piece, edge);
            SeamLook(p, seam, threadColor, topstitchRows, ease);
            parts = ProjectEditor.SplitMirrorSeam(p, seam);
        }, p => SeamResult(p, parts!));
    }

    [McpServerTool(Name = "update_seam")]
    [Description("Corrects a seam (id or name); only given values change. a and b replace the whole side, e.g. [\"front:0\",\"back:0\"]. ease \"\" = none.")]
    public string UpdateSeam(string id, List<string>? a = null, List<string>? b = null, string? ease = null, string? name = null, string? threadColor = null,
        [Description("0-3")] int? topstitchRows = null)
    {
        List<Seam>? parts = null;
        return Mutate(p =>
        {
            var seam = ProjectEditor.GetSeam(p, id);
            if (!seam.SetEdges(a == null ? seam.SideA().ToList() : Edges(p, a), b == null ? seam.SideB().ToList() : Edges(p, b)))
                throw new EditException("A side of a seam needs at least one edge");
            if (name != null) seam.Name = name;
            SeamLook(p, seam, threadColor, topstitchRows, ease ?? seam.Ease);
            parts = ProjectEditor.SplitMirrorSeam(p, seam);
        }, p => SeamResult(p, parts!));
    }

    [McpServerTool(Name = "remove_seam")]
    [Description("Removes a seam (id or name).")]
    public string RemoveSeam(string id) => Mutate(p => ProjectEditor.RemoveSeam(p, ProjectEditor.GetSeam(p, id)));

    private static List<(string Piece, int Edge)> Edges(Project p, List<string> items) => items.Select(item =>
    {
        var colon = item.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(item[(colon + 1)..], out var edge)) throw new EditException($"'{item}' is not pieceId:edgeIndex");
        var piece = ProjectEditor.GetPiece(p, item[..colon]);
        if (edge < 0 || edge >= piece.Outline.Count) throw new EditException($"{piece.Name} has edges 0..{piece.Outline.Count - 1}, not {edge}");
        return (piece.Id, edge);
    }).ToList();

    private static void SeamLook(Project p, Seam seam, string? threadColor, int? topstitchRows, string? ease)
    {
        if (threadColor != null) seam.ThreadColor = threadColor.Length == 0 ? "" : Colour(threadColor, "threadColor");
        if (topstitchRows != null) seam.TopstitchRows = InRange(topstitchRows.Value, "topstitchRows", 0, 3);
        ProjectEditor.SetSeamEase(p, seam.Id, ease);
        ProjectEditor.RequireUnsewnEdges(p, seam);
    }

    private static object SeamResult(Project p, List<Seam> parts) => parts.Count == 1 ? SeamResult(p, parts[0]) : new
    {
        note = "Both sides had the same edges: each edge is sewn to its own mirror image, so this became one seam per edge (two fronts together, two backs together).",
        seams = parts.Select(s => SeamResult(p, s)),
    };

    /// <summary>The compared lengths come back at once, so a wrong edge is noticed when the seam is made.</summary>
    private static object SeamResult(Project p, Seam seam)
    {
        var m = SeamCheck.Measure(ProjectEvaluator.Evaluate(p), seam);
        // the crotch of trousers is two seams; comparing front and back there would only mislead
        var warning = LegOutline.JoinsFrontToBackAtTheCentre(ProjectEvaluator.Evaluate(p), seam)
            ? "These are the centre edges above the crotch: sew front to front and back to back (the same edge on both sides), as two seams." : null;
        return new { seam.Id, lengthA = N(m.A), lengthB = N(m.B), fits = m.Ok && warning == null, m.Error, warning };
    }

    [McpServerTool(Name = "add_accessory")]
    [Description("Adds a notion on a piece. type: button, zipper, ribbon, patch, snap, clip, fringe, rivet, buckle, drawstring, lace, label, elastic. x,y are formulas in piece coordinates; zipper, ribbon, fringe, lace, drawstring and elastic also need x2,y2 (size is their width; the distance is the length to cut unless `length` gives another); count>1 repeats evenly from (x,y) to (x2,y2). finish: plastic, metal, wood, horn, pearl, fabric, leather.")]
    public string AddAccessory(string type, string piece, string x, string y, string? x2 = null, string? y2 = null, int count = 1,
        [Description("Diameter / width in cm")] double size = 1.2, string color = "#F2F2F2", string finish = "plastic", string? name = null, string? text = null,
        [Description("How many finished parts get these (2 for one button on each of two cuffs); the shopping list counts count × sets")] int sets = 1,
        [Description("Formula of the length to cut of a ribbon, lace, drawstring, fringe or elastic when it is longer than drawn ('140' for a cord through a tunnel, 'waist - 5'); '0' = made of the fabric, nothing to buy")] string? length = null) =>
        Mutate(p =>
        {
            InRange(count, "count", 1, 500);
            var added = ProjectEditor.AddAccessory(p, type, piece, x, y, x2, y2, count, size, color, finish, name, text);
            added.Sets = (int)InRange(sets, "sets", 1, 100);
            if (!string.IsNullOrWhiteSpace(length)) added.CutLength = Formula(length, "length");
            CheckAccessory(added);
        }, p => new { id = p.Accessories[^1].Id });

    [McpServerTool(Name = "update_accessory")]
    [Description("Changes a notion by id; only given values change. length '' = as drawn again.")]
    public string UpdateAccessory(string id, string? type = null, string? piece = null, string? x = null, string? y = null, string? x2 = null, string? y2 = null, int? count = null,
        double? size = null, string? color = null, string? finish = null, string? name = null, string? text = null, int? sets = null, string? length = null) =>
        Mutate(p =>
        {
            var a = p.Accessories.FirstOrDefault(z => z.Id == id) ?? throw new EditException($"No accessory '{id}'");
            if (type != null) a.Type = OneOf(type, "type", AccessoryTypes.All);
            if (piece != null) a.PieceId = ProjectEditor.GetPiece(p, piece).Id;
            if (x != null) a.X = Formula(x, "x");
            if (y != null) a.Y = Formula(y, "y");
            if (x2 != null) a.X2 = Formula(x2, "x2");
            if (y2 != null) a.Y2 = Formula(y2, "y2");
            if (count != null) a.Count = count.Value;
            if (size != null) a.Size = size.Value;
            if (color != null) a.Color = Colour(color, "color");
            if (finish != null) a.Finish = finish;
            if (name != null) a.Name = name;
            if (text != null) a.Text = text;
            if (sets != null) a.Sets = (int)InRange(sets.Value, "sets", 1, 100);
            if (length != null) a.CutLength = length.Trim().Length == 0 ? null : Formula(length, "length");
            else if (type != null && !AccessoryTypes.IsCutToLength(a.Type)) a.CutLength = null;
            CheckAccessory(a);
        });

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
        Mutate(p => ProjectEditor.AddEmbroideryStroke(p, piece, points, color, OneOf(stitch, "stitch", Stitches), InRange(width, "width (mm)", 0.1, 100), closed, embroideryName));

    [McpServerTool(Name = "add_text_embroidery")]
    [Description("Embroiders text (monogram / lettering) on a piece using a built-in single-stroke font. x,y = top-left in piece cm, height in cm.")]
    public string AddTextEmbroidery(string piece, string text, double x, double y, double height, string color, string stitch = "satin", double width = 1.5) =>
        Mutate(p =>
        {
            InRange(height, "height", 0.2, 100);
            OneOf(stitch, "stitch", Stitches);
            InRange(width, "width (mm)", 0.1, 100);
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
        Mutate(p =>
        {
            if (index != null) InRange(index.Value, "index", 0, p.Instructions.Count);
            ProjectEditor.AddInstruction(p, title, body, pieces, seams == null ? null : SeamIds(p, seams), index);
        });

    [McpServerTool(Name = "draft_instructions")]
    [Description("Writes a first draft of the sewing instructions from the project: cutting, interfacing, darts, one illustrated step per seam in the order of the seams, notions, hems. Edit the steps afterwards (order, wording). When there are steps already, complete=true keeps them and adds only what is missing, in the order of work (darts, pockets, fly or zip, seams, waistband, hem); replace=true writes them anew but keeps the steps of the assistants (pocket, fly, zip, waistband). Refused without either. complete also brings steps up to date that the program wrote and nobody has edited (loose pieces, notions, hems, the sizes in the waistband step) and removes those with nothing left to say. Returns the steps added, updated and removed, with their index and role.")]
    public string DraftInstructions(bool replace = false, [Description("pl or en (default: the project's)")] string? language = null, bool complete = false)
    {
        var pl = ExportLanguage(language) == "pl";
        if (complete && replace) throw new EditException("Use either complete or replace");
        InstructionChanges? changes = null;
        return Mutate(p => changes = InstructionDraft.Track(p, () =>
        {
            if (complete) InstructionDraft.Complete(p, pl);
            else InstructionDraft.Apply(p, pl, replace);
        }), p =>
        {
            object[] Listed(IEnumerable<InstructionStep> steps) => [.. steps.Select(s => new { index = p.Instructions.IndexOf(s), s.Title, s.Role })];
            return new { steps = p.Instructions.Count, added = Listed(changes!.Added), updated = Listed(changes.Updated), removed = changes.Removed.Select(s => s.Title) };
        });
    }

    [McpServerTool(Name = "update_instruction_step")]
    [Description("Edits instruction step `index` (0-based). Only given values change.")]
    public string UpdateInstructionStep(int index, string? title = null, string? body = null, List<string>? pieces = null, List<string>? seams = null) =>
        Mutate(p =>
        {
            var s = Step(p, index);
            if (title != null) s.Title = title;
            if (body != null) s.Body = body;
            if (pieces != null) s.Pieces = pieces.Select(x => ProjectEditor.GetPiece(p, x).Id).ToList();
            if (seams != null) s.Seams = SeamIds(p, seams);
        });

    [McpServerTool(Name = "add_step_figure")]
    [Description("Adds an illustration to instruction step `index` (0-based), like in sewing books. kind: auto (drawings of the step's seams), seam (seamId: the two pieces right sides together with stitching and pins), pieces (pieceIds laid flat, side 'right'/'wrong'), section (sectionType: seam-open, seam-side, seam-overlock, seam-french, seam-flat-felled, seam-topstitched, hem-double, hem-single (twin needle), hem-blind, zip-invisible, zip-topstitched, band-folded (rib band), band-waist, band-cuff, band-placket, strap, facing-understitched, binding, enclosed-edge, enclosed-interfaced, leg-in-leg), machine (stitch: straight, zigzag, stretch, overlock, coverstitch, twin-needle, blind-hem, buttonhole, bartack; length/width mm, needle, foot, notes), cutting (materialId optional). caption is printed under the figure.")]
    public string AddStepFigure(int index, string kind, string? caption = null, string? seamId = null, List<string>? pieceIds = null, string side = "right",
        string? sectionType = null, string? stitch = null, double length = 2.5, double width = 0, string? needle = null, string? foot = null,
        string? notes = null, string? materialId = null) =>
        Mutate(p =>
        {
            var step = Step(p, index);
            List<StepFigure> figs = kind switch
            {
                "auto" => FigureFactory.ForStep(p, step),
                "seam" => [FigureFactory.ForSeam(p, ProjectEditor.GetSeam(p, seamId ?? throw new EditException("seamId is required")))],
                "pieces" => [FigureFactory.ForPieces(p, (pieceIds ?? step.Pieces).Select(x => ProjectEditor.GetPiece(p, x).Id), OneOf(side, "side", ["right", "wrong"]))],
                "section" => [FigureFactory.Section(OneOf(sectionType ?? "", "sectionType", SectionTypes.All))],
                "machine" => [FigureFactory.Machine(OneOf(stitch ?? "straight", "stitch", MachineStitches.All), InRange(length, "length (mm)", 0, 20), InRange(width, "width (mm)", 0, 20), needle ?? "", foot ?? "", notes: notes ?? "")],
                "cutting" => [FigureFactory.Cutting(materialId == null || p.FindMaterial(materialId) != null ? materialId : throw new EditException($"No material '{materialId}'"))],
                _ => throw new EditException($"Unknown figure kind '{kind}'. Use one of: auto, seam, pieces, section, machine, cutting"),
            };
            foreach (var f in figs)
            {
                if (caption != null) f.Caption = caption;
                ProjectEditor.AddFigure(p, index, f);
            }
        });

    [McpServerTool(Name = "add_step_image")]
    [Description("Adds a photo or drawing (JPEG/PNG file) as a figure of instruction step `index`.")]
    public string AddStepImage(int index, [Description("Absolute path of a .jpg or .png file")] string path, string? caption = null) =>
        Mutate(p =>
        {
            Step(p, index);
            var data = File.ReadAllBytes(path);
            // the booklet would leave it out without a word
            if (ImageCodec.IsPng(data) && ImageCodec.DecodePng(data) == null) throw new EditException("This PNG is damaged, interlaced or not 8-bit, so the booklet cannot show it. Save it as JPEG or as a plain 8-bit PNG.");
            var img = ProjectEditor.AddImage(p, data, Path.GetFileName(path));
            ProjectEditor.AddFigure(p, index, new StepFigure { Kind = FigureKinds.Image, ImageId = img.Id, Caption = caption ?? "" });
        });

    [McpServerTool(Name = "remove_step_figure")]
    [Description("Removes figure `figure` (0-based) from instruction step `index`.")]
    public string RemoveStepFigure(int index, int figure) =>
        Mutate(p =>
        {
            var figs = Step(p, index).Figures;
            if (figure < 0 || figure >= figs.Count) throw new EditException("Figure out of range");
            figs.RemoveAt(figure);
            ProjectEditor.RemoveUnusedImages(p);
        });

    [McpServerTool(Name = "set_step_pose")]
    [Description("Sets how a piece is posed in the 3D view at instruction step `index`: translation (cm) and rotation (degrees) relative to its place on the mannequin, and whether it is flipped (wrong side up). Used to show how pieces are put together.")]
    public string SetStepPose(int index, string piece, double x = 0, double y = 0, double z = 0, double rotX = 0, double rotY = 0, double rotZ = 0, bool flipped = false) =>
        Mutate(p =>
        {
            var pc = ProjectEditor.GetPiece(p, piece);
            Step(p, index).Poses[pc.Id] = new PieceTransform { X = x, Y = y, Z = z, RotX = rotX, RotY = rotY, RotZ = rotZ, Flipped = flipped };
        });

    [McpServerTool(Name = "remove_instruction_step")]
    [Description("Removes instruction step `index` (0-based).")]
    public string RemoveInstructionStep(int index) =>
        Mutate(p =>
        {
            p.Instructions.Remove(Step(p, index));
        });

    // ------------------------------------------------------------------ evaluation & export

    [McpServerTool(Name = "evaluate", ReadOnly = true)]
    [Description("Evaluates the pattern (optionally with temporary measurement overrides) and reports problems, piece sizes, areas, edge lengths and fabric usage. Use it to check your work.")]
    public string Evaluate([Description("Optional measurement overrides")] Dictionary<string, double>? measurements = null)
    {
        var p = session.Require();
        foreach (var (name, value) in measurements ?? [])
        {
            if (p.Measurements.All(m => m.Name != name)) throw new EditException($"Unknown measurement '{name}'");
            CheckMeasurement(name, value);
        }
        var ev = ProjectEvaluator.Evaluate(p, measurements);
        return Ok(new
        {
            ok = !ev.AllErrors.Any(), notSaved = session.NotSaved,
            problems = Problems(ev),
            pieces = ev.Pieces.Select(x => new
            {
                x.Source.Id, x.Source.Name, valid = x.IsValid,
                width = N(x.Bounds.Width), height = N(x.Bounds.Height), areaCm2 = N(x.Area),
                edges = x.Edges.Select((e, i) => $"{i}: {e.Source.From}-{e.Source.To} {N(e.Length)} cm"),
            }),
            seams = p.Seams.Select(s =>
            {
                var m = SeamCheck.Measure(ev, s);
                return new { s.Id, s.Name, lengthA = N(m.A), lengthB = N(m.B), ease = N(m.Ease), ok = m.Ok, error = m.Error };
            }),
            fabricCm2 = ev.FabricAreaByMaterial().ToDictionary(kv => kv.Key, kv => N(kv.Value)),
        });
    }

    [McpServerTool(Name = "check_pattern", ReadOnly = true)]
    [Description("Checks the pattern in the default measurements and in every size: formulas, closed outlines, seam lengths (several edges, darts and intended ease included), pieces wider than the fabric, missing grain lines, allowances overlapping at a slit, parts without seams, edges sewn twice, edges sewn together with different seam allowances, sizes lacking a measurement the pattern uses. Run it before exporting. Whether the garment fits the body is told by get_fit_report.")]
    public string CheckPattern()
    {
        var issues = PatternCheck.Run(session.Require());
        return Ok(new { ok = issues.Count == 0, issues = issues.Select(i => new { kind = i.Kind.ToString(), i.Message, i.PieceId, i.SeamId, sizes = i.AllSizes ? "all" : string.Join(", ", i.Sizes) }) });
    }

    [McpServerTool(Name = "get_fit_report", ReadOnly = true)]
    [Description("Compares the sewn garment with the body in every size (or in one `profile`): girth at chest, waist and hips with the ease and a verdict (TooTight, Fitted, Regular, Loose, Gathered), whether the neck opening goes over the head (fabric stretch, zips, slits and button plackets counted) and the waist opening over the hips (GoesOver, TooSmall). Verdict CannotTell comes with the reason, usually a missing side seam, closure or measurement: girths need a seam between front and back; openings are recognised from zipper/button accessories and from internal lines labelled slit/opening/fly that start at the edge. fits is true, false or \"unknown\": unknown means that something could not be measured (see the notes), not that the garment fits. The notes are in the language of the project. Fix every problem or confirm that it is intended.")]
    public string GetFitReport(string? profile = null)
    {
        var p = session.Require();
        var sizes = profile == null ? FitReport.Run(p, session.Language)
            : [FitReport.Measure(PatternCheck.EvaluateSize(p, p.FindProfile(profile) ?? throw new EditException($"No profile '{profile}'")), profile, session.Language)];
        // nothing measured is not the same as everything fits
        object fits = sizes.Any(s => s.Rows.Any(r => r.IsProblem)) ? false
            : sizes.All(s => s.Rows.Count > 0 && s.Rows.All(r => r.Verdict != FitVerdict.CannotTell)) ? true : "unknown";
        return Ok(new
        {
            ok = true, fits,
            sizes = sizes.Select(s => new
            {
                s.Size,
                rows = s.Rows.Select(r => new
                {
                    point = r.Point.ToString(), body = R(r.Body), garment = R(r.Garment), ease = R(r.Ease), opened = R(r.Opened), verdict = r.Verdict.ToString(),
                    note = r.Note.Length > 0 ? r.Note : null,
                }),
                note = s.Note.Length > 0 ? s.Note : null,
            }),
        });

        static double? R(double? v) => v is { } x ? Math.Round(x, 1) : null;
    }

    private string ExportLanguage(string? language) => language == null ? session.Language : OneOf(language, "language", ["pl", "en"]);

    [McpServerTool(Name = "export_pdf")]
    [Description("Exports the pattern as a printable 1:1 PDF (tiled on A4/A3/Letter sheets with an assembly map and a 5 cm test square, or one large Plotter page). Uses the active profile unless `profile` is given; with `nested` every measurement profile (size) is drawn on one nested pattern, each in its own colour and line style.")]
    public string ExportPdf(string path, [Description("A4, A3, Letter or Plotter")] string paper = "A4", [Description("Default: whichever way needs fewer sheets")] bool? landscape = null,
        string? profile = null, [Description("pl or en (default: the project's)")] string? language = null,
        [Description("Print all sizes (measurement profiles) nested on one pattern")] bool nested = false,
        [Description("Ids or names of the pieces to print, e.g. only a changed one; default: all")] List<string>? pieces = null)
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var ev = ProjectEvaluator.Evaluate(clone);
        var options = new PrintOptions
        {
            Paper = Enum.Parse<PaperSize>(OneOf(paper, "paper", Enum.GetNames<PaperSize>())),
            Landscape = landscape ?? false, Language = ExportLanguage(language),
            ProfileName = nested ? string.Join(", ", clone.Profiles.Select(x => x.Name)) : string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile,
            Render = new RenderOptions { PieceIds = pieces is { Count: > 0 } ? pieces.Select(x => ProjectEditor.GetPiece(clone, x).Id).ToHashSet() : null },
            NestedSizes = nested ? (clone.Profiles.Count >= 2 ? NestedSizes.Evaluate(clone) : throw new EditException("Nested printing needs at least two measurement profiles.")) : null,
        };
        var sheets = PrintExporter.SheetCounts(ev, options);
        options.Landscape = landscape ?? sheets.Landscape < sheets.Portrait;
        var doc = PrintExporter.Export(ev, options);
        path = Out(path);
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count, options.Landscape, sheets = options.Paper == PaperSize.Plotter ? null : new { portrait = sheets.Portrait, landscape = sheets.Landscape } });
    }

    [McpServerTool(Name = "export_projector_pdf")]
    [Description("Exports a PDF for cutting with a projector: a calibration grid, then one untiled 1:1 page per fabric with the cutting layout of every piece copy on the open fabric, in bold lines (pieces cut on the fold are shown whole).")]
    public string ExportProjectorPdf(string path, string? profile = null, [Description("Light lines on black, for dark fabric")] bool dark = false,
        [Description("Show stitching lines as well as cutting lines")] bool seamLines = true, [Description("pl or en (default: the project's)")] string? language = null)
    {
        var clone = ProjectSerializer.Clone(session.Require());
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var doc = ProjectorExporter.Export(ProjectEvaluator.Evaluate(clone), new ProjectorOptions
        {
            Dark = dark, ShowSeamLine = seamLines, Language = ExportLanguage(language), ProfileName = string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile,
        });
        path = Out(path);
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
        path = Out(path);
        DxfExporter.Save(sizes, path);
        return Ok(new { ok = true, path, sizes = sizes.Select(s => s.Name) });
    }

    [McpServerTool(Name = "export_booklet_pdf")]
    [Description("Exports an A4 sewing booklet PDF: cover with 3D renders, shopping list (fabric lengths from a cutting layout, notions, threads), measurements, cutting plan, the project description and every instruction step illustrated in 3D.")]
    public string ExportBookletPdf(string path, string? profile = null, [Description("pl or en (default: the project's)")] string? language = null, CancellationToken cancel = default)
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var doc = BookletExporter.Export(ProjectEvaluator.Evaluate(clone), new BookletOptions
        {
            Language = ExportLanguage(language), ProfileName = string.IsNullOrEmpty(clone.ActiveProfile) ? null : clone.ActiveProfile, Cancel = cancel,
        });
        path = Out(path);
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count });
    }

    [McpServerTool(Name = "export_practice_sheet")]
    [Description("Exports an A4 practice sheet for a beginner at the machine: straight lines, curves and corners, each with a 1 cm seam allowance.")]
    public string ExportPracticeSheet(string path, [Description("pl or en (default: the project's)")] string? language = null)
    {
        var doc = HelpSheets.PracticeSheet(ExportLanguage(language));
        path = Out(path);
        doc.Save(path);
        return Ok(new { ok = true, path, pages = doc.Pages.Count });
    }

    [McpServerTool(Name = "get_shopping_list", ReadOnly = true)]
    [Description("Bill of materials: fabric needed per material (length to buy from a cutting layout on the fabric width, how the fabric is laid and what it takes opened flat when that is less, area), notions (sizeCm of a zip = the length to buy, of an elastic = the length to cut; what is cut to length also has widthCm and the lengthCm of one piece) with quantities, embroidery stabilisers the instructions ask for (kind and size of the piece to cut) and thread colours.")]
    public string GetShoppingList(string? profile = null)
    {
        var p = session.Require();
        var clone = ProjectSerializer.Clone(p);
        if (profile != null) ProjectEditor.SetActiveProfile(clone, profile);
        var ev = ProjectEvaluator.Evaluate(clone);
        var bom = BillOfMaterials.Compute(ev);
        var layouts = CuttingLayout.Compute(ev).ToDictionary(l => l.Material);
        return Ok(new
        {
            fabrics = bom.Fabrics.Select(f => new { laid = layouts[f.Material] is { Folded: true } l ? l.SelvedgesMeetAt == null ? "folded once" : "both selvedges to the middle" : "one layer", flatLengthCm = layouts[f.Material].FlatBuyLength, material = f.Material.Name, id = f.Material.Id, fabric = f.Material.Fabric, color = f.Material.Color,
                widthCm = f.Material.Width, shrinkagePercent = f.Material.Shrinkage, lengthToBuyCm = f.LengthCm, areaM2 = Math.Round(f.AreaM2, 2) }),
            notions = bom.Notions.Select(n => new { n.Type, n.Name, n.Color, n.Finish, sizeCm = n.Size, n.Quantity, widthCm = AccessoryTypes.IsCutToLength(n.Type) ? n.Width : (double?)null, lengthCm = n.Length }),
            stabilisers = bom.Stabilisers.Select(s => new { s.Kind, widthCm = s.Width, heightCm = s.Height, s.Quantity }),
            threads = bom.ThreadColors,
        });
    }

    [McpServerTool(Name = "export_svg")]
    [Description("Exports all pieces as a 1:1 SVG (cm units). showPointNames helps when reviewing construction.")]
    public string ExportSvg(string path, bool showPointNames = false)
    {
        var ev = ProjectEvaluator.Evaluate(session.Require());
        path = Out(path);
        SvgExporter.Save(PatternRenderer.Render(ev, new RenderOptions { Title = ev.Source.Name, ShowPointNames = showPointNames, ShowConstruction = showPointNames }), path);
        return Ok(new { ok = true, path });
    }

    [McpServerTool(Name = "render_preview")]
    [Description("Renders a PNG image: view='pattern' (2D pieces with point names) or view='3d' (garment on the mannequin with fabric textures, stitches, notions and embroidery). angle = rotation around the body in degrees (0 = front, 180 = back). Returns the path; read the image to check your design visually.")]
    public string RenderPreview(string path, string view = "3d", double angle = 20, int width = 900, int height = 1100, int? step = null, CancellationToken cancel = default)
    {
        var p = session.Require();
        InRange(width, "width", 100, 4000);
        InRange(height, "height", 100, 4000);
        if (step != null) Step(p, step.Value);
        path = Out(path);
        var png = OneOf(view, "view", ["pattern", "3d"]) == "pattern"
            ? Core.Rendering.PatternImage.RenderPng(ProjectEvaluator.Evaluate(p), width, height)
            : Core.Rendering.GarmentRenderer.RenderPng(p, width, height, angle, step, cancel);
        File.WriteAllBytes(path, png);
        return Ok(new { ok = true, path });
    }
}

public sealed class PointInput
{
    public string Name { get; set; } = "";
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    public bool? Construction { get; set; }
}
