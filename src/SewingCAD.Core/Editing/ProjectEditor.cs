using System.Text.RegularExpressions;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

public sealed class EditException(string message) : Exception(message);

/// <summary>
/// High-level editing operations shared by the UI and the MCP server.
/// All methods validate input and throw <see cref="EditException"/> with a readable message.
/// </summary>
public static partial class ProjectEditor
{
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex IdentifierRegex();

    public static bool IsValidName(string name) => IdentifierRegex().IsMatch(name ?? "");

    private static void RequireName(string name, string what)
    {
        if (!IsValidName(name))
            throw new EditException($"Invalid {what} name '{name}'. Use letters, digits and '_' (must not start with a digit).");
    }

    private static void RequireFormula(string formula, string what)
    {
        if (!Expression.TryParse(formula, out _, out var error))
            throw new EditException($"Invalid formula for {what}: {error}");
    }

    private static bool NameTaken(Project p, string name) =>
        p.Measurements.Any(m => m.Name == name) || p.Variables.Any(v => v.Name == name);

    // ---------------- measurements & variables ----------------

    public static Measurement SetMeasurement(Project p, string name, double value, string? description = null)
    {
        RequireName(name, "measurement");
        var m = p.Measurements.FirstOrDefault(x => x.Name == name);
        if (m == null)
        {
            if (p.Variables.Any(v => v.Name == name)) throw new EditException($"'{name}' is already a variable");
            m = new Measurement { Name = name };
            p.Measurements.Add(m);
        }
        m.Value = value;
        if (description != null) m.Description = description;
        return m;
    }

    public static void RemoveMeasurement(Project p, string name)
    {
        if (p.Measurements.RemoveAll(m => m.Name == name) == 0) throw new EditException($"No measurement '{name}'");
        foreach (var profile in p.Profiles) profile.Values.Remove(name);
    }

    public static Variable SetVariable(Project p, string name, string formula, string? description = null)
    {
        RequireName(name, "variable");
        RequireFormula(formula, name);
        var v = p.Variables.FirstOrDefault(x => x.Name == name);
        if (v == null)
        {
            if (p.Measurements.Any(m => m.Name == name)) throw new EditException($"'{name}' is already a measurement");
            v = new Variable { Name = name };
            p.Variables.Add(v);
        }
        v.Formula = formula;
        if (description != null) v.Description = description;
        return v;
    }

    public static void RemoveVariable(Project p, string name)
    {
        if (p.Variables.RemoveAll(v => v.Name == name) == 0) throw new EditException($"No variable '{name}'");
    }

