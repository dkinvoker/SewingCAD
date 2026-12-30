using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>
/// Makes a project read from JSON safe to use: files edited by hand or written by an agent may contain null where the model
/// promises a list, an object or a text. Nulls become the defaults, null items are dropped and ids that would point at two
/// things are refused.
/// </summary>
internal static class ProjectNormalizer
{
    public static void Normalize(Project p)
    {
        p.Name ??= "";
        p.Author ??= "";
        p.Category ??= "";
        p.Audience ??= "unisex";
        p.Kind ??= ProjectKinds.Garment;
        p.Summary ??= "";
        p.Description ??= "";
        p.ActiveProfile ??= "";
        p.ThreadColor ??= new Project().ThreadColor;
        p.Preview ??= new PreviewSettings();
        p.Preview.Mannequin ??= "male";
        p.Preview.Background ??= new PreviewSettings().Background;

        foreach (var m in Items(p.Measurements ??= []))
        {
            m.Name ??= "";
            m.Description ??= "";
        }
        foreach (var v in Items(p.Variables ??= []))
        {
            v.Name ??= "";
            v.Formula ??= "0";
            v.Description ??= "";
        }
        foreach (var profile in Items(p.Profiles ??= []))
        {
            profile.Name ??= "";
            profile.Values ??= [];
        }
        foreach (var piece in Items(p.Pieces ??= [])) Normalize(piece);
        foreach (var m in Items(p.Materials ??= []))
        {
            m.Id ??= NewId();
            m.Name ??= "";
            m.Fabric ??= FabricTypes.Cotton;
            m.Color ??= "#FFFFFF";
            m.Pattern ??= "none";
            m.Notes ??= "";
        }
        foreach (var a in Items(p.Accessories ??= []))
        {
            a.Id ??= NewId();
            a.Type ??= AccessoryTypes.Button;
            a.Name ??= "";
            a.PieceId ??= "";
            a.X ??= "0";
            a.Y ??= "0";
            a.Color ??= new Accessory().Color;
            a.Finish ??= "plastic";
            a.Text ??= "";
        }
        foreach (var e in Items(p.Embroideries ??= []))
        {
            e.Id ??= NewId();
            e.Name ??= "";
            e.PieceId ??= "";
            foreach (var s in Items(e.Strokes ??= []))
            {
                s.Stitch ??= "satin";
                s.Color ??= new EmbroideryStroke().Color;
                s.Points ??= [];
            }
        }
        foreach (var s in Items(p.Seams ??= []))
        {
            s.Id ??= NewId();
            s.Name ??= "";
            s.PieceA ??= "";
            s.PieceB ??= "";
            s.ThreadColor ??= "";
            foreach (var e in Items(s.MoreA ??= []).Concat(Items(s.MoreB ??= []))) e.Piece ??= "";
        }
        foreach (var step in Items(p.Instructions ??= [])) Normalize(step);
        foreach (var i in Items(p.Images ??= []))
        {
            i.Id ??= NewId();
            i.Name ??= "";
            i.MimeType ??= "image/jpeg";
            i.Data ??= "";
        }

        if (p.Underlay is { } u)
        {
            u.Scale = double.IsFinite(u.Scale) && u.Scale > 0 ? u.Scale : new Underlay().Scale;
            u.Opacity = Math.Clamp(u.Opacity, 0, 1);
            if (p.FindImage(u.ImageId) is not { Width: > 0, Height: > 0 }) p.Underlay = null;
        }

        // other parts of the project refer to these by id
        RequireUnique("pieces", p.Pieces.Select(x => x.Id));
        RequireUnique("materials", p.Materials.Select(x => x.Id));
        RequireUnique("seams", p.Seams.Select(x => x.Id));
        RequireUnique("images", p.Images.Select(x => x.Id));
        // nothing refers to these
        var seen = new HashSet<string>();
        foreach (var a in p.Accessories.Where(a => !seen.Add(a.Id))) a.Id = NewId();
        seen.Clear();
        foreach (var e in p.Embroideries.Where(e => !seen.Add(e.Id))) e.Id = NewId();
    }

    private static void Normalize(Piece piece)
    {
        piece.Id ??= NewId();
        piece.Name ??= "";
        piece.MaterialId ??= "";
        piece.SeamAllowance ??= "1";
        piece.Notes ??= "";
        foreach (var pt in Items(piece.Points ??= []))
        {
            pt.Name ??= "";
            pt.X ??= "0";
            pt.Y ??= "0";
        }
        foreach (var s in Items(piece.Outline ??= []).Concat(Items(piece.InternalLines ??= [])))
        {
            s.From ??= "";
            s.To ??= "";
            s.Label ??= "";
        }
        Items(piece.Notches ??= []);
        Items(piece.Grainline ??= []);
        piece.Placement ??= new Placement();
        piece.Placement.Region ??= "front";
    }

    private static void Normalize(InstructionStep step)
    {
        step.Title ??= "";
        step.Body ??= "";
        Items(step.Pieces ??= []);
        Items(step.Seams ??= []);
        step.Poses ??= [];
        foreach (var key in step.Poses.Where(x => x.Value is null).Select(x => x.Key).ToList()) step.Poses.Remove(key);
        foreach (var f in Items(step.Figures ??= []))
        {
            f.Kind ??= FigureKinds.Diagram;
            f.Caption ??= "";
            foreach (var fp in Items(f.Pieces ??= []))
            {
                fp.PieceId ??= "";
                fp.Side ??= "right";
            }
            foreach (var st in Items(f.Stitches ??= []))
            {
                st.PieceId ??= "";
                st.Style ??= StitchStyles.Seam;
            }
            foreach (var m in Items(f.Marks ??= []))
            {
                m.Type ??= "arrow";
                m.PieceId ??= "";
                m.Text ??= "";
            }
            if (f.Machine is not { } machine) continue;
            machine.Stitch ??= "straight";
            machine.Needle ??= "";
            machine.Foot ??= "";
            machine.Thread ??= "";
            machine.Notes ??= "";
        }
    }

    /// <summary>Drops null items and returns the list.</summary>
    private static List<T> Items<T>(List<T> list) where T : class
    {
        list.RemoveAll(x => x is null);
        return list;
    }

    private static void RequireUnique(string what, IEnumerable<string> ids)
    {
        if (ids.GroupBy(x => x).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidDataException(CoreText.F("Two {0} have the same id '{1}'", CoreText.T(what), twice.Key));
    }

    private static string NewId() => Piece.NewId();
}
