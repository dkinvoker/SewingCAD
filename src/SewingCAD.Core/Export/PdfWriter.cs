using System.Globalization;
using System.Text;

namespace SewingCAD.Core.Export;

/// <summary>
/// A tiny dependency-free PDF 1.4 writer supporting vector paths and Helvetica text
/// (with Polish diacritics via a custom encoding). Coordinates are in points, y up.
/// </summary>
public sealed class PdfDocument
{
    private readonly List<PdfPage> _pages = [];
    public string Title { get; set; } = "";
    public IReadOnlyList<PdfPage> Pages => _pages;

    public PdfPage AddPage(double widthPt, double heightPt)
    {
        var page = new PdfPage(widthPt, heightPt);
        _pages.Add(page);
        return page;
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        Save(ms);
        return ms.ToArray();
    }

    public void Save(string path) => File.WriteAllBytes(path, ToBytes());

    public void Save(Stream stream)
    {
        var offsets = new List<long>();
        var latin1 = Encoding.Latin1;
        void Write(string s)
        {
            var b = latin1.GetBytes(s);
            stream.Write(b, 0, b.Length);
        }

        Write("%PDF-1.4\n%âãÏÓ\n");
        // object numbering: 1 catalog, 2 pages, 3 font, 4 info, then pairs (page, content)
        var n = _pages.Count;
        int PageObj(int i) => 5 + i * 2;
        int ContentObj(int i) => 6 + i * 2;

        void BeginObj(int id)
        {
            while (offsets.Count < id) offsets.Add(0);
            offsets[id - 1] = stream.Position;
            Write($"{id} 0 obj\n");
        }

        BeginObj(1);
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObj(2);
        Write("<< /Type /Pages /Kids [");
        for (var i = 0; i < n; i++) Write($"{PageObj(i)} 0 R ");
        Write($"] /Count {n} >>\nendobj\n");
        BeginObj(3);
        Write("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [128 ");
        Write(string.Join(' ', PdfText.ExtraGlyphNames.Select(g => "/" + g)));
        Write("] >> >>\nendobj\n");
        BeginObj(4);
        Write($"<< /Producer (SewingCAD) /Title {PdfText.Literal(Title)} >>\nendobj\n");

        // image XObjects are numbered after all pages
        var nextImageObj = 5 + n * 2;
        var imageIds = new List<int[]>();
        foreach (var p in _pages)
        {
            var ids = new int[p.Images.Count];
            for (var k = 0; k < ids.Length; k++) ids[k] = nextImageObj++;
            imageIds.Add(ids);
        }

        for (var i = 0; i < n; i++)
        {
            var p = _pages[i];
            BeginObj(PageObj(i));
            var xobjects = imageIds[i].Length == 0 ? ""
                : " /XObject << " + string.Join(' ', imageIds[i].Select((id, k) => $"/Im{k} {id} 0 R")) + " >>";
            Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PdfPage.F(p.Width)} {PdfPage.F(p.Height)}] " +
                  $"/Resources << /Font << /F1 3 0 R >>{xobjects} >> /Contents {ContentObj(i)} 0 R >>\nendobj\n");
            var content = latin1.GetBytes(p.Content);
            BeginObj(ContentObj(i));
            Write($"<< /Length {content.Length} >>\nstream\n");
            stream.Write(content, 0, content.Length);
            Write("\nendstream\nendobj\n");
        }

        for (var i = 0; i < n; i++)
            for (var k = 0; k < _pages[i].Images.Count; k++)
            {
                var img = _pages[i].Images[k];
                var data = img.Jpeg ?? Deflate(img.Rgb);
                var filter = img.Jpeg != null ? "/DCTDecode" : "/FlateDecode";
                var space = img.Jpeg != null && img.JpegComponents == 1 ? "/DeviceGray" : img.Jpeg != null && img.JpegComponents == 4 ? "/DeviceCMYK" : "/DeviceRGB";
                BeginObj(imageIds[i][k]);
                Write($"<< /Type /XObject /Subtype /Image /Width {img.Width} /Height {img.Height} /ColorSpace {space} " +
                      $"/BitsPerComponent 8 /Filter {filter} /Length {data.Length} >>\nstream\n");
                stream.Write(data, 0, data.Length);
                Write("\nendstream\nendobj\n");
            }

        var xref = stream.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Write($"{o:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 4 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    private static byte[] Deflate(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            z.Write(raw, 0, raw.Length);
        return ms.ToArray();
    }
}

