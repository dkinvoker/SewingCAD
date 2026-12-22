using System.Globalization;
using System.Text;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Export;

/// <summary>
/// DXF (R12 ASCII, millimetres, 1:1) for plotters, cutting machines and other CAD programs. One block per piece and
/// size, with the layer numbers used by the AAMA / ASTM D6673 pattern exchange: 1 cutting line, 4 notches, 7 grain line,
/// 8 internal lines, 14 stitching line, 15 texts. Pieces cut on the fold are written whole.
/// </summary>
public static class DxfExporter
{
    public const string CutLayer = "1", NotchLayer = "4", GrainLayer = "7", InternalLayer = "8", SeamLayer = "14", TextLayer = "15";
    private static readonly (string Name, int Color)[] Layers =
        [("0", 7), (CutLayer, 7), (NotchLayer, 1), (GrainLayer, 3), (InternalLayer, 5), (SeamLayer, 8), (TextLayer, 2)];

    /// <param name="sizes">Sizes to write side by side; a single entry with an empty name for the current measurements.</param>
    /// <param name="packWidth">Width (cm) into which the pieces are laid out in rows.</param>
    public static string ToDxf(IReadOnlyList<SizeVariant> sizes, double packWidth = 150)
    {
        var blocks = new List<(string Name, WholePiece Whole, SizeVariant Size)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var size in sizes)
            foreach (var piece in size.Project.Pieces.Where(p => p.CutLine.Count >= 3))
            {
                var name = BlockName(piece.Source.Name + (size.Name.Length > 0 ? "-" + size.Name : ""));
                var unique = name;
                for (var i = 2; !names.Add(unique); i++) unique = $"{name}_{i}";
                blocks.Add((unique, WholePiece.Of(piece), size));
            }

