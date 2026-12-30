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

/// <summary>Where a place of a walk lies: the edge, how far along it (with its darts open, from the end where the walk comes in) and what the
/// walk passed before it: whole edges and the darts of this one.</summary>
internal sealed record WalkSpot(EvaluatedPiece Piece, Segment Edge, double Distance, bool FromEnd, double Length,
    IReadOnlyList<(EvaluatedPiece Piece, int Edge)> Before, IReadOnlyList<Dart> Passed);

/// <summary>
/// Two sides of a seam walked along each other the way a tailor does it with paper: they touch at one place, which moves from one end of the
/// seam to the other. The first side is one piece and lies still; the second may run over several pieces (the armhole of a front and a back),
/// also twice round a garment of which only half is drawn (a waistband). Darts are closed. Lengths are cm from the start of the walk.
/// </summary>
public sealed class SeamWalk
{
    private readonly Chain _a, _b;
    /// <summary>How far the first side reaches beyond the start of the second (the overlap of a waistband), and cm of the second per cm of the first.</summary>
    private readonly double _lead, _scale;

    private SeamWalk(Seam seam, Chain a, Chain b, double ease, double? lead)
    {
        (Seam, _a, _b, Ease) = (seam, a, b, ease);
        (_lead, _scale) = (lead ?? 0, lead == null && Eased ? b.Length / a.Length : 1);
        NotchesA = Match(a, b, Partner, HasOverlap);
        NotchesB = Match(b, a, OnFirst);
    }

    public Seam Seam { get; }
    /// <summary>The piece that lies still and the first one that is walked along it.</summary>
    public EvaluatedPiece A => _a.Parts[0].Piece;
    public EvaluatedPiece B => _b.Parts[0].Piece;
    /// <summary>The pieces of the second side in the order of the walk, each once.</summary>
    public IReadOnlyList<EvaluatedPiece> PiecesB => _b.Parts.Select(x => x.Piece).Distinct().ToList();
    public double LengthA => _a.Length;
    public double LengthB => _b.Length;
    /// <summary>Intended difference.</summary>
    public double Ease { get; }
    /// <summary>What is left over at the end: more than 0 when the first side is longer.</summary>
    public double Drift => LengthA - LengthB;
    public bool Fits => Math.Abs(Drift - Ease) <= Math.Max(0.5, 0.01 * Math.Max(LengthA, LengthB));
    /// <summary>The difference is meant.</summary>
    public bool Eased => Math.Abs(Ease) > 0.05;
    /// <summary>The difference is spread evenly: the edges are walked in proportion. An overlap is not.</summary>
    public bool Spread => _scale != 1;
    /// <summary>The first side is longer to lie over itself where the garment opens.</summary>
    public bool HasOverlap => Eased && !Spread;
    public IReadOnlyList<WalkNotch> NotchesA { get; }
    public IReadOnlyList<WalkNotch> NotchesB { get; }
    /// <summary>Places of the first side where one piece of the second ends and the next begins.</summary>
    public IReadOnlyList<double> Joints => _b.Joints.Select(j => OnFirst(j.At)).ToList();

    /// <summary>The place on the second side that touches a place of the first; an overlap lies beyond its ends.</summary>
    public double Partner(double at) => (at - _lead) * _scale;

    /// <summary>The place on the first side that touches a place of the second.</summary>
    public double OnFirst(double at) => at / _scale + _lead;

    /// <summary>The piece of the second side that touches a place of the first.</summary>
    public EvaluatedPiece TouchingB(double at) => _b.PartAt(Partner(at)).Part.Piece;

    /// <summary>A place of the second side lies on the part of it that touches a place of the first.</summary>
    public bool Touches(double placeOnB, double at) => _b.PartAt(Partner(at)) is var (part, start) && placeOnB >= start - 0.01 && placeOnB <= start + part.Length + 0.01;

    /// <summary>The edge of the first side, or of a piece of the second, belongs to the seam.</summary>
    public bool IsSewn(bool first, EvaluatedPiece piece, int edge) => (first ? _a : _b).Parts.Any(x => x.Piece == piece && x.Edges.Contains(edge));

    /// <summary>A place of the second side (cm from the start) in the coordinates of its piece.</summary>
    public Vec2 PlaceOnB(double at) => _b.At(at).At;

    /// <summary>The place of the first side nearest to a point of its piece.</summary>
    public double Nearest(Vec2 p) => _a.Parts[0].Nearest(p);

    /// <summary>The joint of the second side near a place of it, with the corner that lies there.</summary>
    internal (double At, string Corner)? JointNear(double placeOnB) => _b.Joints.Where(j => Math.Abs(j.At - placeOnB) < 0.3).Select(j => ((double, string)?)j).FirstOrDefault();

