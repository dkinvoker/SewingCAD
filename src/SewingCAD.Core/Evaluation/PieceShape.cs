using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>
/// Reads a drawn piece the way a tailor does: where its centre line is, whether it is a half, and which corners are the neck,
/// the shoulder and the underarm. Only the shape counts, not the names of the points.
/// </summary>
public sealed class PieceShape
{
    private readonly EvaluatedPiece _piece;
    private readonly List<(string Name, Vec2 At)> _corners;

    private PieceShape(EvaluatedPiece piece, double chest)
    {
        _piece = piece;
        _corners = piece.Source.Outline.Select(s => (s.From, piece.Points[s.From])).ToList();
        (Left, Right) = (piece.SeamLine.Min(q => q.X), piece.SeamLine.Max(q => q.X));
        (Top, Bottom) = (piece.SeamLine.Min(q => q.Y), piece.SeamLine.Max(q => q.Y));
        var src = piece.Source;
        var declared = src.CutOnFold || src.MirroredPair || src.Outline.Any(s => s.IsFold);
        var fold = src.Outline.FindIndex(s => s.IsFold);
        // more than this is a whole front, not half of one
        if (fold < 0 && !src.MirroredPair && Width < 0.36 * chest) fold = CentreCandidate();
        CentreEdge = fold;
        IsHalf = declared || fold >= 0;
        Centre = fold >= 0 ? piece.Edges[fold].Points.Average(q => q.X)
            : !declared ? (Left + Right) / 2
            : Left < 0.5 && Right > -0.5 ? 0
            : Math.Abs(Left) < Math.Abs(Right) ? Left : Right;
        Side = Right - Centre >= Centre - Left ? 1 : -1;
        FindBodice();
    }

    /// <summary>How far an edge may lean (1.5 degrees) and still be meant as upright.</summary>
    private const double Lean = 0.027;

    /// <param name="chest">Chest of the body, to tell half of a front from a whole one.</param>
    public static PieceShape? Of(EvaluatedPiece piece, double chest = 92) =>
        piece.IsValid && !piece.IsOpen && piece.Edges.Count == piece.Source.Outline.Count && piece.Edges.Count >= 3 ? new PieceShape(piece, chest) : null;

    public double Left { get; }
    public double Right { get; }
    public double Top { get; }
    public double Bottom { get; }
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    /// <summary>x of the centre line: the fold, or the edge that could lie on it.</summary>
    public double Centre { get; }
    /// <summary>+1 when the side of the body is to the right of the centre line.</summary>
    public int Side { get; }
    /// <summary>Half of the part: on the fold, one of a pair, or drawn like one.</summary>
    public bool IsHalf { get; }
    /// <summary>The fold, or the straight upright edge that could be put on it (drawn by hand it may lean by 1.5 degrees); -1 without one.</summary>
    public int CentreEdge { get; }

    /// <summary>Corners of a bodice, null when the piece is not one.</summary>
    public string? Neck { get; private set; }
    public string? Shoulder { get; private set; }
    public string? Underarm { get; private set; }
    /// <summary>Where the neckline meets the centre line.</summary>
    public string? CentreTop { get; private set; }
    /// <summary>Edges by number.</summary>
    public IReadOnlyList<int> NeckEdges { get; private set; } = [];
    public int ShoulderEdge { get; private set; } = -1;
    public IReadOnlyList<int> SideEdges { get; private set; } = [];

    public bool IsBodice => Neck != null && Shoulder != null;

    public IReadOnlyList<(string Name, Vec2 At)> Corners => _corners;

    /// <summary>Distance from the centre line towards the side.</summary>
    public double Out(Vec2 at) => Side * (at.X - Centre);

    /// <summary>Width of the piece at a height.</summary>
    public double WidthAt(double y) => SpanAt(y) is var (a, b) ? b - a : 0;

    public (double Left, double Right)? SpanAt(double y)
    {
        double min = double.MaxValue, max = double.MinValue;
        var line = _piece.SeamLine;
        for (int i = 0, j = line.Count - 1; i < line.Count; j = i++)
        {
            if (line[i].Y > y == line[j].Y > y) continue;
            var x = line[i].X + (y - line[i].Y) / (line[j].Y - line[i].Y) * (line[j].X - line[i].X);
            (min, max) = (Math.Min(min, x), Math.Max(max, x));
        }
        return min <= max ? (min, max) : null;
    }

