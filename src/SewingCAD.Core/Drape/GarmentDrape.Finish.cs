using System.Numerics;

namespace SewingCAD.Core.Drape;

/// <summary>
/// Parts of a garment whose shape is given by how they are made rather than by how the cloth falls: pressed collars and
/// stands, button plackets lying on each other, pockets sewn flat on their piece, and smooth shading across folds.
/// </summary>
public sealed partial class GarmentDrape
{
    // ================================================================== collars

    /// <summary>A collar or stand shaped after the edge it is sewn to: every vertex has its place along that edge and its
    /// distance from it in the flat piece.</summary>
    private sealed record CollarShape(DrapedPiece Piece, List<int> Ids, List<float> Arc, CollarPlace[] At, bool Rolls, bool OnStand);

    /// <param name="S">Position along the edge it is sewn to.</param>
    /// <param name="H">Distance from that edge in the flat piece.</param>
    /// <param name="End">Distance to the nearer end of the collar.</param>
    /// <param name="Away">Direction along the edge that leads away from that end (+1 or -1).</param>
    /// <param name="Past">How far beyond that end it lies, along the edge: the point of a collar.</param>
    private readonly record struct CollarPlace(float S, float H, float End, float Away, float Past);

    private readonly List<CollarShape> _collars = [];

    /// <summary>Takes a collar out of the simulation; <see cref="ShapeCollars"/> puts it on the finished neckline.</summary>
    private void AddCollar(CollarShape shape)
    {
        var p = shape.Piece;
        p.Simulated = false;
        _collars.Add(shape);
        bool Mine(int i) => i >= p.Offset && i < p.Offset + p.Mesh.VertexCount;
        for (var i = 0; i < p.Mesh.VertexCount; i++) _w[p.Offset + i] = 0;
        _attach.RemoveAll(a => Mine(a.A) || Mine(a.B0) || Mine(a.B1));
    }

    /// <summary>
    /// A stand rises from the neckline. A collar rises to its roll line, turns over it and falls until it meets the
    /// shoulders or the chest, then lies on them, as a pressed collar does.
    /// </summary>
    private void ShapeCollars(bool final)
    {
        foreach (var c in _collars)
        {
            var length = c.Arc[^1];
            Vector3 Line(float s) => PointOn(c.Ids, c.Arc, Math.Clamp(s, 0, length));
            // the edge without its small waves
            Vector3 Smooth(float s)
            {
                var reach = Math.Min(3f, Math.Min(s, length - s));
                var sum = Vector3.Zero;
                for (var k = -4; k <= 4; k++) sum += Line(s + k / 4f * reach);
                return sum / 9;
            }
            var centre = Vector3.Zero;
            for (var k = 0; k <= 24; k++) centre += Line(k / 24f * length) / 25;

            var o = c.Piece.Offset;
            for (var v = 0; v < c.Piece.Mesh.VertexCount; v++)
            {
                var (s, h, end, away, past) = c.At[v];
                var smooth = Smooth(s);
                var start = Vector3.Lerp(Line(s), smooth, Math.Min(1, h / 1.5f));
                var outward = new Vector3(smooth.X - centre.X, 0, smooth.Z - centre.Z);
                outward = outward.LengthSquared() > 1e-6f ? Vector3.Normalize(outward) : Vector3.UnitZ;
                // the points of a collar spread apart at the front
                var along = Smooth(Math.Clamp(s + away * 1.5f, 0, length)) - smooth;
                var spread = along.LengthSquared() > 1e-6f ? Vector3.Normalize(along) * (0.75f * Math.Clamp(1 - end / 9, 0, 1)) : Vector3.Zero;
                if (past > 0 && along.LengthSquared() > 1e-6f) start -= Vector3.Normalize(along) * past;
                _x[o + v] = CollarPoint(start, outward, spread, h, c.Rolls, c.OnStand);
            }
            if (final && c.Rolls) LiftOffCloth(c);
        }
    }