    /// <summary>The same place in the other half of the garment, when the second side goes all the way round.</summary>
    internal double? Twin(double placeOnB) => _b.Twin(placeOnB);

    /// <param name="fromOtherEnd">Start at the lower (or outer) end of the seam.</param>
    /// <param name="turned">The ends meet the other way round than they seem to; round a whole garment: the walk starts on its opposite side.</param>
    /// <returns>The walk, or what is in its way.</returns>
    public static (SeamWalk? Walk, string? Problem) Of(EvaluatedProject ev, Seam seam, bool fromOtherEnd = false, bool turned = false)
    {
        if (seam.IsSelfSeam()) return (null, CoreText.T("This seam joins an edge to its own mirror image: it always matches"));
        var (one, two) = (Chain.Of(ev, seam.SideA().ToList()), Chain.Of(ev, seam.SideB().ToList()));
        if (one == null || two == null) return (null, CoreText.T("The edges on one side of this seam do not follow each other: sew the pieces they belong to first"));
        var lengths = SeamCheck.Measure(ev, seam);
        // a band drawn whole and a garment drawn as a half: it goes round twice
        double Times(double measured, Chain side) => lengths.Error != null || side.Length < 0.01 ? 1 : measured / side.Length;
        var (timesA, timesB) = (Times(lengths.A, one), Times(lengths.B, two));
        // the side that lies still is one piece, and the whole one
        var swapped = one.Parts.Count > 1 && two.Parts.Count == 1 || one.Parts.Count == two.Parts.Count && Around(timesB, timesA);
        var (a, b, sign) = swapped ? (two, one, -1) : (one, two, 1);
        if (swapped) (timesA, timesB) = (timesB, timesA);
        if (a.Parts.Count > 1) return (null, CoreText.T("One side of the seam must be a single piece with edges that follow each other, otherwise it cannot be walked"));
        var ease = lengths.Error != null ? 0 : sign * lengths.Ease / timesA;
        var around = Around(timesA, timesB);

        // start at the top, or at the centre line when the edge runs across
        var (first, last) = (a.At(0).At, a.At(a.Length).At);
        var across = Math.Abs(last.X - first.X) > Math.Abs(last.Y - first.Y);
        if (across ? Math.Abs(first.X) > Math.Abs(last.X) : first.Y > last.Y) a = a.Reversed();
        double? lead = null;
        if (around)
        {
            var overlaps = ease > 0.05 && seam.Ease?.Contains('%') != true && A(a) is "waistband" or "collar" or "cuff" ? new double?[] { ease, 0, ease / 2 } : [null];
            var (best, cost) = (0, double.MaxValue);
            var ways = b.AllRound();
            for (var i = 0; i < ways.Count; i++)
                foreach (var start in overlaps)
                    if (new SeamWalk(seam, a, ways[i], ease, start).Cost() is var c && c < cost - 0.1) (best, cost, lead) = (i, c, start);
            b = ways[(best + (turned ? ways.Count / 2 : 0)) % ways.Count];
        }
        else
        {
            if (EndsCross(ev, a, b)) b = b.Reversed();
            // several pieces: their joints and notches tell more than the way they are drawn
            if (b.Parts.Count > 1 && new SeamWalk(seam, a, b.Reversed(), ease, null).Cost() < new SeamWalk(seam, a, b, ease, null).Cost() - 0.5) b = b.Reversed();
            if (turned) b = b.Reversed();
        }
        if (fromOtherEnd) (a, b, lead) = (a.Reversed(), b.Reversed(), a.Length - b.Length - lead);
        return (new SeamWalk(seam, a, b, ease, lead), null);

        static bool Around(double whole, double half) => Math.Abs(whole - 1) < 0.02 && Math.Abs(half - 2) < 0.04;
        static string A(Chain still) => still.Parts[0].Piece.Source.Placement.Region.Split('-')[0];
    }

    /// <summary>How badly the notches and the joints between pieces meet, cm.</summary>
    private double Cost()
    {
        static double Sum(Chain own, Chain other, Func<double, double> partner)
        {
            var theirs = other.Marks().Select(m => m.At).Append(0).Append(other.Length).ToList();
            return own.Marks().Sum(m => theirs.Min(t => Math.Min(3, Math.Abs(t - partner(m.At)))));
        }
        return Sum(_a, _b, Partner) + Sum(_b, _a, OnFirst);
    }

    /// <summary>Where the two edges touch, in the coordinates of the first piece, and the direction of the walk there.</summary>
    public (Vec2 At, Vec2 Along) TouchA(double at) => _a.At(at);
    public (Vec2 At, Vec2 Along) TouchB(double at) => _b.At(Partner(at));