    /// <summary>
    /// The longest straight upright edge at the left or the right of the piece, of equal ones the one nearer to x = 0. One that leans a little
    /// is taken only when it is clearly longer than the upright ones: a side seam leans too.
    /// </summary>
    private int CentreCandidate()
    {
        var best = -1;
        var length = 0.0;
        for (var i = 0; i < _piece.Edges.Count; i++)
        {
            var line = _piece.Edges[i].Points;
            if (_piece.Edges[i].Source.Kind != SegmentKind.Line) continue;
            var (lean, own) = (Math.Abs(line[0].X - line[^1].X), _piece.Edges[i].Length);
            if (lean > Math.Max(0.05, Lean * own) || own < 0.4 * Height) continue;
            if (Math.Min(Math.Max(line[0].X, line[^1].X) - Left, Right - Math.Min(line[0].X, line[^1].X)) > lean + 0.05) continue;
            if (lean > 0.05) own *= 0.9;
            var longer = own - length;
            if (longer < -0.5 || best >= 0 && longer < 0.5 && Math.Abs(line[0].X) >= Math.Abs(_piece.Edges[best].Points[0].X)) continue;
            (best, length) = (i, own);
        }
        return best;
    }

    private void FindBodice()
    {
        if (!IsHalf || _corners.Count < 5) return;
        // half of what a hand-drawn centre edge leans
        var slack = 0.5 + (CentreEdge < 0 ? 0 : Math.Abs(_piece.Edges[CentreEdge].Points[0].X - _piece.Edges[CentreEdge].Points[^1].X) / 2);
        var n = _corners.Count;
        var out_ = _corners.Select(c => Out(c.At)).ToList();
        var neck = Enumerable.Range(0, n).Where(i => out_[i] > 2).DefaultIfEmpty(-1).MinBy(i => i < 0 ? 0 : _corners[i].At.Y);
        if (neck < 0 || _corners[neck].At.Y > Top + 1.5) return;
        var step = out_[(neck + 1) % n] > out_[(neck + n - 1) % n] ? 1 : -1;
        int At(int from, int k) => ((from + k * step) % n + n) % n;
        // the edge between a corner and the next one that way
        int Edge(int corner) => step > 0 ? corner : (corner + n - 1) % n;

        var shoulder = At(neck, 1);
        // a shoulder runs out more than down: from the waist of a skirt to its hip it is the other way round
        var (run, drop) = (out_[shoulder] - out_[neck], _corners[shoulder].At.Y - _corners[neck].At.Y);
        if (run < 1 || drop is < -1 or > 12 || drop > 1.2 * run) return;
        var neckEdges = new List<int>();
        var centre = -1;
        for (var k = 0; k < 4 && centre < 0; k++)
        {
            neckEdges.Add(Edge(At(neck, -k - 1)));
            if (Math.Abs(out_[At(neck, -k - 1)]) < slack) centre = At(neck, -k - 1);
        }
        if (centre < 0 || _corners[centre].At.Y > Top + 0.5 * Height) return;
        // below the neckline the piece goes on along the centre line; the crotch of trousers does not
        var front = centre;
        if (_corners[At(front, -1)].At.Y < _corners[front].At.Y + 3 && Math.Abs(out_[At(front, -1)]) < 6) front = At(front, -1); // a button stand
        var down = _corners[At(front, -1)].At - _corners[front].At;
        if (down.Y < 3 || Math.Abs(down.X) > slack + Lean * down.Y) return;

        var widest = Enumerable.Range(0, n).Where(i => _corners[i].At.Y < Top + 0.75 * Height).Max(i => out_[i]);
        var underarm = Enumerable.Range(2, n - 2).Select(k => At(neck, k)).TakeWhile(i => i != centre)
            .Where(i => out_[i] >= 0.93 * widest && _corners[i].At.Y >= _corners[shoulder].At.Y + 5).Select(i => (int?)i).FirstOrDefault();
        // without an armhole the first wide corner is the hem: a panel that hangs from the waist
        if (underarm is not { } under || _corners[under].At.Y > Bottom - 3) return;
        (Neck, Shoulder, CentreTop) = (_corners[neck].Name, _corners[shoulder].Name, _corners[centre].Name);
        (NeckEdges, ShoulderEdge) = (neckEdges, Edge(neck));
        Underarm = _corners[under].Name;
        SideEdges = Down(under, k => At(under, k), Edge);
    }

    /// <summary>Edges of the side of a skirt or trouser panel, from the outer end of the waist down to the hem.</summary>
    public IReadOnlyList<int> PanelSide()
    {
        var n = _corners.Count;
        // the waist runs to the outermost corner near the top
        var waist = Enumerable.Range(0, n).Where(i => _corners[i].At.Y < Top + Math.Min(6, 0.2 * Height)).MaxBy(i => Out(_corners[i].At));
        var next = _corners[(waist + 1) % n].At.Y > _corners[(waist + n - 1) % n].At.Y ? 1 : -1;
        return Down(waist, k => ((waist + k * next) % n + n) % n, corner => next > 0 ? corner : (corner + n - 1) % n);
    }

    private List<int> Down(int from, Func<int, int> corner, Func<int, int> edge)
    {
        var found = new List<int>();
        for (var k = 0; k < _corners.Count - 1; k++)
        {
            var d = _corners[corner(k + 1)].At - _corners[corner(k)].At;
            if (d.Y <= 0 || Math.Abs(d.X) > d.Y) break;
            found.Add(edge(corner(k)));
        }
        return found;
    }
}
