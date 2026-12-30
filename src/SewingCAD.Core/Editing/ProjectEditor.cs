using SewingCAD.Core.Localization;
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
    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{Nd}_]*$")]
    private static partial Regex IdentifierRegex();

    public static bool IsValidName(string name) => IdentifierRegex().IsMatch(name ?? "");

    private static void RequireName(string name, string what)
    {
        if (!IsValidName(name))
            throw new EditException(CoreText.F("Invalid {0} name '{1}'. Use letters, digits and '_' (must not start with a digit).", CoreText.T(what), name));
    }

    private static void RequireFormula(string formula, string what)
    {
        if (!Expression.TryParse(formula, out _, out var error))
            throw new EditException(CoreText.F("Invalid formula for {0}: {1}", CoreText.T(what), error));
    }

    private static void RequirePossible(string measurement, double value)
    {
        if (!MeasurementRange.IsPossible(value)) throw new EditException(MeasurementRange.Problem(null, measurement, value)!);
    }

    private static bool NameTaken(Project p, string name) =>
        p.Measurements.Any(m => m.Name == name) || p.Variables.Any(v => v.Name == name);

    // ---------------- measurements & variables ----------------

    public static Measurement SetMeasurement(Project p, string name, double value, string? description = null)
    {
        RequireName(name, "measurement");
        RequirePossible(name, value);
        var m = p.Measurements.FirstOrDefault(x => x.Name == name);
        if (m == null)
        {
            if (p.Variables.Any(v => v.Name == name)) throw new EditException(CoreText.F("'{0}' is already a variable", name));
            m = new Measurement { Name = name };
            p.Measurements.Add(m);
        }
        m.Value = value;
        if (description != null) m.Description = description;
        return m;
    }

    public static void RemoveMeasurement(Project p, string name)
    {
        if (p.Measurements.RemoveAll(m => m.Name == name) == 0) throw new EditException(CoreText.F("No measurement '{0}'", name));
        foreach (var profile in p.Profiles) profile.Values.Remove(name);
    }

    public static Variable SetVariable(Project p, string name, string formula, string? description = null)
    {
        RequireName(name, "variable");
        RequireFormula(formula, name);
        var v = p.Variables.FirstOrDefault(x => x.Name == name);
        if (v == null)
        {
            if (p.Measurements.Any(m => m.Name == name)) throw new EditException(CoreText.F("'{0}' is already a measurement", name));
            v = new Variable { Name = name };
            p.Variables.Add(v);
        }
        v.Formula = formula;
        if (description != null) v.Description = description;
        return v;
    }

    public static void RemoveVariable(Project p, string name)
    {
        if (p.Variables.RemoveAll(v => v.Name == name) == 0) throw new EditException(CoreText.F("No variable '{0}'", name));
    }

    public static MeasurementProfile SetProfile(Project p, string name, IReadOnlyDictionary<string, double> values, bool activate = false)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new EditException(CoreText.T("Profile name is required"));
        foreach (var kv in values)
        {
            if (p.Measurements.All(m => m.Name != kv.Key))
                throw new EditException(CoreText.F("Unknown measurement '{0}'", kv.Key));
            RequirePossible(kv.Key, kv.Value);
        }
        var profile = p.FindProfile(name);
        if (profile == null)
        {
            profile = new MeasurementProfile { Name = name };
            p.Profiles.Add(profile);
        }
        foreach (var kv in values) profile.Values[kv.Key] = kv.Value;
        if (activate) p.ActiveProfile = name;
        return profile;
    }

    public static void SetActiveProfile(Project p, string? name)
    {
        if (!string.IsNullOrEmpty(name) && p.FindProfile(name) == null) throw new EditException(CoreText.F("No profile '{0}'", name));
        p.ActiveProfile = name ?? "";
    }

    // ---------------- pieces ----------------

    public static Piece GetPiece(Project p, string idOrName) =>
        p.FindPiece(idOrName) ?? p.Pieces.FirstOrDefault(x => x.Name == idOrName)
        ?? throw new EditException(CoreText.F("No piece '{0}'", idOrName));

    public static Piece AddPiece(Project p, string name, string? materialId = null, string? id = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new EditException(CoreText.T("Piece name is required"));
        var piece = new Piece { Name = name };
        if (!string.IsNullOrEmpty(id))
        {
            RequireName(id, "piece id");
            if (p.FindPiece(id) != null) throw new EditException(CoreText.F("Piece id '{0}' already exists", id));
            piece.Id = id;
        }
        if (!string.IsNullOrEmpty(materialId))
        {
            if (p.FindMaterial(materialId) == null) throw new EditException(CoreText.F("No material '{0}'", materialId));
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

    /// <summary>
    /// Removes a piece with its seams, notions and embroidery and its line in the list for cutting. The interfacing an assistant drafted
    /// from it goes too, and with a waistband also its instruction step and the variables made for it.
    /// </summary>
    public static void RemovePiece(Project p, string idOrName)
    {
        var piece = GetPiece(p, idOrName);
        foreach (var interfacing in InterfacingOf(p, piece).Where(x => x.Placement is { Region: "flat", Hidden: true }).ToList()) RemovePiece(p, interfacing.Id);
        InstructionDraft.RemoveFromCutting(p, piece);
        p.Pieces.Remove(piece);
        foreach (var s in p.Seams.Where(s => s.AllEdges().Any(e => e.Piece == piece.Id)).ToList())
            if (!s.SetEdges(s.SideA().Where(e => e.Piece != piece.Id).ToList(), s.SideB().Where(e => e.Piece != piece.Id).ToList()))
                RemoveSeam(p, s);
        p.Accessories.RemoveAll(a => a.PieceId == piece.Id);
        p.Embroideries.RemoveAll(e => e.PieceId == piece.Id);
        var isBand = piece.Placement.Region == "waistband";
        if (isBand) p.Instructions.RemoveAll(s => s.Role == StepRoles.Waistband && s.Pieces.Contains(piece.Id));
        foreach (var step in p.Instructions)
        {
            step.Pieces.Remove(piece.Id);
            step.Poses.Remove(piece.Id);
        }
        if (isBand) RemoveWaistbandVariables(p);
    }

    /// <summary>Copies a piece with its notions and embroidery and puts it beside the original.</summary>
    public static Piece DuplicatePiece(Project p, string idOrName, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) throw new EditException(CoreText.T("Piece name is required"));
        var copy = PastePiece(p, CopyPiece(p, idOrName));
        copy.Name = newName;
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
        if (piece.Points.RemoveAll(x => x.Name == name) == 0) throw new EditException(CoreText.F("No point '{0}' in {1}", name, piece.Name));
        bool Uses(Segment s) => s.From == name || s.To == name || s.Control1 == name || s.Control2 == name;
        EditOutline(p, piece, () =>
        {
            piece.Outline.RemoveAll(Uses);
            return null;
        });
        piece.InternalLines.RemoveAll(Uses);
        piece.Notches.Remove(name);
        if (piece.Grainline.Contains(name)) piece.Grainline.Clear();
    }

    /// <summary>Renames a point and rewrites every formula and segment that references it.</summary>
    public static void RenamePoint(Project p, string pieceIdOrName, string oldName, string newName)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireName(newName, "point");
        var pt = piece.FindPoint(oldName) ?? throw new EditException(CoreText.F("No point '{0}'", oldName));
        if (piece.FindPoint(newName) != null) throw new EditException(CoreText.F("Point '{0}' already exists", newName));
        pt.Name = newName;
        var id = $"(?:{Regex.Escape(piece.Id)}|{Regex.Escape(piece.Name.Replace(" ", ""))})";
        var remote = new Regex($@"(?<![\p{{L}}\p{{Nd}}_.])({id}\.){Regex.Escape(oldName)}\.(?=(?:[xXyY]|len)\b)");
        Renaming.RewriteFormulas(p, f => remote.Replace(f, m => m.Groups[1].Value + newName + "."));
        // inside the piece (and its notions) the piece name is left out
        var local = new Regex($@"(?<![\p{{L}}\p{{Nd}}_.]){Regex.Escape(oldName)}\.(?=(?:[xXyY]|len)\b)");
        Renaming.RewritePieceFormulas(p, piece, f => local.Replace(f, newName + "."));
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
        string? control1 = null, string? control2 = null, bool isInternal = false, string? seamAllowance = null, bool fold = false, string? label = null, int? index = null)
    {
        var piece = GetPiece(p, pieceIdOrName);
        foreach (var n in new[] { from, to, control1, control2 }.Where(n => n != null))
            if (piece.FindPoint(n!) == null) throw new EditException(CoreText.F("No point '{0}' in {1}", n, piece.Name));
        if (kind == SegmentKind.Quadratic && control1 == null) throw new EditException(CoreText.T("Quadratic curve needs control1"));
        if (kind == SegmentKind.Cubic && (control1 == null || control2 == null)) throw new EditException(CoreText.T("Cubic curve needs control1 and control2"));
        if (seamAllowance != null) RequireFormula(seamAllowance, "seam allowance");
        var seg = new Segment
        {
            Kind = kind, From = from, To = to, Control1 = control1, Control2 = control2,
            SeamAllowance = seamAllowance, IsFold = fold, Label = label ?? "",
        };
        if (index is not { } at)
        {
            (isInternal ? piece.InternalLines : piece.Outline).Add(seg);
            return seg;
        }
        // between two edges of the outline, which then meet its ends; seams and drawings keep their edges
        if (isInternal) throw new EditException(CoreText.T("An index is only used for the outline"));
        if (at < 0 || at > piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", at));
        var writeLengths = RememberEdgeLengths(p, piece);
        EditOutline(p, piece, () =>
        {
            var n = piece.Outline.Count;
            if (n > 0)
            {
                piece.Outline[(at + n - 1) % n].To = from;
                piece.Outline[at % n].From = to;
            }
            piece.Outline.Insert(at, seg);
            return null;
        });
        writeLengths();
        return seg;
    }

    /// <summary>
    /// Replaces the outline with a closed loop through the given points. Edges between points that were neighbours before keep
    /// their curve, allowance and label; new ones are straight.
    /// </summary>
    public static void SetOutlineFromPoints(Project p, string pieceIdOrName, IReadOnlyList<string> pointNames)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (pointNames.Count < 3) throw new EditException(CoreText.T("An outline needs at least 3 points"));
        foreach (var n in pointNames)
            if (piece.FindPoint(n) == null) throw new EditException(CoreText.F("No point '{0}' in {1}", n, piece.Name));
        EditOutline(p, piece, () =>
        {
            var old = piece.Outline.ToList();
            piece.Outline.Clear();
            for (var i = 0; i < pointNames.Count; i++)
            {
                var (from, to) = (pointNames[i], pointNames[(i + 1) % pointNames.Count]);
                var kept = old.FirstOrDefault(s => !piece.Outline.Contains(s) && (s.From == from && s.To == to || s.From == to && s.To == from));
                if (kept != null && kept.From != from)
                {
                    (kept.From, kept.To) = (from, to);
                    if (kept.Kind == SegmentKind.Cubic) (kept.Control1, kept.Control2) = (kept.Control2, kept.Control1);
                }
                piece.Outline.Add(kept ?? new Segment { From = from, To = to });
            }
            // seams follow the edges that stay; one that no longer exists keeps its number when that edge is new
            return old.Select((s, i) => (s, New: piece.Outline.Contains(s) ? s : piece.Outline.ElementAtOrDefault(i) is { } n && !old.Contains(n) ? n : null))
                .ToDictionary(x => x.s, x => x.New == null ? Array.Empty<Segment>() : [x.New]);
        });
    }

    /// <summary>Turns an outline edge into a curve using existing control points.</summary>
    public static void SetEdgeCurve(Project p, string pieceIdOrName, int edgeIndex, SegmentKind kind, string? control1, string? control2)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        foreach (var n in new[] { control1, control2 }.Where(n => n != null))
            if (piece.FindPoint(n!) == null) throw new EditException(CoreText.F("No point '{0}'", n));
        var s = piece.Outline[edgeIndex];
        s.Kind = kind;
        s.Control1 = kind == SegmentKind.Line ? null : control1;
        s.Control2 = kind == SegmentKind.Cubic ? control2 : null;
    }

    // ---------------- materials ----------------

    public static Material AddMaterial(Project p, string name, string fabric, string color, double? gsm = null, string? id = null)
    {
        if (!FabricTypes.All.Contains(fabric)) throw new EditException(CoreText.F("Unknown fabric '{0}'. Known: {1}", fabric, string.Join(", ", FabricTypes.All)));
        if (!Export.ColorUtil.IsValid(color)) throw new EditException(CoreText.F("Invalid colour '{0}' (use #RRGGBB)", color));
        var m = new Material { Name = name, Fabric = fabric, Color = Export.ColorUtil.Normalize(color), Gsm = gsm };
        if (!string.IsNullOrEmpty(id))
        {
            if (p.FindMaterial(id) != null) throw new EditException(CoreText.F("Material id '{0}' already exists", id));
            m.Id = id;
        }
        p.Materials.Add(m);
        return m;
    }

    public static void AssignMaterial(Project p, string pieceIdOrName, string materialId)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (p.FindMaterial(materialId) == null) throw new EditException(CoreText.F("No material '{0}'", materialId));
        piece.MaterialId = materialId;
    }

    public static void RemoveMaterial(Project p, string materialId)
    {
        if (p.Materials.RemoveAll(m => m.Id == materialId) == 0) throw new EditException(CoreText.F("No material '{0}'", materialId));
        foreach (var piece in p.Pieces.Where(x => x.MaterialId == materialId))
            piece.MaterialId = p.Materials.FirstOrDefault()?.Id ?? "";
    }

    // ---------------- seams, accessories, embroidery, instructions ----------------

    public static Seam AddSeam(Project p, string pieceA, int edgeA, string pieceB, int edgeB, string? threadColor = null, int topstitchRows = 0, string? name = null)
    {
        var a = GetPiece(p, pieceA);
        var b = GetPiece(p, pieceB);
        RequireEdge(a, edgeA);
        RequireEdge(b, edgeB);
        if (threadColor != null && !Export.ColorUtil.IsValid(threadColor)) throw new EditException(CoreText.F("Invalid colour '{0}'", threadColor));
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
        if (!AccessoryTypes.All.Contains(type)) throw new EditException(CoreText.F("Unknown accessory type '{0}'. Known: {1}", type, string.Join(", ", AccessoryTypes.All)));
        var piece = GetPiece(p, pieceIdOrName);
        RequireFormula(x, "x");
        RequireFormula(y, "y");
        if (x2 != null) RequireFormula(x2, "x2");
        if (y2 != null) RequireFormula(y2, "y2");
        if (!Export.ColorUtil.IsValid(color)) throw new EditException(CoreText.F("Invalid colour '{0}'", color));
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
        if (points.Count < 4 || points.Count % 2 != 0) throw new EditException(CoreText.T("Embroidery stroke needs pairs of coordinates (at least 2 points)"));
        if (!Export.ColorUtil.IsValid(color)) throw new EditException(CoreText.F("Invalid colour '{0}'", color));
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
                if (p.Seams.All(z => z.Id != s)) throw new EditException(CoreText.F("No seam '{0}'", s));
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