    /// <summary>Carries places of the second piece on to the first, laid against its edge from outside where they touch. Of several pieces it is the one that touches there.</summary>
    public Func<Vec2, Vec2> Carry(double at)
    {
        var (toA, toB) = (_a.At(at), _b.At(Partner(at)));
        // both insides on the same side of the seam: the second piece is turned over, as if it were opened out
        var mirror = _a.Parts[0].InsideIsLeft == _b.PartAt(Partner(at)).Part.InsideIsLeft;
        var (ua, ub) = (toA.Along, toB.Along);
        return q =>
        {
            var d = q - toB.At;
            var (along, away) = (Vec2.Dot(d, ub), Vec2.Cross(ub, d));
            return toA.At + ua * along + ua.Perp * (mirror ? -away : away);
        };
    }

    /// <summary>The edge a place lies on; a place of the first side counts from its start, one of the second from its own.</summary>
    internal WalkSpot Spot(bool first, double at) => (first ? _a : _b).Spot(at);

    /// <summary>All edges of a side.</summary>
    internal IEnumerable<(EvaluatedPiece Piece, int Edge)> Edges(bool first) => (first ? _a : _b).Parts.SelectMany(x => x.Edges.Select(e => (x.Piece, e)));

    private static List<WalkNotch> Match(Chain own, Chain other, Func<double, double> partner, bool withEnds = false)
    {
        var theirs = other.Marks();
        // the notch at the end of an overlap meets the edge of the opening
        if (withEnds) theirs.AddRange([(other.Parts[0].Corner(false), 0), (other.Parts[^1].Corner(true), other.Length)]);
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

    /// <summary>One side of the seam: edges of one piece, or of several that are sewn together, one after the other.</summary>
    private sealed class Chain(IReadOnlyList<Part> parts)
    {
        public IReadOnlyList<Part> Parts => parts;
        public double Length { get; } = parts.Sum(x => x.Length);

        /// <summary>Where one piece ends and the next begins, with the corner there.</summary>
        public IReadOnlyList<(double At, string Corner)> Joints { get; } = FindJoints(parts);

        private static List<(double, string)> FindJoints(IReadOnlyList<Part> parts)
        {
            var (found, at) = (new List<(double, string)>(), 0.0);
            foreach (var part in parts.SkipLast(1)) found.Add((at += part.Length, part.Corner(true)));
            return found;
        }

        public static Chain? Of(EvaluatedProject ev, List<(string Piece, int Edge)> side)
        {
            var parts = new List<Part>();
            foreach (var group in side.Distinct().GroupBy(e => e.Piece))
            {
                if (ev.Piece(group.Key) is not { IsValid: true } piece || piece.Edges.Count != piece.Source.Outline.Count) return null;
                var n = piece.Edges.Count;
                var edges = group.Select(e => e.Edge).ToList();
                if (edges.Count >= n || edges.Any(e => e < 0 || e >= n)) return null;
                // each run of edges that follow each other
                foreach (var start in edges.Where(e => !edges.Contains((e - 1 + n) % n)))
                    parts.Add(new Part(piece, Enumerable.Range(0, n).Select(k => (start + k) % n).TakeWhile(edges.Contains).ToList(), true));
            }
            return parts.Count == 1 ? new Chain(parts) : Follow(ev, [], parts) is { } order ? new Chain(order) : null;
        }

        /// <summary>The parts put in a row so that each begins where the one before ends; null when they do not hang together.</summary>
        private static List<Part>? Follow(EvaluatedProject ev, List<Part> row, List<Part> rest)
        {
            if (rest.Count == 0) return row;
            foreach (var part in rest)
                foreach (var next in new[] { part, part.Reversed() })
                    if ((row.Count == 0 || Meet(ev, row[^1], next)) && Follow(ev, [.. row, next], rest.Where(x => x != part).ToList()) is { } found) return found;
            return null;
        }

        /// <summary>The end of one part and the start of the next are one place of the garment.</summary>
        private static bool Meet(EvaluatedProject ev, Part one, Part next)
        {
            var (x, y) = (one.Neighbour(true), next.Neighbour(false));
            if (ev.Source.Seams.Any(s => s.SideA().Contains(x) && s.SideB().Contains(y) || s.SideA().Contains(y) && s.SideB().Contains(x))) return true;
            // the facing of a slanted pocket is drawn where it lies, behind the front
            return one.Piece != next.Piece && one.Piece.Source.Placement.Region == next.Piece.Source.Placement.Region && one.Piece.Source.Placement.Region != "flat"
                && Vec2.Distance(one.At(one.Length).At, next.At(0).At) < 0.05 && Vec2.Dot(one.At(one.Length).Along, next.At(0).Along) > 0.9;
        }

        public Chain Reversed() => new(parts.Reverse().Select(x => x.Reversed()).ToList());

        /// <summary>
        /// Round the whole garment, there and back on the other half, from every place where it can begin: first the ends of the drawn half
        /// (one where the garment opens, then the centre back), then the joints. The opposite place is half the list further.
        /// </summary>
        public List<Chain> AllRound()
        {
            int Rank(Part part, bool end) => (part.OnFold(end) ? 2 : 0) + (part.Piece.Source.Placement.Region.EndsWith("back", StringComparison.Ordinal) == part.OnFold(end) ? 0 : 1);
            var half = Rank(parts[^1], true) < Rank(parts[0], false) ? Reversed() : this;
            var round = half.Parts.Concat(half.Reversed().Parts).ToList();
            return Enumerable.Range(0, round.Count).Select(i => new Chain([.. round.Skip(i), .. round.Take(i)])).ToList();
        }

        public (Part Part, double Start) PartAt(double at)
        {
            var start = 0.0;
            foreach (var part in parts.SkipLast(1))
            {
                if (at <= start + part.Length + 1e-6) return (part, start);
                start += part.Length;
            }
            return (parts[^1], start);
        }

        public (Vec2 At, Vec2 Along) At(double at) => PartAt(at) is var (part, start) ? part.At(at - start) : default;

        public (string, int) Neighbour(bool end) => end ? parts[^1].Neighbour(true) : parts[0].Neighbour(false);

        public WalkSpot Spot(double at)
        {
            var (part, start) = PartAt(at);
            return part.Spot(at - start, parts.TakeWhile(x => x != part).SelectMany(x => x.Edges.Select(e => (x.Piece, e))).ToList());
        }

        public double? Twin(double at)
        {
            var (part, start) = PartAt(at);
            var from = 0.0;
            foreach (var other in parts)
            {
                if (other != part && other.Mirrors(part)) return from + part.Length - (at - start);
                from += other.Length;
            }
            return null;
        }

        public List<(string Name, double At)> Notches()
        {
            var (found, start) = (new List<(string, double)>(), 0.0);
            foreach (var part in parts)
            {
                found.AddRange(part.Notches().Select(n => (n.Name, start + n.At)));
                start += part.Length;
            }
            return found;
        }

        /// <summary>What a notch of the other side can meet: a notch, or the joint of two pieces.</summary>
        public List<(string Name, double At)> Marks()
        {
            var notches = Notches();
            return [.. notches, .. Joints.Where(j => notches.All(n => Math.Abs(n.At - j.At) > 0.05)).Select(j => (j.Corner, j.At))];
        }
    }

    /// <summary>Edges of a piece that follow each other, with their darts closed.</summary>
    private sealed class Part
    {
        private readonly List<int> _edges;
        private readonly bool _forward;
        private readonly List<Vec2> _line = [];
        private readonly List<double> _along = [0];
        private readonly List<(double From, double To, Dart Dart)> _darts = [];

        public Part(EvaluatedPiece piece, List<int> edges, bool forward)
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
                _darts.Add((Math.Min(x, y), Math.Max(x, y), d));
            }
            _darts.Sort((x, y) => x.From.CompareTo(y.From));
        }

