using System.ComponentModel;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Mcp;

/// <summary>Earlier saved states of the project, and the photo under the drawing.</summary>
public sealed partial class SewingTools
{
    [McpServerTool(Name = "list_versions", ReadOnly = true)]
    [Description("Earlier saved states of the current project file (the last 20 saves made in SewingCAD, and the state before your session changed the file), the newest first. index 0 is the newest.")]
    public string ListVersions() =>
        Ok(Versions().Select((v, i) => new { index = i, savedAt = v.SavedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") }).ToList());

    [McpServerTool(Name = "restore_version")]
    [Description("Brings back an earlier state from list_versions as an ordinary edit: undo returns to the present one. Ask the user first when they made the later changes.")]
    public string RestoreVersion([Description("index from list_versions")] int index)
    {
        var versions = Versions();
        if (index < 0 || index >= versions.Count) throw new EditException(versions.Count == 0 ? "There are no earlier versions of this file yet." : $"index must be 0 to {versions.Count - 1}");
        Project earlier;
        try
        {
            earlier = session.History!.Load(versions[index]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new EditException($"Version {index} is damaged and cannot be read ({ex.Message}). Nothing was changed: choose another index.");
        }
        session.Replace(earlier);
        return Evaluate();
    }

    private IReadOnlyList<SavedVersion> Versions()
    {
        session.Require();
        return session.Path == null || session.History == null ? [] : session.History.List(session.Path, session.ProjectId);
    }

    [McpServerTool(Name = "set_underlay")]
    [Description("Puts a photo or scan of an existing pattern under the drawing in the app, for the user to trace; it is never printed. With path a new picture, without it the present one is changed. x, y = its middle on the canvas (cm). Scale: pointA and pointB [x, y] in pixels of the picture and their real distance in cm. level=true also turns the picture so that this line is level or upright.")]
    public string SetUnderlay([Description("Absolute path of a .jpg or .png file")] string? path = null, double? x = null, double? y = null,
        List<double>? pointA = null, List<double>? pointB = null, double? distance = null, bool level = false,
        [Description("degrees, clockwise")] double? rotation = null, [Description("0 to 1")] double? opacity = null, bool? locked = null, bool? hidden = null) =>
        Mutate(p =>
        {
            if (path != null) ProjectEditor.SetUnderlay(p, File.ReadAllBytes(path), Path.GetFileName(path), new Vec2(x ?? 40, y ?? 40));
            var u = p.Underlay ?? throw new EditException("There is no photo under the drawing yet: pass path");
            // unlocking comes first, locking last
            if (locked == false) u.Locked = false;
            if (rotation is { } turn) ProjectEditor.TurnUnderlay(p, turn);
            if (pointA != null || pointB != null)
            {
                if (pointA is not { Count: 2 } || pointB is not { Count: 2 } || distance == null && !level) throw new EditException("pointA and pointB are [x, y] in pixels and need distance (cm), level=true or both");
                var (a, b) = (new Vec2(pointA[0], pointA[1]), new Vec2(pointB[0], pointB[1]));
                if (distance is { } cm) ProjectEditor.ScaleUnderlay(p, a, b, cm);
                if (level) ProjectEditor.StraightenUnderlay(p, a, b);
            }
            if (x != null || y != null) ProjectEditor.MoveUnderlay(p, (x ?? u.X) - u.X, (y ?? u.Y) - u.Y);
            if (opacity is { } o) u.Opacity = InRange(o, "opacity", 0, 1);
            if (hidden is { } h) u.Hidden = h;
            if (locked == true) u.Locked = true;
        }, UnderlayInfo);

    [McpServerTool(Name = "remove_underlay")]
    [Description("Removes the photo under the drawing.")]
    public string RemoveUnderlay() => Mutate(ProjectEditor.RemoveUnderlay);

    private static object? UnderlayInfo(Project p) => p.Underlay is { } u && p.FindImage(u.ImageId) is { } image
        ? new { image.Name, pixels = $"{image.Width} x {image.Height}", size = $"{N(image.Width * u.Scale)} x {N(image.Height * u.Scale)} cm", x = N(u.X), y = N(u.Y), rotation = N(u.Rotation), u.Opacity, u.Locked, u.Hidden }
        : null;
}