/// <summary>An RGB raster embedded in a PDF page.</summary>
public sealed record PdfImage(int Width, int Height, byte[] Rgb)
{
    /// <summary>When set, the image is embedded as JPEG (DCTDecode) instead of <see cref="Rgb"/>.</summary>
    public byte[]? Jpeg { get; init; }
    public int JpegComponents { get; init; } = 3;

    /// <summary>Picture stored in a project (JPEG embedded as is, PNG decoded).</summary>
    public static PdfImage? FromProjectImage(Model.ProjectImage image)
    {
        byte[] data;
        try { data = Convert.FromBase64String(image.Data); }
        catch (FormatException) { return null; }
        if (Rendering.ImageCodec.ProbeJpeg(data) is { } j)
            return new PdfImage(j.Width, j.Height, []) { Jpeg = data, JpegComponents = j.Components };
        if (Rendering.ImageCodec.DecodePng(data) is { } png) return new PdfImage(png.Width, png.Height, png.Rgb);
        return null;
    }

    public static PdfImage FromRaster(Rendering.RasterImage image)
    {
        var rgb = new byte[image.Width * image.Height * 3];
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            var p = image.Pixels[i];
            rgb[i * 3] = (byte)(p >> 16);
            rgb[i * 3 + 1] = (byte)(p >> 8);
            rgb[i * 3 + 2] = (byte)p;
        }
        return new PdfImage(image.Width, image.Height, rgb);
    }
}

public sealed class PdfPage(double width, double height)
{
    private readonly StringBuilder _sb = new();
    internal List<PdfImage> Images { get; } = [];

    /// <summary>Draws an image with its lower-left corner at (x, y) scaled to w × h points.</summary>
    public PdfPage Image(PdfImage image, double x, double y, double w, double h)
    {
        Images.Add(image);
        return Raw($"q {F(w)} 0 0 {F(h)} {F(x)} {F(y)} cm /Im{Images.Count - 1} Do Q");
    }
    public double Width { get; } = width;
    public double Height { get; } = height;
    internal string Content => _sb.ToString();

    internal static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public PdfPage Raw(string op)
    {
        _sb.Append(op).Append('\n');
        return this;
    }

    public PdfPage Save() => Raw("q");
    public PdfPage Restore() => Raw("Q");

    public PdfPage StrokeColor(string hex)
    {
        var (r, g, b) = ColorUtil.Parse(hex);
        return Raw($"{F(r)} {F(g)} {F(b)} RG");
    }

    public PdfPage FillColor(string hex)
    {
        var (r, g, b) = ColorUtil.Parse(hex);
        return Raw($"{F(r)} {F(g)} {F(b)} rg");
    }

    public PdfPage LineWidth(double pt) => Raw($"{F(pt)} w");

    public PdfPage Dash(double[]? patternPt) =>
        Raw(patternPt is { Length: > 0 } ? $"[{string.Join(' ', patternPt.Select(F))}] 0 d" : "[] 0 d");

    public PdfPage MoveTo(double x, double y) => Raw($"{F(x)} {F(y)} m");
    public PdfPage LineTo(double x, double y) => Raw($"{F(x)} {F(y)} l");
    public PdfPage CurveTo(double x1, double y1, double x2, double y2, double x3, double y3) =>
        Raw($"{F(x1)} {F(y1)} {F(x2)} {F(y2)} {F(x3)} {F(y3)} c");
    public PdfPage ClosePath() => Raw("h");
    public PdfPage Stroke() => Raw("S");
    public PdfPage Fill() => Raw("f");
    public PdfPage FillStroke() => Raw("B");
    public PdfPage Rect(double x, double y, double w, double h) => Raw($"{F(x)} {F(y)} {F(w)} {F(h)} re");
    public PdfPage Clip() => Raw("W n");

    public PdfPage Circle(double cx, double cy, double r)
    {
        const double k = 0.5523;
        MoveTo(cx + r, cy);
        CurveTo(cx + r, cy + r * k, cx + r * k, cy + r, cx, cy + r);
        CurveTo(cx - r * k, cy + r, cx - r, cy + r * k, cx - r, cy);
        CurveTo(cx - r, cy - r * k, cx - r * k, cy - r, cx, cy - r);
        CurveTo(cx + r * k, cy - r, cx + r, cy - r * k, cx + r, cy);
        return ClosePath();
    }