        public EvaluatedPiece Piece { get; }
        public double Length => _along[^1] - _darts.Sum(d => d.To - d.From);
        public bool InsideIsLeft => Polygon.SignedArea(Piece.SeamLine) < 0 == _forward;

        /// <summary>In the order of the walk.</summary>
        public IReadOnlyList<int> Edges => _forward ? _edges : Enumerable.Reverse(_edges).ToList();

        /// <summary>The same edges, walked the other way.</summary>
        public bool Mirrors(Part other) => Piece == other.Piece && _edges[0] == other._edges[0] && _forward != other._forward;

        /// <summary>The corner at the start or the end.</summary>
        public string Corner(bool end) => end == _forward ? Piece.Source.Outline[_edges[^1]].To : Piece.Source.Outline[_edges[0]].From;

        public bool OnFold(bool end) => Piece.Source.Outline[Neighbour(end).Item2].IsFold;

        public Part Reversed() => new(Piece, _edges, !_forward);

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
            foreach (var (from, to, _) in _darts)
                if (d >= from) d += to - from;
            return d;
        }

        private double Closed(double along) => along - _darts.Sum(d => Math.Clamp(along - d.From, 0, d.To - d.From));

        public WalkSpot Spot(double at, List<(EvaluatedPiece, int)> before)
        {
            var d = Open(at);
            foreach (var e in Edges)
            {
                var length = Piece.Edges[e].Length;
                if (d <= length + 1e-6 || e == Edges[^1])
                    return new WalkSpot(Piece, Piece.Edges[e].Source, Math.Min(d, length), !_forward, length, before, _darts.Where(x => x.Dart.Edge == e && x.From <= Open(at) + 1e-9).Select(x => x.Dart).ToList());
                before.Add((Piece, e));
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