    private Vector3 CollarPoint(Vector3 start, Vector3 outward, Vector3 spread, float h, bool rolls, bool onStand)
    {
        // a stand is cut curved and leans on the neck
        var up = Vector3.Normalize(Vector3.UnitY - outward * (rolls && !onStand ? 0.12f : 0.32f));
        // the stand is highest at the back and disappears towards the front opening
        var front = Math.Max(0, outward.Z);
        var stand = !rolls ? float.MaxValue : onStand ? 0.2f : 2.9f - 1.7f * front;
        var rise = Math.Min(h, stand);
        // its lower edge is caught in the seam: no gap where its straight pieces meet the curve of the neckline
        var p = KeepOff(start + up * (rise - 0.15f * Math.Max(0, 1 - h)), 0.6f, h);
        if (h <= stand) return p;

        var radius = onStand ? 0.25f : 0.4f; // pressed sharper where it folds over a stand
        var left = h - stand;
        var angle = Math.Min(MathF.PI, left / radius);
        p += outward * (radius * (1 - MathF.Cos(angle))) + up * (radius * MathF.Sin(angle));
        left -= MathF.PI * radius;
        // falls at least as far out as the stand under it slopes, so that the two do not cross
        const float step = 0.25f;
        while (left > 0)
        {
            var ds = Math.Min(step, left);
            var next = KeepOff(p + Vector3.Normalize(outward * (onStand ? 0.36f : 0.22f) - Vector3.UnitY + spread) * ds, onStand ? 1f : 1.5f, 10);
            var d = next - p;
            if (d.LengthSquared() < 1e-8f) break;
            p += Vector3.Normalize(d) * ds;
            left -= ds;
        }
        return p;
    }

    /// <summary>Moves a place out of the body to a clearance that grows in over the first centimetres of the piece.</summary>
    private Vector3 KeepOff(Vector3 p, float clearance, float h)
    {
        var d = _man.Sample(p, out var n);
        var wanted = clearance * Math.Min(1, h / 1.5f);
        return d < wanted ? p + n * (wanted - d) : p;
    }