    /// <summary>Draws text with the baseline starting at (x, y). Anchor shifts horizontally by measured width.</summary>
    public PdfPage Text(double x, double y, double sizePt, string text, string color = "#000000", TextAnchor anchor = TextAnchor.Start, double rotationDeg = 0)
    {
        var w = PdfText.MeasureWidth(text, sizePt);
        var dx = anchor switch { TextAnchor.Middle => -w / 2, TextAnchor.End => -w, _ => 0 };
        var rad = rotationDeg * Math.PI / 180;
        var cos = Math.Cos(rad);
        var sin = Math.Sin(rad);
        FillColor(color);
        return Raw($"BT /F1 {F(sizePt)} Tf {F(cos)} {F(sin)} {F(-sin)} {F(cos)} {F(x + dx * cos)} {F(y + dx * sin)} Tm {PdfText.Literal(text)} Tj ET");
    }
}

internal static class PdfText
{
    // Glyphs placed at codes 128.. via /Differences
    internal static readonly string[] ExtraGlyphNames =
    [
        "aogonek", "Aogonek", "cacute", "Cacute", "eogonek", "Eogonek", "lslash", "Lslash",
        "nacute", "Nacute", "sacute", "Sacute", "zacute", "Zacute", "zdotaccent", "Zdotaccent", "bullet", "endash", "emdash",
        "quotedblbase", "quotedblright", "quotedblleft", "quotesinglbase", "quoteright", "quoteleft", "ellipsis", "minus",
    ];

    private static readonly char[] ExtraChars =
        ['ą', 'Ą', 'ć', 'Ć', 'ę', 'Ę', 'ł', 'Ł', 'ń', 'Ń', 'ś', 'Ś', 'ź', 'Ź', 'ż', 'Ż', '•', '–', '—',
         '„', '”', '“', '‚', '’', '‘', '…', '−'];

    /// <summary>Helvetica widths of the characters beyond ASCII that differ from the 556 of most letters.</summary>
    private static readonly Dictionary<char, int> OtherWidths = new()
    {
        ['Ą'] = 667, ['Ć'] = 722, ['Ę'] = 667, ['Ń'] = 722, ['Ś'] = 667, ['Ź'] = 611, ['Ż'] = 611, ['Ó'] = 778,
        ['ć'] = 500, ['ś'] = 500, ['ź'] = 500, ['ż'] = 500, ['ł'] = 222,
        ['•'] = 350, ['—'] = 1000, ['„'] = 333, ['”'] = 333, ['“'] = 333, ['‚'] = 222, ['’'] = 222, ['‘'] = 222, ['…'] = 1000,
        ['−'] = 584, ['×'] = 584, ['±'] = 584, ['°'] = 400, ['²'] = 333, ['³'] = 333, ['·'] = 278, ['½'] = 834, ['¼'] = 834, ['¾'] = 834,
        ['\u00A0'] = 278,
    };

    private static readonly int[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // 32-47
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 48-63
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // 64-79
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // 80-95
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // 96-111
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, // 112-126
    ];

    public static byte Encode(char c)
    {
        var idx = Array.IndexOf(ExtraChars, c);
        if (idx >= 0) return (byte)(128 + idx);
        if (c is >= ' ' and <= '~') return (byte)c;
        // Latin-1 range characters present in WinAnsi (ó, Ó, ü, ä, é, ...)
        if (c is >= ' ' and <= 'ÿ') return (byte)c;
        return (byte)'?';
    }

    public static double MeasureWidth(string text, double size)
    {
        double w = 0;
        foreach (var c in text)
        {
            var b = Encode(c);
            w += b is >= 32 and <= 126 ? HelveticaWidths[b - 32] : OtherWidths.GetValueOrDefault(c, 556);
        }
        return w * size / 1000;
    }

    public static string Literal(string text)
    {
        var sb = new StringBuilder("(");
        foreach (var c in text)
        {
            var b = Encode(c);
            switch (b)
            {
                case (byte)'(': sb.Append("\\("); break;
                case (byte)')': sb.Append("\\)"); break;
                case (byte)'\\': sb.Append("\\\\"); break;
                default:
                    if (b >= 128) sb.Append('\\').Append(Convert.ToString(b, 8));
                    else sb.Append((char)b);
                    break;
            }
        }
        return sb.Append(')').ToString();
    }
}
