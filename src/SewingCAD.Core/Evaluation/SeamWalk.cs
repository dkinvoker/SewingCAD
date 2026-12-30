using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

/// <summary>A notch on one side of a walked seam and its partner on the other one.</summary>
/// <param name="At">cm from the start of the walk, on its own side.</param>
/// <param name="Other">The notch it meets, null when there is none within 3 cm.</param>
/// <param name="Drift">How far (cm) the other notch lies beyond the place this one touches.</param>
public sealed record WalkNotch(string Name, double At, string? Other, double Drift)
{
    public bool Meets => Other != null && Math.Abs(Drift) <= 0.3;
}

/// <summary>
/// Two edges walked along each other the way a tailor does it with paper: they touch at one place, which moves from one end of the seam
/// to the other. Darts in an edge are closed. Lengths are cm from the start of the walk.
/// </summary>
public sealed class SeamWalk
{
    private readonly Chain _a, _b;

    private SeamWalk(Seam seam, Chain a, Chain b, double ease)
    {
        (Seam, _a, _b, Ease) = (seam, a, b, ease);
        NotchesA = Match(a, b, Partner);
        NotchesB = Match(b, a, at => Eased ? at * a.Length / b.Length : at);
    }

    public Seam Seam { get; }
    /// <summary>The piece that lies still and the one that is walked along it.</summary>
    public EvaluatedPiece A => _a.Piece;
    public EvaluatedPiece B => _b.Piece;
    public double LengthA => _a.Length;
    public double LengthB => _b.Length;
    /// <summary>Intended difference.</summary>
    public double Ease { get; }
    /// <summary>What is left over at the end: more than 0 when the first side is longer.</summary>
    public double Drift => LengthA - LengthB;
    public bool Fits => Math.Abs(Drift - Ease) <= Math.Max(0.5, 0.01 * Math.Max(LengthA, LengthB));
    /// <summary>The difference is meant, so it is spread evenly: the edges are walked in proportion.</summary>
    public bool Eased => Math.Abs(Ease) > 0.05;
    public IReadOnlyList<WalkNotch> NotchesA { get; }
    public IReadOnlyList<WalkNotch> NotchesB { get; }

    /// <summary>The place on the second side that touches a place of the first.</summary>
    public double Partner(double at) => Eased ? at * LengthB / LengthA : at;

    /// <summary>The place on the first side that touches a place of the second.</summary>
    public double OnFirst(double at) => Eased ? at * LengthA / LengthB : at;

    /// <summary>A place of the second side (cm from the start) in the coordinates of its piece.</summary>
    public Vec2 PlaceOnB(double at) => _b.At(at).At;

    /// <summary>The place of the first side nearest to a point of its piece.</summary>
    public double Nearest(Vec2 p) => _a.Nearest(p);

    /// <param name="fromOtherEnd">Start at the lower (or outer) end of the seam.</param>
    /// <param name="turned">The ends meet the other way round than they seem to.</param>
    /// <returns>The walk, or what is in its way.</returns>
    public static (SeamWalk? Walk, string? Problem) Of(EvaluatedProject ev, Seam seam, bool fromOtherEnd = false, bool turned = false)
    {
        if (seam.IsSelfSeam()) return (null, CoreText.T("This seam joins an edge to its own mirror image: it always matches"));
        var (a, b) = (Chain.Of(ev, seam.SideA().ToList()), Chain.Of(ev, seam.SideB().ToList()));
        if (a == null || b == null) return (null, CoreText.T("Only a seam between two pieces, with edges that follow each other, can be walked"));
        // start at the top, or at the centre line when the edge runs across
        var (first, last) = (a.At(0).At, a.At(a.Length).At);
        var across = Math.Abs(last.X - first.X) > Math.Abs(last.Y - first.Y);
        if ((across ? Math.Abs(first.X) > Math.Abs(last.X) : first.Y > last.Y) != fromOtherEnd) a = a.Reversed();
        if (EndsCross(ev, a, b) != turned) b = b.Reversed();
        var lengths = SeamCheck.Measure(ev, seam);
        var ease = lengths.Error != null ? 0 : lengths.Whole ? lengths.Ease / 2 : lengths.Ease;
        return (new SeamWalk(seam, a, b, ease), null);
    }

    /// <summary>Where the two edges touch, in the coordinates of the first piece, and the direction of the walk there.</summary>
    public (Vec2 At, Vec2 Along) TouchA(double at) => _a.At(at);
    public (Vec2 At, Vec2 Along) TouchB(double at) => _b.At(Partner(at));