        var w = new Writer();
        w.Section("HEADER", () =>
        {
            w.Pair(9, "$ACADVER").Pair(1, "AC1009");
            w.Pair(9, "$INSUNITS").Pair(70, "4");
            w.Pair(9, "$MEASUREMENT").Pair(70, "1");
        });
        w.Section("TABLES", () =>
        {
            w.Pair(0, "TABLE").Pair(2, "LTYPE").Pair(70, "1");
            w.Pair(0, "LTYPE").Pair(2, "CONTINUOUS").Pair(70, "0").Pair(3, "Solid line").Pair(72, "65").Pair(73, "0").Pair(40, "0.0");
            w.Pair(0, "ENDTAB");
            w.Pair(0, "TABLE").Pair(2, "LAYER").Pair(70, Layers.Length.ToString(CultureInfo.InvariantCulture));
            foreach (var (name, color) in Layers)
                w.Pair(0, "LAYER").Pair(2, name).Pair(70, "0").Pair(62, color.ToString(CultureInfo.InvariantCulture)).Pair(6, "CONTINUOUS");
            w.Pair(0, "ENDTAB");
            w.Pair(0, "TABLE").Pair(2, "STYLE").Pair(70, "1");
            w.Pair(0, "STYLE").Pair(2, "STANDARD").Pair(70, "0").Pair(40, "0.0").Pair(41, "1.0").Pair(50, "0.0").Pair(71, "0").Pair(42, "2.5").Pair(3, "txt").Pair(4, "");
            w.Pair(0, "ENDTAB");
        });
        w.Section("BLOCKS", () =>
        {
            foreach (var (name, whole, size) in blocks)
            {
                w.Pair(0, "BLOCK").Pair(8, "0").Pair(2, name).Pair(70, "0").Point(10, new Vec2(0, 0)).Pair(3, name);
                WriteBlock(w, whole, size);
                w.Pair(0, "ENDBLK").Pair(8, "0");
            }
        });
        w.Section("ENTITIES", () =>
        {
            double x = 0, y = 0, row = 0;
            SizeVariant? last = null;
            foreach (var (name, whole, size) in blocks.GroupBy(b => b.Size).SelectMany(g => g.OrderByDescending(b => b.Whole.Bounds.Height)))
            {
                var b = whole.Bounds;
                if (x > 0 && (x + b.Width > packWidth || !ReferenceEquals(size, last)))
                {
                    x = 0;
                    y += row + 2;
                    row = 0;
                }
                last = size;
                w.Pair(0, "INSERT").Pair(8, "0").Pair(2, name).Point(10, new Vec2(x - b.X, y - b.Y));
                x += b.Width + 2;
                row = Math.Max(row, b.Height);
            }
        });
        w.Pair(0, "EOF");
        return w.ToString();
    }

    public static string ToDxf(EvaluatedProject project) => ToDxf([new SizeVariant("", project)]);

    public static void Save(IReadOnlyList<SizeVariant> sizes, string path) => File.WriteAllText(path, ToDxf(sizes), Encoding.ASCII);

    private static void WriteBlock(Writer w, WholePiece whole, SizeVariant size)
    {
        foreach (var o in whole.Cut) w.Polyline(CutLayer, o, true);
        foreach (var o in whole.Seam) w.Polyline(SeamLayer, o, true);
        foreach (var l in whole.InternalLines) w.Polyline(InternalLayer, l, false);
        foreach (var (a, b) in whole.Notches) w.Line(NotchLayer, a, b);
        if (whole.Grainline is { } g) w.Line(GrainLayer, g.From, g.To);

        var src = whole.Piece.Source;
        var project = size.Project.Source;
        var lines = new List<string> { "Piece Name: " + src.Name };
        if (size.Name.Length > 0) lines.Add("Size: " + size.Name);
        lines.Add($"Quantity: {src.CutCount}" + (src.MirroredPair ? " (pair)" : ""));
        if (project.FindMaterial(src.MaterialId) is { } material) lines.Add("Material: " + material.Name);
        // the block of text fits into the piece, above and below its middle
        var longest = lines.Max(l => l.Length);
        var height = Math.Clamp(Math.Min(whole.Bounds.Width * 0.8 / longest, whole.Bounds.Height * 0.6 / (lines.Count * 1.6)), 0.2, 1.2);
        var at = whole.Bounds.Center + new Vec2(-longest * height * 0.45, (1 - lines.Count * 0.5) * height * 1.6);
        for (var i = 0; i < lines.Count; i++) w.Text(TextLayer, at + new Vec2(0, i * height * 1.6), height, lines[i]);
    }

    /// <summary>Plain letters only: many machines reject accents in names.</summary>
    internal static string Ascii(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Replace('ł', 'l').Replace('Ł', 'L').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c is >= ' ' and <= '~' ? c : c is '–' or '—' ? '-' : '_');
        }
        return sb.ToString();
    }

    private static string BlockName(string s)
    {
        var name = new string(Ascii(s).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        return name.Length == 0 ? "PIECE" : name;
    }

    private sealed class Writer
    {
        private readonly StringBuilder _sb = new();

        public Writer Pair(int code, string value)
        {
            _sb.Append(code.ToString(CultureInfo.InvariantCulture)).Append("\r\n").Append(value).Append("\r\n");
            return this;
        }

        private static string Mm(double cm) => (cm * 10).ToString("0.0###", CultureInfo.InvariantCulture);

        /// <summary>A point given in cm with y down.</summary>
        public Writer Point(int code, Vec2 p) => Pair(code, Mm(p.X)).Pair(code + 10, Mm(-p.Y)).Pair(code + 20, "0.0");

        public void Section(string name, Action body)
        {
            Pair(0, "SECTION").Pair(2, name);
            body();
            Pair(0, "ENDSEC");
        }

        public void Line(string layer, Vec2 a, Vec2 b) => Pair(0, "LINE").Pair(8, layer).Point(10, a).Point(11, b);

        public void Polyline(string layer, IReadOnlyList<Vec2> pts, bool closed)
        {
            Pair(0, "POLYLINE").Pair(8, layer).Pair(66, "1").Point(10, new Vec2(0, 0)).Pair(70, closed ? "1" : "0");
            for (var i = 0; i < pts.Count; i++)
            {
                var previous = i > 0 ? pts[i - 1] : closed ? pts[^1] : new Vec2(double.MaxValue, 0);
                if (Vec2.Distance(previous, pts[i]) < 1e-4) continue;
                Pair(0, "VERTEX").Pair(8, layer).Point(10, pts[i]);
            }
            Pair(0, "SEQEND").Pair(8, layer);
        }

        public void Text(string layer, Vec2 at, double height, string text) =>
            Pair(0, "TEXT").Pair(8, layer).Point(10, at).Pair(40, Mm(height)).Pair(1, Ascii(text));

        public override string ToString() => _sb.ToString();
    }
}