    public static MeasurementProfile SetProfile(Project p, string name, IReadOnlyDictionary<string, double> values, bool activate = false)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new EditException("Profile name is required");
        var profile = p.FindProfile(name);
        if (profile == null)
        {
            profile = new MeasurementProfile { Name = name };
            p.Profiles.Add(profile);
        }
        foreach (var kv in values)
        {
            if (p.Measurements.All(m => m.Name != kv.Key))
                throw new EditException($"Unknown measurement '{kv.Key}'");
            profile.Values[kv.Key] = kv.Value;
        }
        if (activate) p.ActiveProfile = name;
        return profile;
    }

    public static void SetActiveProfile(Project p, string? name)
    {
        if (!string.IsNullOrEmpty(name) && p.FindProfile(name) == null) throw new EditException($"No profile '{name}'");
        p.ActiveProfile = name ?? "";
    }

    // ---------------- pieces ----------------

    public static Piece GetPiece(Project p, string idOrName) =>
        p.FindPiece(idOrName) ?? p.Pieces.FirstOrDefault(x => x.Name == idOrName)
        ?? throw new EditException($"No piece '{idOrName}'");

    public static Piece AddPiece(Project p, string name, string? materialId = null, string? id = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new EditException("Piece name is required");
        var piece = new Piece { Name = name };
        if (!string.IsNullOrEmpty(id))
        {
            RequireName(id, "piece id");
            if (p.FindPiece(id) != null) throw new EditException($"Piece id '{id}' already exists");
            piece.Id = id;
        }
        if (!string.IsNullOrEmpty(materialId))
        {
            if (p.FindMaterial(materialId) == null) throw new EditException($"No material '{materialId}'");
            piece.MaterialId = materialId;
        }
        else if (p.Materials.Count > 0) piece.MaterialId = p.Materials[0].Id;
        // place next to the last piece
        if (p.Pieces.Count > 0)
        {
            var last = p.Pieces[^1];
            piece.LayoutX = last.LayoutX + 40;
            piece.LayoutY = last.LayoutY;
        }
        p.Pieces.Add(piece);
        return piece;
    }

    public static void RemovePiece(Project p, string idOrName)
    {
        var piece = GetPiece(p, idOrName);
        p.Pieces.Remove(piece);
        p.Seams.RemoveAll(s => s.PieceA == piece.Id || s.PieceB == piece.Id);
        p.Accessories.RemoveAll(a => a.PieceId == piece.Id);
        p.Embroideries.RemoveAll(e => e.PieceId == piece.Id);
        foreach (var step in p.Instructions)
        {
            step.Pieces.Remove(piece.Id);
            step.Poses.Remove(piece.Id);
        }
    }

    public static Piece DuplicatePiece(Project p, string idOrName, string newName)
    {
        var src = GetPiece(p, idOrName);
        var copy = Serialization.CloneObject(src);
        copy.Id = Guid.NewGuid().ToString("N")[..8];
        copy.Name = newName;
        copy.LayoutX += 40;
        p.Pieces.Add(copy);
        return copy;
    }

    public static PatternPoint SetPoint(Project p, string pieceIdOrName, string name, string x, string y, bool? construction = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireName(name, "point");
        RequireFormula(x, $"{name}.x");
        RequireFormula(y, $"{name}.y");
        var pt = piece.FindPoint(name);
        if (pt == null)
        {
            pt = new PatternPoint { Name = name };
            piece.Points.Add(pt);
        }
        pt.X = x;
        pt.Y = y;
        if (construction.HasValue) pt.IsConstruction = construction.Value;
        return pt;
    }

    public static void RemovePoint(Project p, string pieceIdOrName, string name)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (piece.Points.RemoveAll(x => x.Name == name) == 0) throw new EditException($"No point '{name}' in {piece.Name}");
        bool Uses(Segment s) => s.From == name || s.To == name || s.Control1 == name || s.Control2 == name;
        piece.Outline.RemoveAll(Uses);
        piece.InternalLines.RemoveAll(Uses);
        piece.Notches.Remove(name);
        if (piece.Grainline.Contains(name)) piece.Grainline.Clear();
    }

    /// <summary>Renames a point and rewrites every formula and segment that references it.</summary>
    public static void RenamePoint(Project p, string pieceIdOrName, string oldName, string newName)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireName(newName, "point");
        var pt = piece.FindPoint(oldName) ?? throw new EditException($"No point '{oldName}'");
        if (piece.FindPoint(newName) != null) throw new EditException($"Point '{newName}' already exists");
        pt.Name = newName;
        var local = new Regex($@"(?<![A-Za-z0-9_.]){Regex.Escape(oldName)}\.(?=[xXyY]\b)");
        foreach (var q in piece.Points)
        {
            q.X = local.Replace(q.X, newName + ".");
            q.Y = local.Replace(q.Y, newName + ".");
        }
        var remote = new Regex($@"(?<![A-Za-z0-9_.])({Regex.Escape(piece.Id)}|{Regex.Escape(piece.Name.Replace(" ", ""))})\.{Regex.Escape(oldName)}\.(?=[xXyY]\b)");
        foreach (var other in p.Pieces.Where(o => o != piece))
        foreach (var q in other.Points)
        {
            q.X = remote.Replace(q.X, m => m.Groups[1].Value + "." + newName + ".");
            q.Y = remote.Replace(q.Y, m => m.Groups[1].Value + "." + newName + ".");
        }
        foreach (var s in piece.Outline.Concat(piece.InternalLines))
        {
            if (s.From == oldName) s.From = newName;
            if (s.To == oldName) s.To = newName;
            if (s.Control1 == oldName) s.Control1 = newName;
            if (s.Control2 == oldName) s.Control2 = newName;
        }
        for (var i = 0; i < piece.Notches.Count; i++) if (piece.Notches[i] == oldName) piece.Notches[i] = newName;
        for (var i = 0; i < piece.Grainline.Count; i++) if (piece.Grainline[i] == oldName) piece.Grainline[i] = newName;
    }

    public static Segment AddSegment(Project p, string pieceIdOrName, string from, string to, SegmentKind kind = SegmentKind.Line,
        string? control1 = null, string? control2 = null, bool isInternal = false, string? seamAllowance = null, bool fold = false, string? label = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        foreach (var n in new[] { from, to, control1, control2 }.Where(n => n != null))
            if (piece.FindPoint(n!) == null) throw new EditException($"No point '{n}' in {piece.Name}");
        if (kind == SegmentKind.Quadratic && control1 == null) throw new EditException("Quadratic curve needs control1");
        if (kind == SegmentKind.Cubic && (control1 == null || control2 == null)) throw new EditException("Cubic curve needs control1 and control2");
        if (seamAllowance != null) RequireFormula(seamAllowance, "seam allowance");
        var seg = new Segment
        {
            Kind = kind, From = from, To = to, Control1 = control1, Control2 = control2,
            SeamAllowance = seamAllowance, IsFold = fold, Label = label ?? "",
        };
        (isInternal ? piece.InternalLines : piece.Outline).Add(seg);
        return seg;
    }

    /// <summary>Replaces the outline with a closed loop through the given points (straight lines).</summary>
    public static void SetOutlineFromPoints(Project p, string pieceIdOrName, IReadOnlyList<string> pointNames)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (pointNames.Count < 3) throw new EditException("An outline needs at least 3 points");
        foreach (var n in pointNames)
            if (piece.FindPoint(n) == null) throw new EditException($"No point '{n}' in {piece.Name}");
        piece.Outline.Clear();
        for (var i = 0; i < pointNames.Count; i++)
            piece.Outline.Add(new Segment { From = pointNames[i], To = pointNames[(i + 1) % pointNames.Count] });
    }

    /// <summary>Turns an outline edge into a curve using existing control points.</summary>
    public static void SetEdgeCurve(Project p, string pieceIdOrName, int edgeIndex, SegmentKind kind, string? control1, string? control2)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException($"Edge index {edgeIndex} out of range");
        foreach (var n in new[] { control1, control2 }.Where(n => n != null))
            if (piece.FindPoint(n!) == null) throw new EditException($"No point '{n}'");
        var s = piece.Outline[edgeIndex];
        s.Kind = kind;
        s.Control1 = kind == SegmentKind.Line ? null : control1;
        s.Control2 = kind == SegmentKind.Cubic ? control2 : null;
    }

    // ---------------- materials ----------------

    public static Material AddMaterial(Project p, string name, string fabric, string color, double? gsm = null, string? id = null)
    {
        if (!FabricTypes.All.Contains(fabric)) throw new EditException($"Unknown fabric '{fabric}'. Known: {string.Join(", ", FabricTypes.All)}");
        if (!Export.ColorUtil.IsValid(color)) throw new EditException($"Invalid colour '{color}' (use #RRGGBB)");
        var m = new Material { Name = name, Fabric = fabric, Color = Export.ColorUtil.Normalize(color), Gsm = gsm };
        if (!string.IsNullOrEmpty(id))
        {
            if (p.FindMaterial(id) != null) throw new EditException($"Material id '{id}' already exists");
            m.Id = id;
        }
        p.Materials.Add(m);
        return m;
    }

    public static void AssignMaterial(Project p, string pieceIdOrName, string materialId)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (p.FindMaterial(materialId) == null) throw new EditException($"No material '{materialId}'");
        piece.MaterialId = materialId;
    }

    public static void RemoveMaterial(Project p, string materialId)
    {
        if (p.Materials.RemoveAll(m => m.Id == materialId) == 0) throw new EditException($"No material '{materialId}'");
        foreach (var piece in p.Pieces.Where(x => x.MaterialId == materialId))
            piece.MaterialId = p.Materials.FirstOrDefault()?.Id ?? "";
    }

    // ---------------- seams, accessories, embroidery, instructions ----------------

    public static Seam AddSeam(Project p, string pieceA, int edgeA, string pieceB, int edgeB, string? threadColor = null, int topstitchRows = 0, string? name = null)
    {
        var a = GetPiece(p, pieceA);
        var b = GetPiece(p, pieceB);
        if (edgeA < 0 || edgeA >= a.Outline.Count) throw new EditException($"Edge {edgeA} out of range for {a.Name}");
        if (edgeB < 0 || edgeB >= b.Outline.Count) throw new EditException($"Edge {edgeB} out of range for {b.Name}");
        if (threadColor != null && !Export.ColorUtil.IsValid(threadColor)) throw new EditException($"Invalid colour '{threadColor}'");
        var seam = new Seam
        {
            Name = name ?? $"{a.Name} + {b.Name}", PieceA = a.Id, EdgeA = edgeA, PieceB = b.Id, EdgeB = edgeB,
            ThreadColor = threadColor ?? "", TopstitchRows = topstitchRows,
        };
        p.Seams.Add(seam);
        return seam;
    }

    public static Accessory AddAccessory(Project p, string type, string pieceIdOrName, string x, string y, string? x2 = null, string? y2 = null,
        int count = 1, double size = 1.2, string color = "#F2F2F2", string finish = "plastic", string? name = null, string? text = null)
    {
        if (!AccessoryTypes.All.Contains(type)) throw new EditException($"Unknown accessory type '{type}'. Known: {string.Join(", ", AccessoryTypes.All)}");
        var piece = GetPiece(p, pieceIdOrName);
        RequireFormula(x, "x");
        RequireFormula(y, "y");
        if (x2 != null) RequireFormula(x2, "x2");
        if (y2 != null) RequireFormula(y2, "y2");
        if (!Export.ColorUtil.IsValid(color)) throw new EditException($"Invalid colour '{color}'");
        var a = new Accessory
        {
            Type = type, PieceId = piece.Id, X = x, Y = y, X2 = x2, Y2 = y2, Count = Math.Max(1, count), Size = size,
            Color = Export.ColorUtil.Normalize(color), Finish = finish, Name = name ?? type, Text = text ?? "",
        };
        p.Accessories.Add(a);
        return a;
    }

    public static EmbroideryStroke AddEmbroideryStroke(Project p, string pieceIdOrName, IReadOnlyList<double> points, string color,
        string stitch = "satin", double widthMm = 2, bool closed = false, string? embroideryName = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (points.Count < 4 || points.Count % 2 != 0) throw new EditException("Embroidery stroke needs pairs of coordinates (at least 2 points)");
        if (!Export.ColorUtil.IsValid(color)) throw new EditException($"Invalid colour '{color}'");
        var name = embroideryName ?? "Embroidery";
        var emb = p.Embroideries.FirstOrDefault(e => e.PieceId == piece.Id && e.Name == name);
        if (emb == null)
        {
            emb = new Embroidery { Name = name, PieceId = piece.Id };
            p.Embroideries.Add(emb);
        }
        var stroke = new EmbroideryStroke { Points = [.. points], Color = Export.ColorUtil.Normalize(color), Stitch = stitch, Width = widthMm, Closed = closed };
        emb.Strokes.Add(stroke);
        return stroke;
    }

    public static InstructionStep AddInstruction(Project p, string title, string body, IEnumerable<string>? pieces = null, IEnumerable<string>? seams = null, int? index = null)
    {
        var step = new InstructionStep { Title = title, Body = body };
        if (pieces != null)
            foreach (var x in pieces) step.Pieces.Add(GetPiece(p, x).Id);
        if (seams != null)
            foreach (var s in seams)
            {
                if (p.Seams.All(z => z.Id != s)) throw new EditException($"No seam '{s}'");
                step.Seams.Add(s);
            }
        if (index is { } i && i >= 0 && i <= p.Instructions.Count) p.Instructions.Insert(i, step);
        else p.Instructions.Add(step);
        return step;
    }

    private static class Serialization
    {
        public static T CloneObject<T>(T obj) where T : class => IO.ProjectSerializer.CloneObject(obj);
    }
}