    /// <summary>Carries places of the second piece on to the first, laid against its edge from outside where they touch.</summary>
    public Func<Vec2, Vec2> Carry(double at)
    {
        var (toA, toB) = (_a.At(at), _b.At(Partner(at)));
        // both insides on the same side of the seam: the second piece is turned over, as if it were opened out
        var mirror = _a.InsideIsLeft == _b.InsideIsLeft;
        var (ua, ub) = (toA.Along, toB.Along);
        return q =>
        {
            var d = q - toB.At;
            var (along, away) = (Vec2.Dot(d, ub), Vec2.Cross(ub, d));
            return toA.At + ua * along + ua.Perp * (mirror ? -away : away);
        };
    }

    /// <summary>The edge a place lies on: how far along the edge it is, counted from the end where the walk comes in, with its darts open.</summary>
    internal (Segment Edge, double Distance, bool FromEnd, double Length) Spot(bool first, double at) => first ? _a.Spot(at) : _b.Spot(Partner(at));

    private static List<WalkNotch> Match(Chain own, Chain other, Func<double, double> partner)
    {
        var theirs = other.Notches();
        return own.Notches().Select(n =>
        {
            var meets = partner(n.At);
            var best = theirs.Where(t => Math.Abs(t.At - meets) <= 3).OrderBy(t => Math.Abs(t.At - meets)).FirstOrDefault();
            return new WalkNotch(n.Name, n.At, best.Name, best.Name == null ? 0 : best.At - meets);
        }).ToList();
    }

    /// <summary>The start of one side belongs to the end of the other.</summary>
    private static bool EndsCross(EvaluatedProject ev, Chain a, Chain b)
    {
        // the edges next to an end are sewn to each other as well: that settles it
        bool Joined((string, int) x, (string, int) y) => ev.Source.Seams.Any(s =>
            s.SideA().Contains(x) && s.SideB().Contains(y) || s.SideA().Contains(y) && s.SideB().Contains(x));
        var (a0, a1, b0, b1) = (a.Neighbour(false), a.Neighbour(true), b.Neighbour(false), b.Neighbour(true));
        if (Joined(a0, b0) || Joined(a1, b1)) return false;
        if (Joined(a0, b1) || Joined(a1, b0)) return true;
        // up stays up and the centre stays at the centre; pieces are drawn on either side of the centre line
        Vec2 Way(Chain c)
        {
            var d = c.At(c.Length).At - c.At(0).At;
            return new Vec2(Math.Abs(c.At(c.Length).At.X) - Math.Abs(c.At(0).At.X), 2 * d.Y);
        }
        var (wa, wb) = (Way(a), Way(b));
        return Vec2.Distance(wa, wb) > Vec2.Distance(wa, wb * -1) + 1e-6;
    }

    /// <summary>One side of the seam: edges of a piece that follow each other, with their darts closed.</summary>
    private sealed class Chain
    {
        private readonly List<int> _edges;
        private readonly bool _forward;
        private readonly List<Vec2> _line = [];
        private readonly List<double> _along = [0];
        private readonly List<(double From, double To)> _darts = [];

        private Chain(EvaluatedPiece piece, List<int> edges, bool forward)
        {
            (Piece, _edges, _forward) = (piece, edges, forward);
            foreach (var e in forward ? edges : Enumerable.Reverse(edges))
            {
                var points = forward ? piece.Edges[e].Points : Enumerable.Reverse(piece.Edges[e].Points).ToList();
                foreach (var q in _line.Count == 0 ? points : points.Skip(1)) _line.Add(q);
            }
            for (var i = 1; i < _line.Count; i++) _along.Add(_along[^1] + Vec2.Distance(_line[i - 1], _line[i]));
            foreach (var d in Darts.Find(piece).Where(d => edges.Contains(d.Edge)))
            {
                var (x, y) = (Closest(piece.Points[d.LegA]).Along, Closest(piece.Points[d.LegB]).Along);
                _darts.Add((Math.Min(x, y), Math.Max(x, y)));
            }
            _darts.Sort();
        }

        public EvaluatedPiece Piece { get; }
        public double Length => _along[^1] - _darts.Sum(d => d.To - d.From);
        public bool InsideIsLeft => Polygon.SignedArea(Piece.SeamLine) < 0 == _forward;

