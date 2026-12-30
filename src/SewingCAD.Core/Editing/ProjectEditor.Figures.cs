using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Editing;

public static partial class ProjectEditor
{
    /// <summary>Stores a JPEG or PNG picture in the project and returns it.</summary>
    public static ProjectImage AddImage(Project p, byte[] data, string name)
    {
        string mime;
        int w, h;
        if (ImageCodec.ProbeJpeg(data) is { } j)
        {
            mime = "image/jpeg";
            (w, h) = (j.Width, j.Height);
        }
        else if (ImageCodec.ProbePng(data) is { } png)
        {
            mime = "image/png";
            (w, h) = png;
        }
        else throw new EditException(CoreText.T("Only JPEG and PNG pictures are supported"));
        if (w <= 0 || h <= 0) throw new EditException(CoreText.T("The picture is damaged"));
        var img = new ProjectImage { Name = name, MimeType = mime, Width = w, Height = h, Data = Convert.ToBase64String(data) };
        while (p.FindImage(img.Id) != null) img.Id = Guid.NewGuid().ToString("N")[..8];
        p.Images.Add(img);
        return img;
    }

    /// <summary>Adds a figure to the step (index from 0) and returns it.</summary>
    public static StepFigure AddFigure(Project p, int stepIndex, StepFigure figure, int? position = null)
    {
        if (stepIndex < 0 || stepIndex >= p.Instructions.Count) throw new EditException(CoreText.F("No step {0}", stepIndex + 1));
        if (!FigureKinds.All.Contains(figure.Kind)) throw new EditException(CoreText.F("Unknown figure kind '{0}'", figure.Kind));
        if (figure.Kind == FigureKinds.Image && p.FindImage(figure.ImageId) == null) throw new EditException(CoreText.F("No image '{0}'", figure.ImageId ?? ""));
        var list = p.Instructions[stepIndex].Figures;
        list.Insert(Math.Clamp(position ?? list.Count, 0, list.Count), figure);
        return figure;
    }

    /// <summary>Removes pictures that neither a figure nor the underlay uses any more.</summary>
    public static int RemoveUnusedImages(Project p)
    {
        var used = p.Instructions.SelectMany(s => s.Figures).Select(f => f.ImageId).OfType<string>().ToHashSet();
        if (p.Underlay != null) used.Add(p.Underlay.ImageId);
        return p.Images.RemoveAll(i => !used.Contains(i.Id));
    }
}