    /// <summary>The falling part of a collar lies on the garment, not in it: looks up the cloth below and moves out of it.</summary>
    private void LiftOffCloth(CollarShape c)
    {
        const float gap = 0.45f;
        const float reach = 5;
        var o = c.Piece.Offset;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var v = 0; v < c.At.Length; v++)
        {
            min = Vector3.Min(min, _x[o + v]);
            max = Vector3.Max(max, _x[o + v]);
        }
        min -= new Vector3(reach);
        max += new Vector3(reach);
        var cloth = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 N)>();
        foreach (var p in _pieces.Where(p => p.Simulated && p.Layer == 0))
            for (var t = 0; t < p.Indices.Length; t += 3)
            {
                Vector3 a = _x[p.Offset + p.Indices[t]], b = _x[p.Offset + p.Indices[t + 1]], d = _x[p.Offset + p.Indices[t + 2]];
                if (Vector3.Min(a, Vector3.Min(b, d)) is var lo && Vector3.Max(a, Vector3.Max(b, d)) is var hi &&
                    (lo.X > max.X || lo.Y > max.Y || lo.Z > max.Z || hi.X < min.X || hi.Y < min.Y || hi.Z < min.Z)) continue;
                var n = Vector3.Cross(b - a, d - a);
                if (n.LengthSquared() > 1e-10f) cloth.Add((a, b, d, Vector3.Normalize(n)));
            }
        var lift = new Vector3[c.At.Length];
        var falling = 2.9f + 1.4f;
        Parallel.For(0, c.At.Length, v =>
        {
            if (c.At[v].H < (c.OnStand ? 1.7f : falling - 1.5f)) return;
            var q = _x[o + v];
            var best = reach * reach;
            foreach (var (a, b, d, n) in cloth)
            {
                var (near, _) = ClosestOnTriangle(q, a, b, d);
                var dist = Vector3.DistanceSquared(q, near);
                if (dist >= best) continue;
                best = dist;
                var above = Vector3.Dot(q - near, n);
                // the free edge rests on the cloth, also where it would hover over the slope of a shoulder
                var rests = Math.Clamp((c.At[v].H - (c.OnStand ? 2f : falling)) / 1.8f, 0, 1);
                var clear = gap - 0.12f * rests;
                lift[v] = above < clear ? n * (clear - above) : n * (-Math.Min(3, above - clear) * rests);
            }
        });
        // neighbours share the lift so that the collar stays smooth
        for (var pass = 0; pass < 6; pass++)
        {
            var sum = new Vector3[lift.Length];
            var count = new int[lift.Length];
            var idx = c.Piece.Indices;
            for (var t = 0; t < idx.Length; t += 3)
                for (var k = 0; k < 3; k++)
                {
                    sum[idx[t + k]] += lift[idx[t + (k + 1) % 3]];
                    count[idx[t + k]]++;
                }
            for (var v = 0; v < lift.Length; v++)
                if (count[v] > 0 && sum[v] / count[v] is var mean && mean.LengthSquared() > lift[v].LengthSquared()) lift[v] = mean;
        }
        for (var v = 0; v < lift.Length; v++) _x[o + v] += lift[v] * Math.Clamp((c.At[v].H - 1) / 2, 0, 1);
    }

    // ================================================================== creases

    /// <summary>
    /// Under the arms and at the crotch several seams meet and a small flap of cloth can stay folded over itself. Where the
    /// surface turns back on itself next to a seam it is relaxed between its neighbours, across the seam as well.
    /// </summary>
    private void PressFoldedSeams()
    {
        const float back = -0.1f;
        var near = new List<int>[_x.Length];
        void Link(int a, int b)
        {
            (near[a] ??= []).Add(b);
            (near[b] ??= []).Add(a);
        }
        foreach (var (i, j, _, _) in _stretch) Link(i, j);
        foreach (var at in _attach.Where(a => a.Rest == 0))
        {
            // beside a seam lies the cloth of the other side
            var other = at.T < 0.5f ? at.B0 : at.B1;
            var (mine, theirs) = (near[at.A]?.ToList() ?? [], near[other]?.ToList() ?? []);
            foreach (var j in theirs.Take(8)) (near[at.A] ??= []).Add(j);
            foreach (var j in mine.Take(8)) (near[other] ??= []).Add(j);
        }
        for (var pass = 0; pass < 4; pass++)
        {
            var creased = new HashSet<int>();
            foreach (var p in _pieces.Where(p => p.Simulated))
            {
                var over = new Dictionary<(int, int), Vector3>();
                var idx = p.Indices;
                for (var t = 0; t < idx.Length; t += 3)
                {
                    int a = p.Offset + idx[t], b = p.Offset + idx[t + 1], c = p.Offset + idx[t + 2];
                    if (!_nearSeam[a] && !_nearSeam[b] && !_nearSeam[c]) continue;
                    var n = Vector3.Cross(_x[b] - _x[a], _x[c] - _x[a]);
                    n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.Zero;
                    foreach (var (i, j) in new[] { (a, b), (b, c), (c, a) })
                    {
                        if (over.TryGetValue((j, i), out var m) && Vector3.Dot(n, m) < back)
                        {
                            creased.UnionWith([a, b, c]);
                            creased.UnionWith(near[i]);
                            creased.UnionWith(near[j]);
                        }
                        over[(i, j)] = n;
                    }
                }
            }
            if (creased.Count == 0) return;
            foreach (var i in creased.ToList()) creased.UnionWith(near[i]);
            var move = creased.Where(i => _w[i] > 0 && !(_snug.Length > 0 && _snug[i])).ToArray();
            for (var it = 0; it < 6; it++)
            {
                var to = move.Select(i => near[i].Aggregate(Vector3.Zero, (sum, j) => sum + _x[j]) / near[i].Count).ToArray();
                for (var k = 0; k < move.Length; k++) _x[move[k]] = Vector3.Lerp(_x[move[k]], to[k], 0.6f);
                SolveSeams(0);
            }
        }
    }

    // ================================================================== seam lines

    /// <summary>A sewn edge runs in an even line: takes out the zigzag left by the triangles on its two sides.</summary>
    private void SmoothSeamLines()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var ids in _records.SelectMany(r => new[] { r.IdsA, r.IdsB }))
            {
                var line = ids.Where(i => _w[i] > 0).Select(i => _x[i]).ToArray();
                var free = ids.Where(i => _w[i] > 0).ToList();
                for (var k = 1; k + 1 < free.Count; k++)
                    if (Vector3.DistanceSquared(line[k - 1], line[k]) < 16 && Vector3.DistanceSquared(line[k + 1], line[k]) < 16)
                        _x[free[k]] = line[k] * 0.4f + (line[k - 1] + line[k + 1]) * 0.3f;
            }
            for (var it = 0; it < 6; it++) SolveSeams(0);
        }
        for (var i = 0; i < _x.Length; i++)
            if (_w[i] > 0 && _man.Sample(_x[i], out var n) is var d && d < _thickness[i]) _x[i] += n * (_thickness[i] - d);
        // pushing the two sides out of the body may have parted them again: no skin shows through a seam
        for (var it = 0; it < 40; it++) SolveSeams(0);
    }

    // ================================================================== darts

    /// <summary>The legs of every dart are sewn to each other (the wedge between them is not in the mesh).</summary>
    private void SewDarts()
    {
        foreach (var p in _pieces.Where(p => p.Simulated && p.Mesh.Darts.Length > 0))
        {
            foreach (var (a, b) in p.Mesh.Darts.SelectMany(d => d).Where(d => d.A != d.B)) AddAttach(p.Offset + a, p.Offset + b, p.Offset + b, 0);
            _log.Add($"darts: {p.Mesh.Darts.Length} in {Name(p)}");
        }
    }

    // ================================================================== necklines and hoods

    /// <summary>Moves places of the cloth and lets everything near them follow, less and less with the distance.</summary>
    private void Follow(IReadOnlyList<int> ids, IReadOnlyList<Vector3> moves, float reach)
    {
        const float near = 1.2f;
        var from = ids.Select(i => _x[i]).ToArray();
        var to = new Vector3[_x.Length];
        Parallel.For(0, _x.Length, i =>
        {
            if (_w[i] == 0) return;
            var closest = float.MaxValue;
            foreach (var q in from) closest = Math.Min(closest, Vector3.DistanceSquared(_x[i], q));
            if (closest >= reach * reach) return;
            var (sum, weight) = (Vector3.Zero, 0f);
            for (var k = 0; k < from.Length; k++)
            {
                var w = MathF.Exp((closest - Vector3.DistanceSquared(_x[i], from[k])) / (2 * near * near));
                sum += moves[k] * w;
                weight += w;
            }
            var t = 1 - MathF.Sqrt(closest) / reach;
            to[i] = sum / weight * (t * t * (3 - 2 * t));
        });
        for (var k = 0; k < from.Length; k++) to[ids[k]] = moves[k];
        for (var i = 0; i < _x.Length; i++)
        {
            if (to[i] == Vector3.Zero || _w[i] == 0) continue;
            _x[i] += to[i];
            if (_man.Sample(_x[i], out var n) is var d && d < _thickness[i]) _x[i] += n * (_thickness[i] - d);
        }
    }

    /// <summary>
    /// A neckline is staystitched, faced or bound: it keeps the curve it was drawn with instead of being pulled into a point.
    /// Each neckline is laid out flat with both halves of the piece, laid on the finished one as well as it fits, and the
    /// cloth follows it.
    /// </summary>
    private void KeepNecklines()
    {
        foreach (var record in _records.Where(r => r.A.Count == 1 && r.B.Count == 1).ToList())
        {
            var (a, b) = (record.A[0], record.B[0]);
            if (a.P == b.P || a.E != b.E || a.P.Instance.Piece != b.P.Instance.Piece || a.P.Instance.Region is not ("front" or "back")) continue;
            var mesh = a.P.Mesh;
            var centre = mesh.EdgeVertices[a.E];
            // the upper end of the centre line and the neckline that starts there
            var atStart = mesh.Rest[centre[0]].Y < mesh.Rest[centre[^1]].Y;
            var n = mesh.EdgeVertices.Length;
            var neck = mesh.EdgeVertices[(a.E + (atStart ? n - 1 : 1)) % n];
            if (atStart) neck = [.. neck.Reverse()];
            if (neck.Length < 4) continue;
            var top = mesh.Rest[neck[0]];
            var axis = Vector2.Normalize(mesh.Rest[centre[atStart ? Math.Min(3, centre.Length - 1) : Math.Max(0, centre.Length - 4)]] - top);
            var across = new Vector2(-axis.Y, axis.X);
            if (Vector2.Dot(mesh.Rest[neck[^1]] - top, across) < 0) across = -across;
            var flat = neck.Select(v => new Vector2(Vector2.Dot(mesh.Rest[v] - top, across), Vector2.Dot(mesh.Rest[v] - top, axis))).ToArray();
            // straight across like a boat neck or a cowl: nothing to keep
            if (flat[^1].X < 3 || flat.Max(q => MathF.Abs(q.Y)) < 1) continue;

            var ids = neck.Select(v => a.P.Offset + v).Concat(neck.Select(v => b.P.Offset + v)).ToArray();
            if (ids.Any(i => _w[i] == 0)) continue;
            var drawn = flat.Concat(flat.Select(q => new Vector2(-q.X, q.Y))).ToArray();
            var mean = ids.Aggregate(Vector3.Zero, (s, i) => s + _x[i]) / ids.Length;
            var level = drawn.Average(q => q.Y);
            // the plane of the finished neckline: its directions across and down
            Vector3 u = Vector3.Zero, v2 = Vector3.Zero;
            for (var k = 0; k < ids.Length; k++) u += (_x[ids[k]] - mean) * drawn[k].X;
            u = Vector3.Normalize(u);
            for (var k = 0; k < ids.Length; k++) v2 += (_x[ids[k]] - mean) * (drawn[k].Y - level);
            v2 = Vector3.Normalize(v2 - u * Vector3.Dot(u, v2));
            float Fit(Vector3 dir, Func<Vector2, float> of)
            {
                float real = 0, plan = 0;
                for (var k = 0; k < ids.Length; k++)
                {
                    real += Vector3.Dot(_x[ids[k]] - mean, dir) * of(drawn[k]);
                    plan += of(drawn[k]) * of(drawn[k]);
                }
                return real / Math.Max(1e-3f, plan);
            }
            var (wide, deep) = (Fit(u, q => q.X), Fit(v2, q => q.Y - level));
            if (wide is not (> 0.6f and < 1.4f) || deep is not (> 0.5f and < 1.5f)) continue;
            var moves = new Vector3[ids.Length];
            for (var k = 0; k < ids.Length; k++)
            {
                var off = u * (drawn[k].X * wide) + v2 * ((drawn[k].Y - level) * deep) + mean - _x[ids[k]];
                off = u * Vector3.Dot(off, u) + v2 * Vector3.Dot(off, v2);
                // at the shoulders it goes on into the neckline of the next piece
                var t = Math.Clamp((1 - k % neck.Length / (neck.Length - 1f)) / 0.4f, 0, 1);
                moves[k] = off * (t * t * (3 - 2 * t));
            }
            if (moves.Max(m => m.Length()) > 5) continue;
            Follow(ids, moves, 8);
        }
    }

    /// <summary>
    /// Open armholes and necklines are faced or bound: the edge hugs the shoulder. In the simulation the cloth keeps clear of the
    /// body, and at an open edge that clearance would be seen as a dark gap, so the edge is laid down on the skin.
    /// </summary>
    private void LayOpenEdges()
    {
        const float reach = 4;
        const float far = 4;
        const float skin = 0; // the visible body lies 0.4 cm inside the collision surface
        bool Trunk(DrapedPiece p) => p.Simulated && p.Layer == 0 && p.Instance.Region is "front" or "back";
        var (full, none) = ((float)_body.ShoulderY - 4, (float)_body.ChestY - 2);
        var edge = _pieces.Where(Trunk)
            .SelectMany(p => Enumerable.Range(0, p.Mesh.EdgeVertices.Length).Select(e => new EdgeRef(p, e)))
            .Where(e => !e.IsFold && !_sewn.Contains(e))
            .SelectMany(e => e.P.Mesh.EdgeVertices[e.E].Select(v => _x[e.P.Offset + v]))
            .Where(q => q.Y > none).ToArray();
        if (edge.Length == 0) return;
        foreach (var p in _pieces.Where(Trunk))
            Parallel.For(p.Offset, p.Offset + p.Mesh.VertexCount, i =>
            {
                if (_w[i] == 0 || _x[i].Y <= none) return;
                var near = reach * reach;
                foreach (var q in edge) near = Math.Min(near, Vector3.DistanceSquared(_x[i], q));
                var drop = _man.Sample(_x[i], out var n) - skin;
                if (near >= reach * reach || drop <= 0 || drop >= far) return;
                // nothing at the underarm, where the edge hangs free; what stands far off is meant to
                var (beside, height, close) = (1 - MathF.Sqrt(near) / reach, Math.Min(1, (_x[i].Y - none) / (full - none)), Math.Min(1, 2 - 2 * drop / far));
                _x[i] -= n * (drop * Smooth(beside) * Smooth(height) * close);
            });

        static float Smooth(float t) => t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Tight legs (leggings) end above the foot: the last bit of length is spread up the shin, as one does when putting them on,
    /// instead of lying crumpled on the instep and under the heel.
    /// </summary>
    private void EvenAnkles()
    {
        const float ankle = 8.5f; // where the leg of the mannequin starts to widen into the foot
        const float reach = 20;
        foreach (var leg in _pieces.Where(p => p.Simulated && p.Layer == 0 && p.Instance.Region is "leg-front" or "leg-back").GroupBy(p => p.Instance.Side))
        {
            // the hem of every piece: its free edge near the floor
            var hems = leg.Select(p => (Piece: p, Ids: Enumerable.Range(0, p.Mesh.EdgeVertices.Length).Select(e => new EdgeRef(p, e))
                .Where(e => !e.IsFold && !_sewn.Contains(e)).SelectMany(e => p.Mesh.EdgeVertices[e.E]).Distinct().ToArray())).ToList();
            var ring = hems.SelectMany(h => h.Ids.Select(v => _x[h.Piece.Offset + v])).ToList();
            if (hems.Any(h => h.Ids.Length == 0) || ring.Min(q => q.Y) > ankle - 1 || ring.Max(q => q.Y) > ankle + 6 || ring.Any(q => _man.Distance(q) > 1)) continue;

            // every place by its distance from the hem in the flat piece
            var places = hems.SelectMany(h =>
            {
                var hem = h.Ids.Average(v => h.Piece.Mesh.Rest[v].Y);
                return Enumerable.Range(0, h.Piece.Mesh.VertexCount).Select(v => (Id: h.Piece.Offset + v, Up: Math.Max(0, hem - h.Piece.Mesh.Rest[v].Y)));
            }).Where(q => q.Up < reach + 1 && _w[q.Id] > 0).ToList();
            var above = places.Where(q => q.Up > reach - 1).Select(q => _x[q.Id].Y).DefaultIfEmpty(0).Average();
            if (above < ankle + reach / 2) continue;
            foreach (var (id, up) in places)
            {
                var t = Math.Clamp((reach - up) / (reach / 2), 0, 1);
                var q = _x[id];
                q.Y += (ankle + (above - ankle) * up / reach - q.Y) * (t * t * (3 - 2 * t));
                for (var it = 0; it < 3; it++)
                {
                    var d = _man.Sample(q, out var n);
                    var side = new Vector3(n.X, 0, n.Z);
                    q -= side * ((d - _thickness[id]) * t);
                }
                _x[id] = q;
            }
        }
    }

    /// <summary>The face opening of a hood has a facing or a tunnel: it runs in an even line, over the top seam as well.</summary>
    private void EvenHoodEdges()
    {
        var hood = _pieces.Where(p => p.Simulated && p.Instance.Region == "hood").ToList();
        var free = hood.SelectMany(p => Enumerable.Range(0, p.Mesh.EdgeVertices.Length).Select(e => new EdgeRef(p, e))).Where(e => !e.IsFold && !_sewn.Contains(e)).ToList();
        if (free.Count == 0) return;
        var (ids, arc, closed) = Chain(free);
        if (closed || ids.Count < 5) return;
        var length = arc[^1];
        for (var pass = 0; pass < 4; pass++)
        {
            var line = new Vector3[ids.Count];
            for (var k = 0; k < ids.Count; k++)
            {
                // the ends stay sewn to the neckline
                var reach = Math.Min(12, Math.Min(arc[k], length - arc[k]));
                var (sum, weight) = (Vector3.Zero, 0f);
                for (var j = -6; j <= 6; j++)
                {
                    var w = 1 - MathF.Abs(j) / 7f;
                    sum += PointOn(ids, arc, arc[k] + j / 6f * reach) * w;
                    weight += w;
                }
                line[k] = sum / weight - _x[ids[k]];
            }
            Follow(ids, line, 9);
        }
        for (var it = 0; it < 12; it++) SolveSeams(0);
    }

    // ================================================================== plackets

    private readonly List<(DrapedPiece Top, DrapedPiece Bottom, float Extension)> _plackets = [];

    /// <summary>Buttoned fronts: the upper one lies flat on the lower one across the button stand.</summary>
    private void LayPlackets()
    {
        const float gap = 0.35f;
        const float fade = 8;
        foreach (var (top, bottom, ext) in _plackets)
        {
            var topCloth = new Cloth(top, _x);
            var bottomCloth = new Cloth(bottom, _x);
            // the stretch of the front edge that overlaps the other front
            var closed = top.Mesh.Uv.Where(u => u.X <= ext).Select(u => u.Y).DefaultIfEmpty(0).ToList();
            var (from, to) = (closed.Min(), closed.Max());

            // a place x beyond the centre of one front lies on the place -x of the other; both meet halfway, the upper one just outside the lower one
            Vector3 Meeting(Cloth own, Cloth other, float x, float y, float side)
            {
                var (a, na) = own.At(new Vector2(x, y));
                var (b, nb) = other.At(new Vector2(-x, y));
                var n = na + nb;
                n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitZ;
                return (a + b) / 2 + n * (gap / 2 * side);
            }
            void Lay(DrapedPiece piece, Cloth own, Cloth other, float side)
            {
                var uv = piece.Mesh.Uv;
                for (var i = 0; i < uv.Length; i++)
                {
                    var (x, y) = (uv[i].X, uv[i].Y);
                    if (x > ext + fade) continue;
                    if (x <= ext)
                    {
                        _x[piece.Offset + i] = Meeting(own, other, x, y, side);
                        continue;
                    }
                    // above the closed part (a V neckline) the front follows its end only for a short way
                    var level = Math.Clamp(y, from, to);
                    var k = 1 - MathF.Sqrt((x - ext) * (x - ext) + (y - level) * (y - level)) / fade;
                    if (k <= 0) continue;
                    k = k * k * (3 - 2 * k);
                    _x[piece.Offset + i] += (Meeting(own, other, ext, level, side) - own.At(new Vector2(ext, level)).Point) * k;
                }
            }
            Lay(top, topCloth, bottomCloth, 1);
            Lay(bottom, bottomCloth, topCloth, -1);
        }
    }

    /// <summary>A piece as it hangs now: finds the place and the outward normal of any point of its flat shape.</summary>
    private sealed class Cloth
    {
        private readonly DrapedPiece _piece;
        private readonly Vector3[] _at;
        private readonly Vector3[] _normals;

        public Cloth(DrapedPiece piece, Vector3[] x)
        {
            _piece = piece;
            _at = x.AsSpan(piece.Offset, piece.Mesh.VertexCount).ToArray();
            _normals = new Vector3[_at.Length];
            for (var t = 0; t < piece.Indices.Length; t += 3)
            {
                int a = piece.Indices[t], b = piece.Indices[t + 1], c = piece.Indices[t + 2];
                var n = Vector3.Cross(_at[b] - _at[a], _at[c] - _at[a]);
                _normals[a] += n;
                _normals[b] += n;
                _normals[c] += n;
            }
        }

        public (Vector3 Point, Vector3 Normal) At(Vector2 uv)
        {
            var (tri, bary) = Find(_piece.Mesh.Uv, _piece.Indices, uv);
            int a = _piece.Indices[tri], b = _piece.Indices[tri + 1], c = _piece.Indices[tri + 2];
            var n = _normals[a] * bary.X + _normals[b] * bary.Y + _normals[c] * bary.Z;
            return (_at[a] * bary.X + _at[b] * bary.Y + _at[c] * bary.Z, n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitZ);
        }
    }

    /// <summary>Triangle of a flat mesh under a place (the closest one outside the mesh) and the barycentric coordinates there.</summary>
    private static (int Tri, Vector3 Bary) Find(Vector2[] uv, int[] indices, Vector2 at)
    {
        var p = new Vector3(at, 0);
        var best = (Tri: 0, Bary: Vector3.UnitX);
        var bestD = float.MaxValue;
        for (var t = 0; t < indices.Length; t += 3)
        {
            var (q, bary) = ClosestOnTriangle(p, new Vector3(uv[indices[t]], 0), new Vector3(uv[indices[t + 1]], 0), new Vector3(uv[indices[t + 2]], 0));
            var d = Vector3.DistanceSquared(p, q);
            if (d >= bestD) continue;
            bestD = d;
            best = (t, bary);
            if (d < 1e-8f) break;
        }
        return best;
    }

    // ================================================================== pockets (sewn flat on top of another piece)

    private sealed record PocketBinding(DrapedPiece Pocket, int Vertex, DrapedPiece Host, int Tri, Vector3 Bary, float Lift);

    /// <summary>
    /// Finds where every pocket vertex lies on the piece below. The placement on the body only tells the piece and the
    /// position; within the piece the pocket is laid flat, without the stretching of the wrap around the body.
    /// </summary>
    private List<PocketBinding> BindPockets()
    {
        var result = new List<PocketBinding>();
        var hosts = _pieces.Where(p => p.Simulated && p.Layer == 0 && !p.Instance.Region.StartsWith("sleeve", StringComparison.Ordinal)).ToList();
        if (hosts.Count == 0) hosts = _pieces.Where(p => p.Simulated && p.Layer == 0).ToList();
        var placed = new List<(Vector3 Min, Vector3 Max)>();
        foreach (var pocket in _pieces.Where(p => p.Instance.Region == "pocket"))
        {
            var bmin = new Vector3(float.MaxValue);
            var bmax = new Vector3(float.MinValue);
            foreach (var q in pocket.Positions)
            {
                bmin = Vector3.Min(bmin, q);
                bmax = Vector3.Max(bmax, q);
            }
            var votes = new List<(int Vertex, DrapedPiece Host, Vector2 At)>();
            for (var v = 0; v < pocket.Mesh.VertexCount; v++)
            {
                var p = pocket.Positions[v];
                (DrapedPiece Host, int Tri, Vector3 Bary, float D)? best = null;
                foreach (var h in hosts)
                {
                    var idx = h.Indices;
                    for (var t = 0; t < idx.Length; t += 3)
                    {
                        var (q, bary) = ClosestOnTriangle(p, h.Positions[idx[t]], h.Positions[idx[t + 1]], h.Positions[idx[t + 2]]);
                        var d = Vector3.DistanceSquared(p, q);
                        if (best == null || d < best.Value.D) best = (h, t, bary, d);
                    }
                }
                if (best is not { } b || b.D >= 15 * 15) continue;
                var uv = b.Host.Mesh.Uv;
                votes.Add((v, b.Host, uv[b.Host.Indices[b.Tri]] * b.Bary.X + uv[b.Host.Indices[b.Tri + 1]] * b.Bary.Y + uv[b.Host.Indices[b.Tri + 2]] * b.Bary.Z));
            }
            if (votes.Count == 0) continue;
            var groups = votes.GroupBy(x => x.Host).OrderByDescending(g => g.Count()).ToList();
            var fits = groups.Where(g => g == groups[0] || g.Count() >= Math.Max(6, votes.Count / 5))
                .ToDictionary(g => g.Key, g => FitRigid(g.Select(x => (pocket.Mesh.Uv[x.Vertex], x.At)).ToList()));
            foreach (var (v, voted, _) in votes)
            {
                var host = fits.ContainsKey(voted) ? voted : groups[0].Key;
                var p = pocket.Positions[v];
                // a flap lies on its pocket: one more layer for each pocket piece already under this point
                var under = placed.Count(b => p.X > b.Min.X - 0.5f && p.X < b.Max.X + 0.5f && p.Y > b.Min.Y - 0.5f && p.Y < b.Max.Y + 0.5f && p.Z > b.Min.Z - 3 && p.Z < b.Max.Z + 3);
                var (tri, bary) = Find(host.Mesh.Uv, host.Indices, fits[host](pocket.Mesh.Uv[v]));
                result.Add(new PocketBinding(pocket, v, host, tri, bary, 0.45f + 0.4f * under));
            }
            placed.Add((bmin, bmax));
        }
        return result;
    }

    /// <summary>Rotation (with a mirror image if that fits better) and shift that bring the first points onto the second.</summary>
    private static Func<Vector2, Vector2> FitRigid(List<(Vector2 From, Vector2 To)> pairs)
    {
        var from = pairs.Aggregate(Vector2.Zero, (s, x) => s + x.From) / pairs.Count;
        var to = pairs.Aggregate(Vector2.Zero, (s, x) => s + x.To) / pairs.Count;
        (Vector2 R, bool Mirror, float Score) best = (Vector2.UnitX, false, float.MinValue);
        foreach (var mirror in new[] { false, true })
        {
            float dot = 0, cross = 0;
            foreach (var (f, t) in pairs)
            {
                var a = f - from;
                if (mirror) a.X = -a.X;
                var b = t - to;
                dot += Vector2.Dot(a, b);
                cross += a.X * b.Y - a.Y * b.X;
            }
            var l = MathF.Sqrt(dot * dot + cross * cross);
            if (l > best.Score && l > 1e-6f) best = (new Vector2(dot, cross) / l, mirror, l);
        }
        var (r, flip, _) = best;
        return p =>
        {
            var a = p - from;
            if (flip) a.X = -a.X;
            return to + new Vector2(a.X * r.X - a.Y * r.Y, a.X * r.Y + a.Y * r.X);
        };
    }

    private void UpdatePockets(List<PocketBinding> bindings)
    {
        var normals = bindings.Select(b => b.Host).Distinct().ToDictionary(h => h, h => h.Normals);
        foreach (var b in bindings)
        {
            int i0 = b.Host.Indices[b.Tri], i1 = b.Host.Indices[b.Tri + 1], i2 = b.Host.Indices[b.Tri + 2];
            var (p, n) = (b.Host.Positions, normals[b.Host]);
            var normal = n[i0] * b.Bary.X + n[i1] * b.Bary.Y + n[i2] * b.Bary.Z;
            normal = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : Vector3.UnitZ;
            b.Pocket.Positions[b.Vertex] = p[i0] * b.Bary.X + p[i1] * b.Bary.Y + p[i2] * b.Bary.Z + normal * b.Lift;
        }
    }

    // ================================================================== shading

    /// <summary>Pairs of vertices on both sides of a fabric fold line: the cloth is one piece there.</summary>
    private readonly List<(int A, int B)> _foldPairs = [];

    private void UpdateNormals(List<PocketBinding> pockets)
    {
        foreach (var p in _pieces) p.Normals = ComputeNormals(p);
        foreach (var (a, b) in _foldPairs)
        {
            var (pa, pb) = (_pieces[_particlePiece[a]], _pieces[_particlePiece[b]]);
            var n = pa.Normals[a - pa.Offset] + pb.Normals[b - pb.Offset];
            if (n.LengthSquared() < 1e-8f) continue;
            pa.Normals[a - pa.Offset] = pb.Normals[b - pb.Offset] = Vector3.Normalize(n);
        }
        foreach (var p in _pieces)
            foreach (var (a, b) in p.Mesh.Darts.SelectMany(d => d).Where(d => d.A != d.B))
            {
                // a pressed dart: the cloth runs on across it
                var n = p.Normals[a] + p.Normals[b];
                if (n.LengthSquared() > 1e-8f) p.Normals[a] = p.Normals[b] = Vector3.Normalize(n);
            }
        UpdatePockets(pockets);
        foreach (var p in pockets.Select(b => b.Pocket).Distinct()) p.Normals = ComputeNormals(p);
    }
}
