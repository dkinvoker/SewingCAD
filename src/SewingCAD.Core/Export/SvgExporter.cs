using System.Globalization;
using System.Security;
using System.Text;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>Writes a <see cref="Drawing"/> as a 1:1 SVG (units: cm).</summary>
public static class SvgExporter
{
    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static string ToSvg(Drawing drawing, double margin = 1)
    {
        var b = drawing.Bounds.Width == 0 ? drawing.ComputeBounds() : drawing.Bounds;
        b = b.Inflate(margin);
        var k = drawing.PaperScale > 0 ? 1 / drawing.PaperScale : 1; // printed mm → drawing units
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(b.Width / k)}cm\" height=\"{F(b.Height / k)}cm\" viewBox=\"{F(b.X)} {F(b.Y)} {F(b.Width)} {F(b.Height)}\">\n");
        sb.Append("<rect x=\"").Append(F(b.X)).Append("\" y=\"").Append(F(b.Y)).Append("\" width=\"").Append(F(b.Width))
            .Append("\" height=\"").Append(F(b.Height)).Append("\" fill=\"#FFFFFF\"/>\n");
        foreach (var item in drawing.Items)
        {
            switch (item)
            {
                case PolylinePrimitive p:
                {
                    sb.Append(p.Closed ? "<polygon" : "<polyline").Append(" points=\"");
                    foreach (var pt in p.Points) sb.Append(F(pt.X)).Append(',').Append(F(pt.Y)).Append(' ');
                    sb.Append("\" fill=\"").Append(p.Fill ?? "none").Append("\" stroke=\"").Append(p.Color)
                        .Append("\" stroke-width=\"").Append(F(p.WidthMm / 10 * k)).Append("\" stroke-linejoin=\"round\"");
                    if (p.DashMm is { Length: > 0 })
                        sb.Append(" stroke-dasharray=\"").Append(string.Join(' ', p.DashMm.Select(x => F(x / 10 * k)))).Append('"');
                    sb.Append("/>\n");
                    break;
                }
                case CirclePrimitive c:
                    sb.Append("<circle cx=\"").Append(F(c.Center.X)).Append("\" cy=\"").Append(F(c.Center.Y)).Append("\" r=\"")
                        .Append(F(c.Radius)).Append("\" fill=\"").Append(c.Fill ?? "none").Append("\" stroke=\"").Append(c.Color)
                        .Append("\" stroke-width=\"").Append(F(c.WidthMm / 10 * k)).Append("\"/>\n");
                    break;
                case TextPrimitive t:
                {
                    var anchor = t.Anchor switch { TextAnchor.Middle => "middle", TextAnchor.End => "end", _ => "start" };
                    sb.Append("<text x=\"").Append(F(t.At.X)).Append("\" y=\"").Append(F(t.At.Y)).Append("\" font-size=\"")
                        .Append(F(t.Size)).Append("\" font-family=\"Segoe UI, Helvetica, Arial, sans-serif\" fill=\"").Append(t.Color)
                        .Append("\" text-anchor=\"").Append(anchor).Append('"');
                    if (t.Rotation != 0)
                        sb.Append(" transform=\"rotate(").Append(F(t.Rotation)).Append(' ').Append(F(t.At.X)).Append(' ').Append(F(t.At.Y)).Append(")\"");
                    sb.Append('>').Append(SecurityElement.Escape(t.Text)).Append("</text>\n");
                    break;
                }
            }
        }
        sb.Append("</svg>\n");
        return sb.ToString();
    }

    public static void Save(Drawing drawing, string path) => File.WriteAllText(path, ToSvg(drawing));
}