        public static Chain? Of(EvaluatedProject ev, List<(string Piece, int Edge)> side)
        {
            if (side.Select(e => e.Piece).Distinct().Count() != 1 || ev.Piece(side[0].Piece) is not { IsValid: true } piece || piece.Edges.Count != piece.Source.Outline.Count) return null;
            var n = piece.Edges.Count;
            var edges = side.Select(e => e.Edge).Distinct().ToList();
            if (edges.Count >= n || edges.Any(e => e < 0 || e >= n)) return null;
            var firsts = edges.Where(e => !edges.Contains((e - 1 + n) % n)).ToList();
            return firsts.Count == 1 ? new Chain(piece, Enumerable.Range(0, edges.Count).Select(k => (firsts[0] + k) % n).ToList(), true) : null;
        }

        public Chain Reversed() => new(Piece, _edges, !_forward);

        /// <summary>The edge next to the start (or the end) of the side.</summary>
        public (string, int) Neighbour(bool end)
        {
            var n = Piece.Edges.Count;
            return (Piece.Source.Id, end == _forward ? (_edges[^1] + 1) % n : (_edges[0] + n - 1) % n);
        }

        public (Vec2 At, Vec2 Along) At(double at)
        {
            var d = Open(at);
            var i = 1;
            while (i < _line.Count - 1 && _along[i] < d) i++;
            var step = Math.Max(1e-9, _along[i] - _along[i - 1]);
            return (Vec2.Lerp(_line[i - 1], _line[i], Math.Clamp((d - _along[i - 1]) / step, 0, 1)), Direction(d));
        }

        /// <summary>Seen half a centimetre both ways, so that the piece does not jerk at every joint of the flattened curve.</summary>
        private Vec2 Direction(double d)
        {
            var (a, b) = (Raw(d - 0.5), Raw(d + 0.5));
            return (b - a).Normalized;

            Vec2 Raw(double x)
            {
                x = Math.Clamp(x, 0, _along[^1]);
                var i = 1;
                while (i < _line.Count - 1 && _along[i] < x) i++;
                return Vec2.Lerp(_line[i - 1], _line[i], (x - _along[i - 1]) / Math.Max(1e-9, _along[i] - _along[i - 1]));
            }
        }

        private double Open(double at)
        {
            var d = Math.Clamp(at, 0, Length);
            foreach (var (from, to) in _darts)
                if (d >= from) d += to - from;
            return d;
        }

        private double Closed(double along) => along - _darts.Sum(d => Math.Clamp(along - d.From, 0, d.To - d.From));

        public (Segment, double, bool, double) Spot(double at)
        {
            var d = Open(at);
            var order = _forward ? _edges : Enumerable.Reverse(_edges).ToList();
            foreach (var e in order)
            {
                var length = Piece.Edges[e].Length;
                if (d <= length || e == order[^1]) return (Piece.Edges[e].Source, d, !_forward, length);
                d -= length;
            }
            throw new InvalidOperationException();
        }

        public double Nearest(Vec2 p) => Closed(Closest(p).Along);

        private (double Along, double Away) Closest(Vec2 p)
        {
            var best = (Along: 0.0, Away: double.MaxValue);
            for (var i = 0; i + 1 < _line.Count; i++)
            {
                var ab = _line[i + 1] - _line[i];
                var l2 = Vec2.Dot(ab, ab);
                var t = l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - _line[i], ab) / l2, 0, 1);
                var away = Vec2.Distance(p, _line[i] + ab * t);
                if (away < best.Away) best = (_along[i] + t * Math.Sqrt(l2), away);
            }
            return best;
        }

        /// <summary>Notches whose nearest place on the outline is on this side of the seam, from the start on.</summary>
        public List<(string Name, double At)> Notches()
        {
            var found = new List<(string, double)>();
            foreach (var name in Piece.Source.Notches.Distinct())
            {
                if (!Piece.Points.TryGetValue(name, out var p)) continue;
                var (along, away) = Closest(p);
                var elsewhere = Enumerable.Range(0, Piece.Edges.Count).Where(e => !_edges.Contains(e)).Min(e => Away(Piece.Edges[e].Points, p));
                if (away <= elsewhere + 1e-6) found.Add((name, Closed(along)));
            }
            return found.OrderBy(n => n.Item2).ToList();
        }

        private static double Away(List<Vec2> line, Vec2 p) => Enumerable.Range(0, line.Count - 1).Min(i =>
        {
            var ab = line[i + 1] - line[i];
            var l2 = Vec2.Dot(ab, ab);
            return Vec2.Distance(p, line[i] + ab * (l2 < 1e-12 ? 0 : Math.Clamp(Vec2.Dot(p - line[i], ab) / l2, 0, 1)));
        });
    }
}
