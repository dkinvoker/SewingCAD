using System.Diagnostics;
using System.Numerics;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Drape;

public sealed class DrapeOptions
{
    /// <summary>Target edge length of the cloth mesh in cm.</summary>
    public double Spacing { get; set; } = 1.5;
    /// <summary>Simulated frames (1/60 s each).</summary>
    public int Frames { get; set; } = 150;
    public int Substeps { get; set; } = 10;
    /// <summary>Very large garments are meshed more coarsely, so that they stay below about this many particles.</summary>
    public int MaxParticles { get; set; } = 18000;
    public CancellationToken Cancel { get; set; }
    /// <summary>Called from the simulation thread with intermediate shapes (progress 0..1).</summary>
    public Action<DrapeResult, float>? Progress { get; set; }
    /// <summary>Minimum time between progress callbacks.</summary>
    public TimeSpan ProgressInterval { get; set; } = TimeSpan.FromMilliseconds(120);
}

/// <summary>One simulated piece copy: its mesh and current 3D shape.</summary>
public sealed class DrapedPiece
{
    public required PieceInstance Instance { get; init; }
    public required PieceMesh Mesh { get; init; }
    /// <summary>Triangles, oriented so that the front faces away from the body.</summary>
    public required int[] Indices { get; init; }
    public required Vector3[] Positions { get; init; }
    public Vector3[] Normals { get; set; } = [];
    internal int Offset { get; set; }
    internal bool Simulated { get; set; } = true;
    /// <summary>Layer above the body (0 = next to the body; collars, cuffs, waistbands and pockets lie on top).</summary>
    public int Layer { get; set; }

    public TriMesh ToMesh()
    {
        var m = new TriMesh { Positions = (Vector3[])Positions.Clone(), Uvs = Mesh.Uv, Indices = Indices };
        if (Normals.Length == Positions.Length) m.Normals = (Vector3[])Normals.Clone();
        else m.ComputeNormals();
        return m;
    }
}

public sealed class DrapeResult
{
    public required Mannequin Mannequin { get; init; }
    public required List<DrapedPiece> Pieces { get; init; }
    public double Milliseconds { get; set; }
    public int Particles { get; set; }
    public bool Complete { get; set; }
    /// <summary>A sewn object (bag, pillow…) standing on the floor: the mannequin is not part of the scene.</summary>
    public bool IsObject { get; init; }
    /// <summary>Handles of objects (straps), built after the simulation from the final shape.</summary>
    public List<DrapedPiece> Straps { get; } = [];
    /// <summary>Diagnostics: which edges were sewn together.</summary>
    public List<string> Log { get; } = [];
}

/// <summary>
/// Cloth simulation of a whole garment: pieces are meshed, placed around the mannequin, sewn together along their seams
/// (explicit seams plus edges that meet in the initial placement) and draped under gravity with collisions against the
/// body. Position based dynamics (XPBD, small steps): stretch resistance, soft compression (so cloth wrinkles instead
/// of shrinking), bending, seams that close gradually, friction against the body.
/// </summary>
public sealed partial class GarmentDrape
{
    private readonly Project _project;
    private readonly DrapeOptions _o;
    private EvaluatedProject _ev = null!;
    private BodyModel _body = null!;
    private Mannequin _man = null!;
    private bool _object;
    private readonly List<DrapedPiece> _pieces = [];
    private readonly List<string> _log = [];
    private static string Name(DrapedPiece p) => $"{p.Instance.Piece.Source.Name}{(p.Instance.Side > 0 ? "+" : "-")}";

    // particles
    private Vector3[] _x = [], _p = [], _v = [];
    private float[] _w = [];
    private float[] _thickness = [];
    /// <summary>Lowest height a particle may sink to (elastic waists, apron straps), NaN = free.</summary>
    private float[] _holdY = [];
    private bool _heldAtWaist;
    /// <summary>Particles of a waist that is pulled against the body all round, and how far off its surface they lie.</summary>
    private bool[] _snug = [];
    private const float WaistLift = 0.2f;

    // constraints
    private (int I, int J, float L, float Compliance)[] _stretch = [];
    private (int I, int J, float L, float Compliance)[] _bend = [];
    private readonly List<Attach> _attach = [];

    private struct Attach
    {
        public int A, B0, B1;
        public float T;
        public float Initial;
        /// <summary>Final distance (0 for seams; a little for overlapping layers held by buttons).</summary>
        public float Rest;
    }

    private GarmentDrape(Project project, DrapeOptions options)
    {
        _project = PocketOpenings.Close(WithinReach(project));
        _o = options;
    }

    /// <summary>Pieces may lie this far from the neck base and from the centre line, cm.</summary>
    public const double MaxPlacement = 300;

    /// <summary>A placement far away from the body (a slip of the pen) would only cost time.</summary>
    private static Project WithinReach(Project project)
    {
        static bool Far(Placement p) => Math.Abs(p.Top) > MaxPlacement || Math.Abs(p.Offset) > MaxPlacement;
        if (!project.Pieces.Any(p => Far(p.Placement))) return project;
        project = ProjectSerializer.Clone(project);
        foreach (var p in project.Pieces.Select(p => p.Placement))
            (p.Top, p.Offset) = (Math.Clamp(p.Top, -MaxPlacement, MaxPlacement), Math.Clamp(p.Offset, -MaxPlacement, MaxPlacement));
        return project;
    }

    /// <summary>How much coarser than wanted the mesh has to be to stay within <see cref="DrapeOptions.MaxParticles"/>.</summary>
    private double Coarser(IReadOnlyList<PieceInstance> instances)
    {
        var k = 1.0;
        for (var i = 0; i < 20; i++)
        {
            var particles = instances.Sum(x => PieceMesher.Estimate(x.Piece, _o.Spacing * k, x.Piece.Source.Placement.Folded, k));
            if (particles <= _o.MaxParticles) break;
            k *= Math.Max(1.02, Math.Sqrt(particles / _o.MaxParticles));
        }
        return k;
    }

    public static DrapeResult Simulate(Project project, DrapeOptions? options = null) => new GarmentDrape(project, options ?? new DrapeOptions()).Run();

    // ================================================================== cache

    private static readonly Dictionary<string, DrapeResult> Cache = [];

    /// <summary>Key of everything that changes the drape (geometry, materials, measurements); not colours of notions etc.</summary>
    public static string CacheKey(Project project, DrapeOptions? options = null)
    {
        var clone = ProjectSerializer.Clone(project);
        clone.Instructions = [];
        clone.Accessories = [];
        clone.Embroideries = [];
        clone.Images = [];
        clone.Underlay = null;
        clone.Description = clone.Summary = clone.Name = "";
        foreach (var m in clone.Materials)
        {
            m.Color = "";
            m.PatternColor = null;
            m.Pattern = "";
            m.Name = "";
            m.Notes = "";
        }
        foreach (var p in clone.Pieces) p.LayoutX = p.LayoutY = 0;
        clone.Preview.Background = "";
        var json = ProjectSerializer.Serialize(clone);
        var hash = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(json));
        var o = options ?? new DrapeOptions();
        return Convert.ToHexString(hash) + $"|{o.Spacing}|{o.Frames}|{o.Substeps}|{o.MaxParticles}";
    }

    /// <summary>Simulates or returns a cached result for the same garment.</summary>
    public static DrapeResult GetOrSimulate(Project project, DrapeOptions? options = null)
    {
        var key = CacheKey(project, options);
        lock (Cache)
            if (Cache.TryGetValue(key, out var r)) return r;
        var result = Simulate(project, options);
        if (!result.Complete) return result;
        lock (Cache)
        {
            if (Cache.Count > 6) Cache.Clear();
            Cache[key] = result;
        }
        return result;
    }

    public static DrapeResult? TryGetCached(Project project, DrapeOptions? options = null)
    {
        var key = CacheKey(project, options);
        lock (Cache) return Cache.TryGetValue(key, out var r) ? r : null;
    }

    public static void Store(Project project, DrapeOptions? options, DrapeResult result)
    {
        if (!result.Complete) return;
        var key = CacheKey(project, options);
        lock (Cache)
        {
            if (Cache.Count > 6) Cache.Clear();
            Cache[key] = result;
        }
    }

    // ================================================================== setup

    private DrapeResult Run()
    {
        var sw = Stopwatch.StartNew();
        _ev = ProjectEvaluator.Evaluate(_project);
        var female = _project.Preview.Mannequin == "female" || _project.Audience == "women";
        _body = new BodyModel(_ev.Values, female);
        if (!_project.IsObject && new GarmentLayout(_project, _ev, _body).ArmsClearOfSkirt() is var arms && arms > _body.ArmAngle)
            _body = new BodyModel(_ev.Values, female, arms);
        _man = Mannequin.For(_body);
        _phase.Add(("mannequin", sw.Elapsed.TotalMilliseconds));
        _object = _project.IsObject;
        var instances = _object ? ObjectLayout.BuildInstances(_project, _ev) : new GarmentLayout(_project, _ev, _body).BuildInstances();
        _phase.Add(("layout", sw.Elapsed.TotalMilliseconds));

        var coarser = Coarser(instances);
        var meshes = new Dictionary<string, PieceMesh?>();
        foreach (var inst in instances)
        {
            var key = inst.Piece.Source.Id;
            if (!meshes.TryGetValue(key, out var mesh))
            {
                try
                {
                    meshes[key] = mesh = PieceMesher.Build(inst.Piece, (IsScarf(inst) ? Math.Min(0.9, _o.Spacing) : _o.Spacing) * coarser, inst.Piece.Source.Placement.Folded, coarser, _o.Cancel);
                }
                catch (OperationCanceledException)
                {
                    return new DrapeResult { Mannequin = _man, Pieces = [], IsObject = _object };
                }
            }
            if (mesh == null) continue;
            var pos = new Vector3[mesh.VertexCount];
            var nrm = new Vector3[mesh.VertexCount];
            var ok = new bool[mesh.VertexCount];
            if (IsScarf(inst)) WrapScarf(inst.Piece, mesh, pos, nrm, ok);
            for (var i = 0; i < pos.Length; i++)
            {
                if (ok[i]) continue;
                if (inst.Map(mesh.Uv[i].X, mesh.Uv[i].Y) is not { } m) continue;
                pos[i] = new Vector3((float)m.P.X, (float)m.P.Y, (float)m.P.Z);
                nrm[i] = new Vector3((float)m.N.X, (float)m.N.Y, (float)m.N.Z);
                ok[i] = true;
            }
            FillMissing(mesh, pos, ok);
            // orient triangles so that their normals agree with the outward direction of the placement
            var idx = (int[])mesh.Indices.Clone();
            double agree = 0;
            for (var t = 0; t < idx.Length; t += 3)
            {
                var fn = Vector3.Cross(pos[idx[t + 1]] - pos[idx[t]], pos[idx[t + 2]] - pos[idx[t]]);
                agree += Vector3.Dot(fn, nrm[idx[t]] + nrm[idx[t + 1]] + nrm[idx[t + 2]]);
            }
            if (agree < 0)
                for (var t = 0; t < idx.Length; t += 3)
                    (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);
            var layer = _object ? 0 : inst.Region switch
            {
                "pocket" => 2,
                "collar" or "cuff-left" or "cuff-right" or "waistband" or "hood" => 1,
                _ => 0,
            };
            _pieces.Add(new DrapedPiece { Instance = inst, Mesh = mesh, Indices = idx, Positions = pos, Layer = layer, Simulated = _object || inst.Region != "pocket" && !IsScarf(inst) });
        }

        var result = new DrapeResult { Mannequin = _man, Pieces = _pieces, IsObject = _object };
        _log.Clear();
        if (_pieces.Count == 0)
        {
            result.Complete = true;
            return result;
        }

        BuildParticles();
        _phase.Add(("particles", sw.Elapsed.TotalMilliseconds));
        HoldOverlaps();
        BuildSeams();
        SewDarts();
        BendAcrossFolds();
        if (!_object) StiffenHems();
        _phase.Add(("seams", sw.Elapsed.TotalMilliseconds));
        if (!_object) PlaceSewnOnPieces();
        _phase.Add(("place", sw.Elapsed.TotalMilliseconds));
        BuildCollisionFlags();
        for (var i = 0; i < _x.Length && !_object; i++)
        {
            if (_w[i] == 0) continue;
            var d = _man.Sample(_x[i], out var nrm);
            if (d < _thickness[i]) _x[i] += nrm * (_thickness[i] - d);
            _p[i] = _x[i];
        }
        HoldTops();
        FitWaist();
        var pockets = _object ? [] : BindPockets();
        _phase.Add(("pockets", sw.Elapsed.TotalMilliseconds));
        result.Particles = _x.Length;
        result.Log.AddRange(_log);

        var setupMs = sw.Elapsed.TotalMilliseconds;
        Solve(result, pockets);
        if (!_o.Cancel.IsCancellationRequested)
        {
            // close the remaining gaps along seams
            for (var it = 0; it < 12; it++) SolveSeams(0);
            if (!_object) PressFoldedSeams();
            if (!_object)
            {
                SmoothSeamLines();
                EvenHoodEdges();
                KeepNecklines();
                for (var it = 0; it < 30; it++) SolveSeams(0);
                LayOpenEdges();
                EvenAnkles();
            }
            if (_object) SetOnFloor();
            LayPlackets();
            ShapeCollars(final: true);
            if (Environment.GetEnvironmentVariable("DRAPEDEBUG") == "1")
                foreach (var r in _records)
                {
                    float Gap(List<int> ids) => ids.Max(i => _attach.Where(t => t.A == i).Select(t => Vector3.Distance(_x[i], Vector3.Lerp(_x[t.B0], _x[t.B1], t.T))).DefaultIfEmpty(0).Max());
                    result.Log.Add($"    gap {Name(r.A[0])} <-> {Name(r.B[0])}: {Gap(r.IdsA):0.00} {Gap(r.IdsB):0.00}");
                }
            WriteBack();
            UpdateNormals(pockets);
            if (_object) result.Straps.AddRange(ObjectStraps.Build(_project, _ev, _pieces, _o.Spacing * coarser));
            result.Complete = true;
            double Ms(long t) => t * 1000.0 / Stopwatch.Frequency;
            result.Log.Add("phases: " + string.Join(", ", _phase.Select(ph => $"{ph.Item1} {ph.Item2:0}")));
            result.Log.Add($"time: setup {setupMs:0} ms, contacts {Ms(_tContacts):0} ms, cloth {Ms(_tCloth):0} ms, seams+contacts {Ms(_tSeams):0} ms, body {Ms(_tBody):0} ms");
        }
        result.Milliseconds = sw.Elapsed.TotalMilliseconds;
        return result;
    }

    private static void FillMissing(PieceMesh mesh, Vector3[] pos, bool[] ok)
    {
        if (ok.All(o => o)) return;
        var any = Array.FindIndex(ok, o => o);
        for (var i = 0; i < pos.Length; i++)
        {
            if (ok[i]) continue;
            var best = any;
            var bd = float.MaxValue;
            for (var j = 0; j < pos.Length; j++)
            {
                if (!ok[j]) continue;
                var d = Vector2.DistanceSquared(mesh.Uv[i], mesh.Uv[j]);
                if (d < bd) { bd = d; best = j; }
            }
            if (best >= 0) pos[i] = pos[best];
        }
    }

    /// <summary>Fabric behaviour: (bending compliance, areal density g/cm²).</summary>
    /// <summary>Stretch compliance: knits give, wovens hardly; folded rib bands are stretched onto the opening.</summary>
    private static float StretchCompliance(PieceInstance inst)
    {
        var fabric = inst.Material?.Fabric ?? FabricTypes.Cotton;
        var knit = fabric is FabricTypes.Jersey or FabricTypes.Knit or FabricTypes.Fleece;
        if (knit && (inst.Piece.Source.Placement.Folded || inst.Region is "collar" or "cuff-left" or "cuff-right" or "waistband")) return 4e-4f;
        return knit ? 2e-5f : 0;
    }

    private static (float Bend, float Density) FabricParameters(Material? m)
    {
        var fabric = m?.Fabric ?? FabricTypes.Cotton;
        var (bend, gsm) = fabric switch
        {
            FabricTypes.Silk => (2.5e-2f, 70f),
            FabricTypes.Satin => (1.5e-2f, 110f),
            FabricTypes.Jersey => (1.2e-2f, 170f),
            FabricTypes.Knit => (6e-3f, 260f),
            FabricTypes.Linen => (4e-3f, 170f),
            FabricTypes.Cotton => (5e-3f, 140f),
            FabricTypes.Oxford => (3e-3f, 150f),
            FabricTypes.Flannel => (4e-3f, 190f),
            FabricTypes.Fleece => (3.5e-3f, 300f),
            FabricTypes.Wool => (2e-3f, 300f),
            FabricTypes.Tweed => (1.2e-3f, 380f),
            FabricTypes.Corduroy => (1.2e-3f, 330f),
            FabricTypes.Denim => (8e-4f, 400f),
            FabricTypes.Canvas => (6e-4f, 380f),
            FabricTypes.Leather => (4e-4f, 600f),
            _ => (5e-3f, 160f),
        };
        if (m?.Gsm is > 0 and var g) gsm = (float)g;
        return (bend, gsm / 10000f);
    }

    private void BuildParticles()
    {
        var n = 0;
        foreach (var p in _pieces)
        {
            p.Offset = n;
            n += p.Mesh.VertexCount;
        }
        _x = new Vector3[n];
        _p = new Vector3[n];
        _v = new Vector3[n];
        _w = new float[n];
        _thickness = new float[n];
        var mass = new float[n];
        var stretch = new List<(int, int, float, float)>();
        var bend = new List<(int, int, float, float)>();
        foreach (var piece in _pieces)
        {
            var o = piece.Offset;
            var mesh = piece.Mesh;
            var (bendC, density) = FabricParameters(piece.Instance.Material);
            // hoods are lined or cut from thick cloth, with a facing or a tunnel along the face
            if (IsWornHood(piece)) bendC /= 5;
            var stretchC = StretchCompliance(piece.Instance);
            Vector2? bandAxis = null;
            if (stretchC >= 4e-4f)
            {
                var w = mesh.Rest.Max(r => r.X) - mesh.Rest.Min(r => r.X);
                var h = mesh.Rest.Max(r => r.Y) - mesh.Rest.Min(r => r.Y);
                bandAxis = w >= h ? Vector2.UnitX : Vector2.UnitY;
            }
            for (var i = 0; i < mesh.VertexCount; i++)
            {
                _x[o + i] = piece.Positions[i];
                _thickness[o + i] = 0.45f + piece.Layer * 0.3f;
            }
            var idx = piece.Indices;
            for (var t = 0; t < idx.Length; t += 3)
            {
                var a = mesh.Rest[idx[t]];
                var b = mesh.Rest[idx[t + 1]];
                var c = mesh.Rest[idx[t + 2]];
                var area = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
                for (var k = 0; k < 3; k++) mass[o + idx[t + k]] += area * density / 3;
            }
            // unique edges, and opposite vertex pairs across each interior edge for bending
            var edgeOwner = new Dictionary<long, int>();
            for (var t = 0; t < idx.Length; t += 3)
                for (var k = 0; k < 3; k++)
                {
                    var a = idx[t + k];
                    var b = idx[t + (k + 1) % 3];
                    var opp = idx[t + (k + 2) % 3];
                    var key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (edgeOwner.TryGetValue(key, out var other))
                    {
                        var r = Vector2.Distance(mesh.Rest[opp], mesh.Rest[other]);
                        bend.Add((o + opp, o + other, r, bendC));
                        edgeOwner[key] = -1;
                    }
                    else
                    {
                        edgeOwner[key] = opp;
                        var c = stretchC;
                        if (bandAxis is { } ax)
                        {
                            // ribbing stretches around the body, not along its height
                            var dir = mesh.Rest[b] - mesh.Rest[a];
                            var l2 = dir.LengthSquared();
                            var cos = l2 > 1e-12f ? Vector2.Dot(dir, ax) / MathF.Sqrt(l2) : 0;
                            c = stretchC * cos * cos;
                        }
                        stretch.Add((o + a, o + b, Vector2.Distance(mesh.Rest[a], mesh.Rest[b]), c));
                    }
                }
            if (!piece.Simulated)
                for (var i = 0; i < mesh.VertexCount; i++) mass[o + i] = 0;
        }
        for (var i = 0; i < n; i++)
        {
            _w[i] = mass[i] > 0 ? 1 / mass[i] : 0;
            _p[i] = _x[i];
        }
        _stretch = stretch.Select(s => (s.Item1, s.Item2, s.Item3, s.Item4)).ToArray();
        _bend = bend.Select(s => (s.Item1, s.Item2, s.Item3, s.Item4)).ToArray();
    }

    /// <summary>The two halves of a piece cut on the fold are one cloth: it resists creasing along the fold like anywhere else.</summary>
    private void BendAcrossFolds()
    {
        var bend = new List<(int, int, float, float)>();
        foreach (var group in _foldPairs.GroupBy(f => (_pieces[PieceOf(f.A)], _pieces[PieceOf(f.B)])))
        {
            var (a, b) = group.Key;
            var pairs = group.ToList();
            if (pairs.Count < 2) continue;
            var onFold = pairs.Select(f => f.A - a.Offset).ToHashSet();
            var p0 = a.Mesh.Rest[pairs[0].A - a.Offset];
            var line = a.Mesh.Rest[pairs[^1].A - a.Offset] - p0;
            if (line.LengthSquared() < 1e-6f) continue;
            line = Vector2.Normalize(line);
            var (compliance, _) = FabricParameters(a.Instance.Material);
            var idx = a.Mesh.Indices;
            var near = new HashSet<int>();
            for (var t = 0; t < idx.Length; t += 3)
                if (onFold.Contains(idx[t]) || onFold.Contains(idx[t + 1]) || onFold.Contains(idx[t + 2]))
                    for (var k = 0; k < 3; k++)
                        if (!onFold.Contains(idx[t + k])) near.Add(idx[t + k]);
            // both copies share one mesh: a place on one half and the same place on the other are mirror images
            foreach (var v in near)
            {
                var d = a.Mesh.Rest[v] - p0;
                bend.Add((a.Offset + v, b.Offset + v, 2 * MathF.Abs(d.X * line.Y - d.Y * line.X), compliance));
            }
        }
        _bend = [.. _bend, .. bend];
    }

    /// <summary>
    /// Hems, necklines and other free edges are turned under, faced or bound, so they run in an even line also past the
    /// seams that end there instead of crumpling at the corners.
    /// </summary>
    private void StiffenHems()
    {
        const float compliance = 1e-3f;
        // the chord of an arc: an edge may still curve round an ankle, only sharper bends are resisted
        static float Curved(float length) => length * Math.Max(0.8f, 1 - length * length / (24 * 5 * 5));
        var bend = new List<(int, int, float, float)>();
        var free = _pieces.Where(p => p.Simulated)
            .SelectMany(p => Enumerable.Range(0, p.Mesh.EdgeVertices.Length).Select(e => new EdgeRef(p, e)))
            .Where(e => !e.IsFold && !_sewn.Contains(e) && !HangsDown(e)).ToList();
        // the long side of a cape or a scarf falls freely
        static bool HangsDown(EdgeRef e)
        {
            var d = e.P.Mesh.Rest[e.P.Mesh.EdgeVertices[e.E][^1]] - e.P.Mesh.Rest[e.P.Mesh.EdgeVertices[e.E][0]];
            return e.Length > 30 && MathF.Abs(d.Y) > 2 * MathF.Abs(d.X);
        }
        foreach (var e in free)
        {
            var v = e.P.Mesh.EdgeVertices[e.E];
            var hood = IsWornHood(e.P);
            foreach (var step in hood ? new[] { 2, 4, 8 } : [2, 4])
                for (var k = 0; k + step < v.Length; k++)
                    bend.Add((e.P.Offset + v[k], e.P.Offset + v[k + step], Curved(Vector2.Distance(e.P.Mesh.Rest[v[k]], e.P.Mesh.Rest[v[k + step]])), hood ? compliance / 4 : compliance));
        }
        foreach (var p in _pieces.Where(p => p.Simulated && IsWornHood(p))) BodyOf(p, bend);
        // where a seam or a fold ends at the edge, the line goes on over the next piece
        for (var i = 0; i < free.Count; i++)
            for (var j = i + 1; j < free.Count; j++)
                foreach (var a0 in new[] { true, false })
                    foreach (var b0 in new[] { true, false })
                    {
                        var (a, b) = (free[i], free[j]);
                        if (a.P == b.P || a.P.Layer != b.P.Layer || Find(a0 ? a.Start : a.End) != Find(b0 ? b.Start : b.End)) continue;
                        // angle between the two edges with both pieces laid flat, side by side
                        var angle = Math.Min(MathF.PI, 2 * MathF.PI - MathF.Acos(Math.Clamp(CornerCos(a, a0), -1, 1)) - MathF.Acos(Math.Clamp(CornerCos(b, b0), -1, 1)));
                        if (angle < 2) continue;
                        var va = a.P.Mesh.EdgeVertices[a.E];
                        var vb = b.P.Mesh.EdgeVertices[b.E];
                        for (var k = 1; k <= 3 && k < va.Length && k < vb.Length; k++)
                        {
                            var (ia, ib) = (a0 ? va[k] : va[^(k + 1)], b0 ? vb[k] : vb[^(k + 1)]);
                            var la = Vector2.Distance(a.P.Mesh.Rest[ia], a.P.Mesh.Rest[a0 ? va[0] : va[^1]]);
                            var lb = Vector2.Distance(b.P.Mesh.Rest[ib], b.P.Mesh.Rest[b0 ? vb[0] : vb[^1]]);
                            bend.Add((a.P.Offset + ia, b.P.Offset + ib, Curved(MathF.Sqrt(Math.Max(0, la * la + lb * lb - 2 * la * lb * MathF.Cos(angle)))), compliance));
                        }
                    }
        _bend = [.. _bend, .. bend];
    }

    /// <summary>A hood on the head. Lying on the back it must stay soft, or it would stand off like a shelf.</summary>
    private bool IsWornHood(DrapedPiece p) => p.Instance.Region == "hood" && !_project.Preview.HoodDown;

    /// <summary>A hood has body: it lies in a few large folds, not in creases smaller than a hand is wide.</summary>
    private static void BodyOf(DrapedPiece p, List<(int, int, float, float)> bend)
    {
        const float span = 5.5f;
        const float compliance = 2.5e-3f;
        var rest = p.Mesh.Rest;
        for (var i = 0; i < rest.Length; i++)
            for (var k = 0; k < 6; k++)
            {
                var (sin, cos) = MathF.SinCos(k * MathF.PI / 6);
                var at = rest[i] + new Vector2(cos, sin) * span;
                var (best, near) = (-1, 0.6f);
                for (var j = 0; j < rest.Length; j++)
                    if (Vector2.DistanceSquared(rest[j], at) is var d && d < near) (best, near) = (j, d);
                if (best >= 0) bend.Add((p.Offset + i, p.Offset + best, Vector2.Distance(rest[i], rest[best]) * 0.93f, compliance));
            }
    }

    private int PieceOf(int particle) => _pieces.FindLastIndex(p => p.Offset <= particle);

    // ================================================================== seams

    private readonly record struct EdgeRef(DrapedPiece P, int E)
    {
        public int Start => P.Offset + P.Mesh.EdgeVertices[E][0];
        public int End => P.Offset + P.Mesh.EdgeVertices[E][^1];
        public float Length => P.Mesh.EdgeArc[E][^1];
        public bool IsFold => P.Instance.Piece.Edges[E].Source.IsFold;
    }

    private int[] _uf = [];

    private sealed record SeamRecord(List<EdgeRef> A, List<EdgeRef> B, List<int> IdsA, List<float> ArcA, List<int> IdsB, List<float> ArcB, bool Closed)
    {
        public bool Rev { get; set; }
        public float Off { get; set; }
    }

    private readonly List<SeamRecord> _records = [];

    /// <summary>
    /// Bands, cuffs, collars and waistbands start as a continuation of the edge they are sewn to (a neckband stands up
    /// from the neckline, a cuff continues the sleeve), which is much closer to the result than a generic wrap.
    /// </summary>
    private void PlaceSewnOnPieces()
    {
        var adj = new List<int>[_x.Length];
        foreach (var p in _pieces)
            for (var t = 0; t < p.Indices.Length; t += 3)
                for (var k = 0; k < 3; k++)
                {
                    var a = p.Offset + p.Indices[t + k];
                    var b = p.Offset + p.Indices[t + (k + 1) % 3];
                    (adj[a] ??= []).Add(b);
                    (adj[b] ??= []).Add(a);
                }
        var placed = new HashSet<DrapedPiece>();
        var normals = new Vector3[_x.Length];
        foreach (var p in _pieces)
        {
            var n = ComputeNormals(p);
            Array.Copy(n, 0, normals, p.Offset, n.Length);
        }
        // a hood keeps its place over the head (the mapper already wraps it there)
        var todo = _pieces.Where(p => p.Simulated && p.Layer == 1 && p.Instance.Region != "hood").ToList();
        // place pieces whose partner is already placed first (stand before collar)
        for (var pass = 0; pass < 3; pass++)
        foreach (var piece in todo.ToList())
        {
            // wait until pieces it is sewn to on the same level are placed (a stand before its collar)
            if (pass < 2 && _records.Any(r =>
                    r.A.All(e => e.P == piece) && r.B.Any(e => e.P != piece && e.P.Layer >= 1 && todo.Contains(e.P)) ||
                    r.B.All(e => e.P == piece) && r.A.Any(e => e.P != piece && e.P.Layer >= 1 && todo.Contains(e.P))))
            {
                // two pieces waiting for each other: the one sewn to the body goes first
                var sewnToBody = _records.Any(r => r.A.All(e => e.P == piece) && r.B.All(e => e.P.Layer == 0) || r.B.All(e => e.P == piece) && r.A.All(e => e.P.Layer == 0));
                if (!sewnToBody) continue;
            }
            // the longest seam between this piece and pieces below it (or already placed)
            SeamRecord? best = null;
            var swap = false;
            foreach (var r in _records)
            {
                foreach (var flip in new[] { false, true })
                {
                    var mine = flip ? r.B : r.A;
                    var other = flip ? r.A : r.B;
                    if (!mine.All(e => e.P == piece)) continue;
                    if (!other.All(e => e.P != piece && (e.P.Layer < piece.Layer || placed.Contains(e.P)))) continue;
                    if (best == null || (flip ? r.ArcB[^1] : r.ArcA[^1]) > (swap ? best.ArcB[^1] : best.ArcA[^1]))
                    {
                        best = r;
                        swap = flip;
                    }
                }
            }
            if (best == null) continue;
            todo.Remove(piece);
            var ids = swap ? best.IdsB : best.IdsA;
            var arc = swap ? best.ArcB : best.ArcA;
            var oIds = swap ? best.IdsA : best.IdsB;
            var oArc = swap ? best.ArcA : best.ArcB;
            var la = Math.Max(1e-3f, arc[^1]);
            var lb = Math.Max(1e-3f, oArc[^1]);
            // a collar sewn onto a stand (another collar piece) rises a little and then falls over it
            var partnerLayer = (swap ? best.A : best.B).Max(e => e.P.Layer);
            var height = piece.Mesh.Rest.Max(r => r.Y) - piece.Mesh.Rest.Min(r => r.Y);
            var onStand = (swap ? best.A : best.B).All(e => e.P.Instance.Region == "collar");
            var rolls = piece.Instance.Region == "collar" && (onStand || height > 5);
            if (onStand && rolls) piece.Layer = partnerLayer + 1;
            // a band or cuff that continues the surface (rather than folding over it) collides like the piece it extends
            else if (!rolls) piece.Layer = partnerLayer;
            var roll = onStand ? 0.9f : 2.6f;
            var rest = ids.Select(i => piece.Mesh.Rest[i - piece.Offset]).ToList();
            var shape = piece.Instance.Region == "collar" && !piece.Instance.Piece.Source.Placement.Folded ? new CollarPlace[piece.Mesh.VertexCount] : null;
            var below = new Vector3[piece.Mesh.VertexCount];
            for (var v = 0; v < piece.Mesh.VertexCount; v++)
            {
                var q = piece.Mesh.Rest[v];
                // project onto the sewn edge in the flat piece
                var bestD = float.MaxValue;
                float bestS = 0, past = 0;
                for (var k = 0; k + 1 < rest.Count; k++)
                {
                    var ab = rest[k + 1] - rest[k];
                    var l2 = ab.LengthSquared();
                    var t = l2 < 1e-10f ? 0 : Math.Clamp(Vector2.Dot(q - rest[k], ab) / l2, 0, 1);
                    var d = Vector2.Distance(q, rest[k] + ab * t);
                    if (d < bestD)
                    {
                        bestD = d;
                        bestS = arc[k] + (arc[k + 1] - arc[k]) * t;
                    }
                }
                var u = bestS / la;
                var ub = swap ? InverseU(u, best.Rev, best.Off, best.Closed) : MapU(u, best.Rev, best.Off, best.Closed);
                var (b0, b1, tt) = Locate(oIds, oArc, ub * lb);
                if (shape != null)
                {
                    // the point of a collar reaches past the end of the edge it is sewn to
                    for (var side = 0; side < 2 && past == 0; side++)
                    {
                        var (tip, before) = side == 0 ? (rest[0], rest[Math.Min(3, rest.Count - 1)]) : (rest[^1], rest[Math.Max(0, rest.Count - 4)]);
                        if (Vector2.DistanceSquared(tip, before) < 1e-6f) continue;
                        var beyond = Vector2.Normalize(tip - before);
                        if (Vector2.Dot(q - tip, beyond) is > 0.01f and var over && bestS == (side == 0 ? arc[0] : arc[^1]))
                        {
                            past = over;
                            bestD = MathF.Abs(beyond.X * (q - tip).Y - beyond.Y * (q - tip).X);
                        }
                    }
                    var inner = u + (u < 0.5f ? 0.01f : -0.01f);
                    var step = (swap ? InverseU(inner, best.Rev, best.Off, best.Closed) : MapU(inner, best.Rev, best.Off, best.Closed)) - ub;
                    if (MathF.Abs(step) > 0.5f) step = -step; // round the start of a closed neckline
                    shape[v] = new CollarPlace(ub * lb, bestD, Math.Min(bestS, la - bestS), MathF.Sign(step), past);
                }
                below[v] = normals[b0] * (1 - tt) + normals[b1] * tt;
                var basePos = Vector3.Lerp(_x[b0], _x[b1], tt);
                var tangent = _x[b1] - _x[b0];
                var dir = Outward(b0, adj) * (1 - tt) + Outward(b1, adj) * tt;
                if (tangent.LengthSquared() > 1e-8f)
                {
                    var tn = Vector3.Normalize(tangent);
                    dir -= tn * Vector3.Dot(dir, tn);
                }
                dir = dir.LengthSquared() > 1e-8f ? Vector3.Normalize(dir) : Vector3.UnitY;
                if (rolls && bestD > roll)
                {
                    var outN = Vector3.Normalize(normals[b0] * (1 - tt) + normals[b1] * tt + new Vector3(0, 1e-4f, 0));
                    var fall = Vector3.Normalize(-dir + outN * 0.45f);
                    _x[piece.Offset + v] = basePos + dir * roll + outN * 0.7f + fall * (bestD - roll);
                }
                else _x[piece.Offset + v] = basePos + dir * bestD;
            }
            if (!rolls) FaceLike(piece, below);
            if (shape != null) AddCollar(new CollarShape(piece, oIds, oArc, shape, rolls, onStand));
            placed.Add(piece);
            _log.Add($"placed {Name(piece)} along its seam");
        }
        for (var i = 0; i < _x.Length; i++) _p[i] = _x[i];
        for (var k = 0; k < _attach.Count; k++)
        {
            var at = _attach[k];
            at.Initial = Vector3.Distance(_x[at.A], Vector3.Lerp(_x[at.B0], _x[at.B1], at.T));
            _attach[k] = at;
        }
    }

    /// <summary>
    /// A band or cuff put on along its seam can run the other way round than in its first place: its right side has to face the way
    /// the piece below it does. Otherwise buttons and stitching on it would lie inside.
    /// </summary>
    private void FaceLike(DrapedPiece piece, Vector3[] below)
    {
        var idx = piece.Indices;
        var agree = 0f;
        for (var t = 0; t < idx.Length; t += 3)
        {
            var (a, b, c) = (piece.Offset + idx[t], piece.Offset + idx[t + 1], piece.Offset + idx[t + 2]);
            agree += Vector3.Dot(Vector3.Cross(_x[b] - _x[a], _x[c] - _x[a]), below[idx[t]] + below[idx[t + 1]] + below[idx[t + 2]]);
        }
        if (agree >= 0) return;
        for (var t = 0; t < idx.Length; t += 3) (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);
        _log.Add($"turned {Name(piece)} right side out");
    }

    /// <summary>Direction in which the surface continues beyond a boundary vertex.</summary>
    private Vector3 Outward(int v, List<int>[] adj)
    {
        if (adj[v] is not { Count: > 0 } n) return Vector3.Zero;
        var c = Vector3.Zero;
        foreach (var j in n) c += _x[j];
        c /= n.Count;
        var d = _x[v] - c;
        return d.LengthSquared() > 1e-10f ? Vector3.Normalize(d) : Vector3.Zero;
    }
    private readonly HashSet<EdgeRef> _sewn = [];

    private int Find(int x)
    {
        while (_uf[x] != x)
        {
            _uf[x] = _uf[_uf[x]];
            x = _uf[x];
        }
        return x;
    }

    private void Union(int a, int b)
    {
        a = Find(a);
        b = Find(b);
        if (a != b) _uf[a] = b;
    }

    private string Name(EdgeRef r) => $"{Name(r.P)}[{r.E}]";

    /// <summary>
    /// Works out which edges are sewn together: the project's seams (a seam to a piece cut twice or on the fold is
    /// continued around the whole opening, e.g. a neckband around the front and back neckline), fold edges of halves,
    /// edges whose both ends meet sewn corners ("zipping"), and finally edges that touch in the initial placement.
    /// </summary>
    private void BuildSeams()
    {
        _uf = Enumerable.Range(0, _x.Length).ToArray();
        _sewn.Clear();
        _records.Clear();
        var sim = _pieces.Where(p => p.Simulated).ToList();
        var allEdges = sim.SelectMany(p => Enumerable.Range(0, p.Mesh.EdgeVertices.Length).Select(e => new EdgeRef(p, e))).ToList();

        // 1. halves cut on the fold are joined along the fold
        foreach (var a in sim.Where(p => p.Instance.Side > 0))
        {
            var b = sim.FirstOrDefault(p => p != a && p.Instance.Piece == a.Instance.Piece && p.Instance.Side < 0);
            if (b == null) continue;
            for (var e = 0; e < a.Instance.Piece.Edges.Count; e++)
                if (a.Instance.Piece.Edges[e].Source.IsFold)
                    SewChains([new EdgeRef(a, e)], [new EdgeRef(b, e)], "fold");
        }

        // 2. the project's seams: matching copies first, then seams between a single piece and a pair
        var oneToOne = new List<(List<EdgeRef> A, List<EdgeRef> B, int? Side, string Name)>();
        var spread = new List<(List<EdgeRef> A, List<EdgeRef> B, int? Side, string Name)>();
        foreach (var seam in _project.Seams)
        {
            if (seam.MoreA is { Count: > 0 } || seam.MoreB is { Count: > 0 })
            {
                // several edges per side: once for each half of the garment when every edge has a left and a right copy,
                // otherwise all copies together (a band around the whole opening)
                List<EdgeRef> Copies((string Piece, int Edge) e) =>
                    sim.Where(p => p.Instance.Piece.Source.Id == e.Piece && e.Edge >= 0 && e.Edge < p.Mesh.EdgeVertices.Length).Select(p => new EdgeRef(p, e.Edge)).ToList();
                var sideA = seam.SideA().Select(Copies).Where(l => l.Count > 0).ToList();
                var sideB = seam.SideB().Select(Copies).Where(l => l.Count > 0).ToList();
                if (sideA.Count == 0 || sideB.Count == 0) continue;
                bool Paired(List<EdgeRef> l) => l.Any(e => e.P.Instance.Side > 0) && l.Any(e => e.P.Instance.Side < 0);
                if (sideA.Concat(sideB).All(Paired))
                {
                    foreach (var side in new[] { 1, -1 })
                    {
                        EdgeRef Of(List<EdgeRef> l) => l.First(e => Math.Sign(e.P.Instance.Side) == side);
                        oneToOne.Add((sideA.Select(Of).ToList(), sideB.Select(Of).ToList(), sideA[0].First(e => Math.Sign(e.P.Instance.Side) == side).P.Instance.Side, seam.Name));
                    }
                }
                else spread.Add((sideA.SelectMany(l => l).Distinct().ToList(), sideB.SelectMany(l => l).Distinct().ToList(), null, seam.Name));
                continue;
            }
            var listA = sim.Where(p => p.Instance.Piece.Source.Id == seam.PieceA && seam.EdgeA < p.Mesh.EdgeVertices.Length).ToList();
            var listB = sim.Where(p => p.Instance.Piece.Source.Id == seam.PieceB && seam.EdgeB < p.Mesh.EdgeVertices.Length).ToList();
            if (listA.Count == 0 || listB.Count == 0) continue;
            if (seam.PieceA == seam.PieceB && seam.EdgeA == seam.EdgeB)
            {
                // centre seam of a mirrored pair (hood, back)
                var plus = listA.FirstOrDefault(p => p.Instance.Side > 0);
                var minus = listA.FirstOrDefault(p => p.Instance.Side < 0);
                if (plus != null && minus != null) oneToOne.Add(([new EdgeRef(plus, seam.EdgeA)], [new EdgeRef(minus, seam.EdgeB)], null, seam.Name));
                continue;
            }
            if (seam.PieceA == seam.PieceB || listA.Count == listB.Count)
            {
                foreach (var a in listA)
                {
                    var b = seam.PieceA == seam.PieceB ? a : listB.FirstOrDefault(p => p.Instance.Side == a.Instance.Side) ?? listB[0];
                    oneToOne.Add(([new EdgeRef(a, seam.EdgeA)], [new EdgeRef(b, seam.EdgeB)], a.Instance.Side, seam.Name));
                }
            }
            else
                spread.Add((listA.Select(p => new EdgeRef(p, seam.EdgeA)).ToList(), listB.Select(p => new EdgeRef(p, seam.EdgeB)).ToList(), null, seam.Name));
        }
        if (_object)
        {
            // objects: exactly the seams of the project (an opening such as the top of a bag must stay open)
            foreach (var (a, b, _, name) in oneToOne) SewChains(a, b, name);
            foreach (var (a, b, _, name) in spread) SewChains(a, b, name);
            return;
        }
        foreach (var (a, b, side, name) in oneToOne)
        {
            if (a.Concat(b).Any(_sewn.Contains)) { SewChains(a, b, name); continue; }
            var (ga, gb) = Grow(a, b, allEdges, side);
            SewChains(ga, gb, name);
        }
        Zip(allEdges);
        Touch(allEdges, 0);
        foreach (var (a, b, side, name) in spread)
        {
            var freeA = a.Where(e => !_sewn.Contains(e)).ToList();
            var freeB = b.Where(e => !_sewn.Contains(e)).ToList();
            // the same seam entered twice: nothing is left to sew
            if (freeA.Count == 0 || freeB.Count == 0) continue;
            var (ga, gb) = Grow(freeA, freeB, allEdges, side);
            SewChains(ga, gb, name);
        }
        Zip(allEdges);
        SewOrphans(allEdges);
        CloseBands();

        // 3. edges that touch in the initial placement
        Touch(allEdges, null);
    }

    /// <summary>Edges that touch in the initial placement are sewn.</summary>
    private void Touch(List<EdgeRef> allEdges, int? maxLayer)
    {
        foreach (var x in allEdges)
        foreach (var y in allEdges)
        {
            if (maxLayer is { } ml && (x.P.Layer > ml || y.P.Layer > ml)) continue;
            if (x == y || _sewn.Contains(x) || _sewn.Contains(y) || x.IsFold || y.IsFold) continue;
            // the two copies of a mirrored piece only meet along the same edge (centre front / back seams);
            // other contacts are overlaps (button stands)
            if (x.P != y.P && x.P.Instance.Piece == y.P.Instance.Piece && (x.E != y.E || _overlapping.Contains(x.P.Instance.Piece.Source.Id))) continue;
            // pieces already sewn to each other (a collar to its stand) do not get extra seams from touching
            if (x.P != y.P && _records.Any(r => r.A.Any(e => e.P == x.P) && r.B.Any(e => e.P == y.P) || r.A.Any(e => e.P == y.P) && r.B.Any(e => e.P == x.P))) continue;
            if (x.P == y.P)
            {
                if (Adjacent(x.P, x.E, y.E)) continue;
                // two edges of the same piece that are close in the flat pattern too (a folded band) are not a seam
                var mx = x.P.Mesh.Rest[x.P.Mesh.EdgeVertices[x.E][x.P.Mesh.EdgeVertices[x.E].Length / 2]];
                var my = y.P.Mesh.Rest[y.P.Mesh.EdgeVertices[y.E][y.P.Mesh.EdgeVertices[y.E].Length / 2]];
                if (Vector2.Distance(mx, my) < 8) continue;
            }
            var cov = Coverage(x.P, x.E, y.P, y.E, 2.2f);
            if (cov < 0.6f || ClosesOpening(x, [y])) continue;
            SewChains([x], [y], $"touch {cov:0.00}");
        }
    }

    private static bool Adjacent(DrapedPiece p, int e1, int e2)
    {
        var n = p.Mesh.EdgeVertices.Length;
        return (e1 + 1) % n == e2 || (e2 + 1) % n == e1;
    }

    /// <summary>
    /// Two free edges of different body pieces that meet at both ends form an opening (an armhole without a sleeve, a side
    /// slit) and stay apart, unless one of them carries on in a straight line from an edge that is already sewn: then the
    /// seam was only listed in part (the upper half of a side seam or an inseam).
    /// </summary>
    private bool ClosesOpening(EdgeRef x, List<EdgeRef> y)
    {
        static bool Body(EdgeRef e) => e.P.Layer == 0 && !e.P.Instance.Region.StartsWith("sleeve", StringComparison.Ordinal);
        if (!Body(x) || !y.All(Body) || y.Any(e => e.P.Instance.Piece == x.P.Instance.Piece)) return false;
        int s = Find(x.Start), t = Find(x.End);
        var corners = y.SelectMany(e => new[] { Find(e.Start), Find(e.End) }).ToHashSet();
        if (s == t || !corners.Contains(s) || !corners.Contains(t)) return false;
        bool Continues(EdgeRef e, bool atStart)
        {
            var corner = Find(atStart ? e.Start : e.End);
            var n = e.P.Mesh.EdgeVertices.Length;
            return (corner == s || corner == t) && _sewn.Contains(new EdgeRef(e.P, (e.E + (atStart ? n - 1 : 1)) % n)) && CornerCos(e, atStart) >= 0.75f;
        }
        return !y.Append(x).Any(e => Continues(e, true) || Continues(e, false));
    }

    /// <summary>
    /// A waistband, cuff or neckband that goes all the way round a closed opening is itself closed: its two short ends,
    /// which a button, a hook or a seam holds together, meet instead of gaping.
    /// </summary>
    private void CloseBands()
    {
        foreach (var r in _records.ToList())
            foreach (var (band, opening) in new[] { (r.A, r.B), (r.B, r.A) })
            {
                if (band.Count != 1 || band[0].P is not { Layer: 1 } piece || piece.Instance.Region == "hood" || opening.Any(e => e.P == piece)) continue;
                var n = piece.Mesh.EdgeVertices.Length;
                var before = new EdgeRef(piece, (band[0].E + n - 1) % n);
                var after = new EdgeRef(piece, (band[0].E + 1) % n);
                if (n < 4 || before == after || before.IsFold || after.IsFold || _sewn.Contains(before) || _sewn.Contains(after)) continue;
                if (Math.Max(before.Length, after.Length) > 1.3f * Math.Min(before.Length, after.Length) || !Chain(opening).Closed) continue;
                SewChains([before], [after], "band ends");
            }
    }

    /// <summary>Free edges whose ends both meet already sewn corners are sewn to each other (e.g. the back of a sleeve cap
    /// to the back armhole when only the front was listed).</summary>
    private void Zip(List<EdgeRef> all)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            var free = all.Where(e => !_sewn.Contains(e) && !e.IsFold).ToList();
            // candidate partners: single free edges and pairs of free edges meeting at a corner
            var candidates = free.Select(e => new List<EdgeRef> { e }).ToList();
            foreach (var e1 in free)
            foreach (var e2 in free)
            {
                if (e1 == e2 || e1.P == e2.P && !Adjacent(e1.P, e1.E, e2.E) || e1.GetHashCode() > e2.GetHashCode()) continue;
                var shared = Find(e1.End) == Find(e2.Start) || Find(e1.End) == Find(e2.End) || Find(e1.Start) == Find(e2.Start) || Find(e1.Start) == Find(e2.End);
                if (shared) candidates.Add([e1, e2]);
            }
            var info = candidates.Select(c =>
            {
                var (ids, arc, _) = Chain(c);
                var k = Math.Min(ids.Count - 1, 2);
                return (Edges: c, S: Find(ids[0]), E: Find(ids[^1]), First: ids[0], Last: ids[^1], FirstNext: ids[k], LastNext: ids[ids.Count - 1 - k], Len: arc[^1], Mid: PointOn(ids, arc, arc[^1] / 2));
            }).ToList();
            foreach (var x in free)
            {
                if (_sewn.Contains(x)) continue;
                List<EdgeRef>? best = null;
                var bestScore = float.MaxValue;
                int xs = Find(x.Start), xe = Find(x.End);
                foreach (var y in info)
                {
                    if (y.Edges.Contains(x) || y.Edges.Any(_sewn.Contains) || y.Edges.Any(e => e.P == x.P && Adjacent(x.P, x.E, e.E))) continue;
                    var both = xs == y.S && xe == y.E || xs == y.E && xe == y.S;
                    var one = xs == y.S || xs == y.E || xe == y.S || xe == y.E;
                    if (!one) continue;
                    var ratio = x.Length / Math.Max(1e-3f, y.Len);
                    if (ratio < 0.7f || ratio > 1.43f) continue;
                    if (both && ClosesOpening(x, y.Edges)) continue;
                    // the edges must run along each other, not around an opening
                    var midDist = Vector3.Distance(Mid(x), y.Mid);
                    if (midDist > (both ? 0.8f : 0.4f) * Math.Max(x.Length, y.Len) + 1) continue;
                    // at a shared corner the two edges must leave in the same direction (a seam), not apart (the two
                    // halves of an armhole or a hem meeting at a side seam)
                    var diverge = false;
                    foreach (var (xc, xn) in new[] { (x.Start, Second(x, true)), (x.End, Second(x, false)) })
                    foreach (var (yc, yn) in new[] { (y.First, y.FirstNext), (y.Last, y.LastNext) })
                    {
                        if (Find(xc) != Find(yc)) continue;
                        // a seam continued through a smooth point of x (the knee of an inseam) may end at corners that are
                        // joined only through other seams and still lie apart: their directions say nothing
                        if (Vector3.DistanceSquared(_x[xc], _x[yc]) > 9 && CornerCos(x, xc != x.Start) >= 0.75f) continue;
                        var d1 = _x[xn] - _x[xc];
                        var d2 = _x[yn] - _x[yc];
                        if (d1.LengthSquared() < 1e-8f || d2.LengthSquared() < 1e-8f) continue;
                        if (Vector3.Dot(Vector3.Normalize(d1), Vector3.Normalize(d2)) < 0.2f) diverge = true;
                    }
                    if (diverge) continue;
                    if (!both)
                    {
                        // a seam continues past a smooth outline point (the knee point of an inseam) but ends at a sharp
                        // corner (the crotch point): never hinge a guess on a sharp corner of x alone
                        var atStart = xs == y.S || xs == y.E;
                        var smooth = CornerCos(x, atStart) >= 0.75f;
                        if (!smooth) continue;
                        // the loose ends must be close as well (a continued seam may still be spread apart by the layout)
                        var xl = atStart ? x.End : x.Start;
                        var yl = y.S == xs || y.S == xe ? y.Last : y.First;
                        if (Vector3.Distance(_x[xl], _x[yl]) > Math.Max(5, 0.4f * Math.Max(x.Length, y.Len))) continue;
                    }
                    var score = midDist + (both ? 0 : 3) + (y.Edges.Count - 1) * 2;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = y.Edges;
                    }
                }
                if (best != null)
                {
                    SewChains([x], best, "zip");
                    changed = true;
                    break;
                }
            }
        }
    }

    /// <summary>Bands and cuffs without any seam are sewn to the nearest free opening.</summary>
    private void SewOrphans(List<EdgeRef> all)
    {
        foreach (var piece in _pieces.Where(p => p.Simulated && p.Layer >= 1 && p.Instance.Region != "hood"))
        {
            if (all.Any(e => e.P == piece && _sewn.Contains(e))) continue;
            (List<EdgeRef> A, List<EdgeRef> B, float Score)? best = null;
            foreach (var e in all.Where(e => e.P == piece && !e.IsFold))
            foreach (var f in all.Where(f => f.P.Layer == 0 && !_sewn.Contains(f) && !f.IsFold))
            {
                // mean distance of the shorter edge to the longer one (a collar spans several neckline edges)
                var (s1, s2) = e.Length < f.Length ? (e, f) : (f, e);
                var vs = s1.P.Mesh.EdgeVertices[s1.E];
                float sum = 0;
                foreach (var v in vs) sum += Closest(s2.P, s2.P.Mesh.EdgeVertices[s2.E], _x[s1.P.Offset + v]).Dist;
                var d = sum / vs.Length;
                if (d >= 8) continue;
                var (ga, gb) = Grow([e], [f], all, null);
                float la = ga.Sum(x => x.Length), lb = gb.Sum(x => x.Length);
                // prefer the longest well matched seam: a collar goes on with its neck edge, not a short end
                var score = 0.5f * d + 20 * MathF.Abs(la - lb) / Math.Max(la, lb) - 0.08f * Math.Min(la, lb) - (Chain(gb).Closed ? 2.5f : 0) + 1.5f * (ga.Count - 1);
                if (Environment.GetEnvironmentVariable("DRAPEDEBUG") == "1") _log.Add($"    cand {string.Join("+", ga.Select(Name))} <-> {string.Join("+", gb.Select(Name))} d={d:0.0} score={score:0.00} closed={Chain(gb).Closed}");
                if (best == null || score < best.Value.Score) best = (ga, gb, score);
            }
            if (best is not { } bst) continue;
            SewChains(bst.A, bst.B, "orphan");
        }
    }

    private Vector3 Mid(EdgeRef r) => _x[r.P.Offset + r.P.Mesh.EdgeVertices[r.E][r.P.Mesh.EdgeVertices[r.E].Length / 2]];

    /// <summary>Extends both sides of a seam with free edges that continue them at sewn corners while that brings their
    /// lengths closer together (a neckband sewn to "the front" also goes around the back neckline).</summary>
    private (List<EdgeRef> A, List<EdgeRef> B) Grow(List<EdgeRef> a, List<EdgeRef> b, List<EdgeRef> all, int? side)
    {
        a = a.ToList();
        b = b.ToList();
        float Mismatch(float la, float lb) => Math.Abs(la - lb) / Math.Max(1e-3f, Math.Max(la, lb));
        while (true)
        {
            var la = a.Sum(e => e.Length);
            var lb = b.Sum(e => e.Length);
            // a closed ring (a band) wants a closed opening, whatever the length difference (ribbing is stretched)
            float Cost(List<EdgeRef> x, List<EdgeRef> y, float lx, float ly)
            {
                var m = Mismatch(lx, ly);
                // the band side (pieces lying on top) closed into a ring but the opening still open: keep growing
                var xBand = x.Max(e => e.P.Layer) > y.Max(e => e.P.Layer);
                var band = xBand ? x : y;
                var opening = xBand ? y : x;
                var openingClosed = Chain(opening).Closed;
                if (Chain(band).Closed && !openingClosed) m += 0.3f;
                // openings are loops: a band sewn to part of one usually goes all the way round
                if (openingClosed) m -= 0.1f;
                return m;
            }
            var current = Cost(a, b, la, lb);
            if (current < 0.05f) break;
            (EdgeRef E, bool ToA, float M)? best = null;
            foreach (var toA in new[] { true, false })
            {
                var set = toA ? a : b;
                var corners = set.SelectMany(e => new[] { Find(e.Start), Find(e.End) }).ToHashSet();
                foreach (var c in all)
                {
                    if (_sewn.Contains(c) || c.IsFold || a.Contains(c) || b.Contains(c)) continue;
                    if (side is { } s && c.P.Instance.Side != s) continue;
                    if (!corners.Contains(Find(c.Start)) && !corners.Contains(Find(c.End))) continue;
                    // a band is sewn along its length, not round the corner along its short end
                    if (c.P.Layer >= 1 && set.Any(e => e.P == c.P && Adjacent(c.P, e.E, c.E) && CornerCos(c, (e.E + 1) % c.P.Mesh.EdgeVertices.Length == c.E) < 0.5f)) continue;
                    var m = toA ? Cost([.. a, c], b, la + c.Length, lb) : Cost(a, [.. b, c], la, lb + c.Length);
                    m += 0.15f * Math.Max(0, 0.5f + TurnCos(set, c));
                    if (best == null || m < best.Value.M) best = (c, toA, m);
                }
            }
            if (Environment.GetEnvironmentVariable("DRAPEDEBUG") == "2") _log.Add($"    grow {string.Join("+", a.Select(Name))} <-> {string.Join("+", b.Select(Name))} cost {current:0.00} best {(best is { } bb ? Name(bb.E) + $" {bb.M:0.00}" : "-")}");
            if (best is not { } bst || bst.M > current - 0.04f) break;
            (bst.ToA ? a : b).Add(bst.E);
        }
        return (a, b);
    }

    /// <summary>Cosine of the angle between a candidate edge and the chain edge it touches, both pointing away from the
    /// shared corner: -1 = straight continuation, +1 = folding back.</summary>
    private float TurnCos(List<EdgeRef> set, EdgeRef c)
    {
        foreach (var e in set)
            foreach (var (ce, cn) in new[] { (c.Start, Second(c, true)), (c.End, Second(c, false)) })
                foreach (var (ee, en) in new[] { (e.Start, Second(e, true)), (e.End, Second(e, false)) })
                {
                    if (Find(ce) != Find(ee)) continue;
                    var d1 = _x[cn] - _x[ce];
                    var d2 = _x[en] - _x[ee];
                    if (d1.LengthSquared() < 1e-8f || d2.LengthSquared() < 1e-8f) return 0;
                    return Vector3.Dot(Vector3.Normalize(d1), Vector3.Normalize(d2));
                }
        return 0;
    }

    /// <summary>Cosine of the turn of the piece outline (rest shape) at the start or end corner of an edge: 1 = straight on.</summary>
    private static float CornerCos(EdgeRef e, bool atStart)
    {
        var ev = e.P.Mesh.EdgeVertices;
        var n = ev.Length;
        var rest = e.P.Mesh.Rest;
        var cur = ev[e.E];
        var other = ev[atStart ? (e.E - 1 + n) % n : (e.E + 1) % n];
        if (cur.Length < 2 || other.Length < 2) return 1;
        // both directions pointing away from the corner
        var k1 = Math.Min(cur.Length - 1, 2);
        var k2 = Math.Min(other.Length - 1, 2);
        var c = rest[atStart ? cur[0] : cur[^1]];
        var a = rest[atStart ? cur[k1] : cur[cur.Length - 1 - k1]];
        var b = rest[atStart ? other[other.Length - 1 - k2] : other[k2]];
        var d1 = a - c;
        var d2 = b - c;
        if (d1.LengthSquared() < 1e-8f || d2.LengthSquared() < 1e-8f) return 1;
        return -Vector2.Dot(Vector2.Normalize(d1), Vector2.Normalize(d2));
    }

    private static int Second(EdgeRef e, bool fromStart)
    {
        var v = e.P.Mesh.EdgeVertices[e.E];
        var k = Math.Min(v.Length - 1, 2);
        return e.P.Offset + (fromStart ? v[k] : v[v.Length - 1 - k]);
    }

    /// <summary>Orders edges into a chain through shared corners; returns (vertex ids, arc length) and whether it is closed.</summary>
    private (List<int> Ids, List<float> Arc, bool Closed) Chain(List<EdgeRef> edges)
    {
        var ids = new List<int>();
        var arc = new List<float>();
        if (edges.Count == 0) return (ids, arc, false);
        var left = edges.ToList();
        // start at an edge whose start corner is not shared by another edge of the set, if any
        var first = left.FirstOrDefault(e => !left.Any(o => o != e && (Find(o.End) == Find(e.Start) || Find(o.Start) == Find(e.Start))));
        var reversedFirst = false;
        if (first == default)
        {
            first = left.FirstOrDefault(e => !left.Any(o => o != e && (Find(o.End) == Find(e.End) || Find(o.Start) == Find(e.End))));
            if (first != default) reversedFirst = true;
            else first = left[0];
        }
        var cur = first;
        var rev = reversedFirst;
        float acc = 0;
        while (true)
        {
            left.Remove(cur);
            var verts = cur.P.Mesh.EdgeVertices[cur.E];
            var arcs = cur.P.Mesh.EdgeArc[cur.E];
            var len = arcs[^1];
            for (var k = 0; k < verts.Length; k++)
            {
                var kk = rev ? verts.Length - 1 - k : k;
                ids.Add(cur.P.Offset + verts[kk]);
                arc.Add(acc + (rev ? len - arcs[kk] : arcs[kk]));
            }
            acc += len;
            if (left.Count == 0) break;
            var endCorner = Find(rev ? cur.Start : cur.End);
            var next = left.FirstOrDefault(e => Find(e.Start) == endCorner || Find(e.End) == endCorner);
            if (next == default)
            {
                // not connected: continue with the nearest edge
                var endPos = _x[rev ? cur.Start : cur.End];
                next = left.MinBy(e => Math.Min(Vector3.Distance(_x[e.Start], endPos), Vector3.Distance(_x[e.End], endPos)));
                rev = Vector3.Distance(_x[next.End], endPos) < Vector3.Distance(_x[next.Start], endPos);
            }
            else rev = Find(next.End) == endCorner;
            cur = next;
        }
        var closed = edges.Count > 0 && Find(ids[0]) == Find(ids[^1]);
        return (ids, arc, closed);
    }

    private void SewChains(List<EdgeRef> a, List<EdgeRef> b, string name)
    {
        if (a.Count == 0 || b.Count == 0) return;
        _log.Add($"{name}: {string.Join(" + ", a.Select(Name))}  <->  {string.Join(" + ", b.Select(Name))}");
        foreach (var e in a.Concat(b)) _sewn.Add(e);
        var (ia, aa, ca) = Chain(a);
        var (ib, ab, cb) = Chain(b);
        if (ia.Count < 2 || ib.Count < 2) return;
        var record = new SeamRecord(a, b, ia, aa, ib, ab, ca && cb);
        _records.Add(record);
        var la = Math.Max(1e-3f, aa[^1]);
        var lb = Math.Max(1e-3f, ab[^1]);
        // a band with a drawstring opens in the middle, where the cord comes out: that place belongs at the centre front
        var drawn = DrawnAtMiddle(a) && cb ? true : DrawnAtMiddle(b) && ca;
        var closed = ca && cb || drawn;
        if (closed != record.Closed) _records[^1] = record = record with { Closed = closed };
        Vector3 PosA(float u) => PointOn(ia, aa, u * la);
        Vector3 PosB(float u) => PointOn(ib, ab, u * lb);
        // best orientation (and rotation for closed loops) in the initial placement
        var best = (Rev: false, Off: 0f, Cost: float.MaxValue);
        var offsets = closed ? 48 : 1;
        var drawnOffset = 0f;
        if (drawn)
        {
            var (ring, ringArc, total) = DrawnAtMiddle(a) ? (ib, ab, lb) : (ia, aa, la);
            var front = Enumerable.Range(0, ring.Count).MaxBy(k => _x[ring[k]].Z - MathF.Abs(_x[ring[k]].X));
            var at = ringArc[front] / total;
            // the middle of the band (0.5) meets this place of the opening
            drawnOffset = DrawnAtMiddle(a) ? at - 0.5f : 0.5f - at;
            offsets = 1;
        }
        foreach (var rev in new[] { false, true })
            for (var o = 0; o < offsets; o++)
            {
                var off = drawn ? (rev && !DrawnAtMiddle(a) ? -drawnOffset : drawnOffset) : o / (float)offsets;
                float cost = 0;
                for (var k = 0; k <= 16; k++)
                {
                    var u = k / 16f;
                    cost += Vector3.Distance(PosA(u), PosB(MapU(u, rev, off, closed)));
                }
                if (cost < best.Cost) best = (rev, off, cost);
            }
        record.Rev = best.Rev;
        record.Off = best.Off;
        if (Environment.GetEnvironmentVariable("DRAPEDEBUG") == "1") _log.Add($"    rev={best.Rev} cost={best.Cost / 17:0.0} lengths {la:0.0} / {lb:0.0}, starts {_x[ia[0]]:0.0} {_x[ib[0]]:0.0}, ends {_x[ia[^1]]:0.0} {_x[ib[^1]]:0.0}");
        for (var k = 0; k < ia.Count; k++)
        {
            var (b0, b1, t) = Locate(ib, ab, MapU(aa[k] / la, best.Rev, best.Off, closed) * lb);
            AddAttach(ia[k], b0, b1, t);
        }
        if (name == "fold" && ia.Count == ib.Count)
            for (var k = 0; k < ia.Count; k++) _foldPairs.Add((ia[k], best.Rev ? ib[^(k + 1)] : ib[k]));
        for (var k = 0; k < ib.Count; k++)
        {
            var (b0, b1, t) = Locate(ia, aa, InverseU(ab[k] / lb, best.Rev, best.Off, closed) * la);
            AddAttach(ib[k], b0, b1, t);
        }
    }

    /// <summary>True for the long edge of a waistband whose drawstring comes out near its middle.</summary>
    private bool DrawnAtMiddle(List<EdgeRef> band)
    {
        if (band.Count != 1 || band[0].P is not { Instance.Region: "waistband" } p) return false;
        var (left, width) = (p.Instance.Piece.Bounds.X, p.Instance.Piece.Bounds.Width);
        return _project.Accessories.Any(c => c.Type == AccessoryTypes.Drawstring && c.PieceId == p.Instance.Piece.Source.Id &&
            AccessoryGeometry.Positions(_project, c) is [var at, ..] && Math.Abs(at.X - left - width / 2) < width / 4);
    }

    private static float MapU(float u, bool rev, float off, bool closed)
    {
        var v = (rev ? 1 - u : u) + off;
        return closed ? v - MathF.Floor(v) : Math.Clamp(v, 0, 1);
    }

    private static float InverseU(float v, bool rev, float off, bool closed)
    {
        var u = v - off;
        if (closed) u -= MathF.Floor(u);
        u = rev ? 1 - u : u;
        return Math.Clamp(u, 0, 1);
    }

    private Vector3 PointOn(List<int> ids, List<float> arc, float s)
    {
        var (b0, b1, t) = Locate(ids, arc, s);
        return Vector3.Lerp(_x[b0], _x[b1], t);
    }

    private static (int B0, int B1, float T) Locate(List<int> ids, List<float> arc, float s)
    {
        var seg = 0;
        while (seg + 2 < arc.Count && arc[seg + 1] < s) seg++;
        var len = arc[seg + 1] - arc[seg];
        var t = len < 1e-6f ? 0 : Math.Clamp((s - arc[seg]) / len, 0, 1);
        return (ids[seg], ids[seg + 1], t);
    }

    private Vector3 X(DrapedPiece p, int v) => p.Positions[v];

    /// <summary>Fraction of the vertices of edge ea that lie within tol of edge eb (initial placement).</summary>
    private float Coverage(DrapedPiece a, int ea, DrapedPiece b, int eb, float tol)
    {
        var va = a.Mesh.EdgeVertices[ea];
        var vb = b.Mesh.EdgeVertices[eb];
        if (va.Length < 2 || vb.Length < 2) return 0;
        var hits = 0;
        var count = 0;
        for (var k = 0; k < va.Length; k++)
        {
            if (va.Length > 3 && (k == 0 || k == va.Length - 1)) continue;
            count++;
            if (Closest(b, vb, X(a, va[k])).Dist < tol) hits++;
        }
        return count == 0 ? 0 : hits / (float)count;
    }

    private (int Seg, float T, float Dist) Closest(DrapedPiece b, int[] vb, Vector3 p)
    {
        var best = (Seg: 0, T: 0f, Dist: float.MaxValue);
        for (var s = 0; s + 1 < vb.Length; s++)
        {
            var a0 = X(b, vb[s]);
            var a1 = X(b, vb[s + 1]);
            var ab = a1 - a0;
            var l2 = ab.LengthSquared();
            var t = l2 < 1e-10f ? 0 : Math.Clamp(Vector3.Dot(p - a0, ab) / l2, 0, 1);
            var d = Vector3.Distance(p, a0 + ab * t);
            if (d < best.Dist) best = (s, t, d);
        }
        return best;
    }

    /// <summary>
    /// Left and right fronts that extend past the centre line (button stands) overlap: the upper one (left front for men,
    /// right for women) is lifted a little and both are held together along the centre line, as buttons would.
    /// </summary>
    private readonly HashSet<string> _overlapping = [];

    private void HoldOverlaps()
    {
        var women = _project.Audience == "women" || _project.Preview.Mannequin == "female";
        foreach (var plus in _pieces.Where(p => p.Simulated && p.Instance.Side > 0 && p.Instance.Region is "front" or "back" && p.Instance.Piece.Source.MirroredPair))
        {
            var minus = _pieces.FirstOrDefault(p => p != plus && p.Instance.Piece == plus.Instance.Piece && p.Instance.Side < 0);
            if (minus == null) continue;
            var b = plus.Instance.Piece.Bounds;
            // the centre line is x = 0 in drafting; the piece itself (not only its seam allowance) must reach past it
            if (!(b.X + AllowanceAt(plus.Instance.Piece) < -1 && b.Right > 1.5)) continue;
            var top = women ? minus : plus;
            var mesh = plus.Mesh;
            // lift the upper copy
            for (var i = 0; i < mesh.VertexCount; i++)
            {
                if (mesh.Uv[i].X > 6) continue;
                var n = VertexNormal(top, i);
                top.Positions[i] += n * 0.5f;
                _x[top.Offset + i] = top.Positions[i];
            }
            for (var y = b.Y + 3; y < b.Bottom - 2; y += 5)
            {
                var v = -1;
                var best = float.MaxValue;
                for (var i = 0; i < mesh.VertexCount; i++)
                {
                    var d = Vector2.DistanceSquared(mesh.Uv[i], new Vector2(0, (float)y));
                    if (d < best) { best = d; v = i; }
                }
                if (v < 0 || best > 4) continue;
                var bottom = top == plus ? minus : plus;
                _attach.Add(new Attach { A = top.Offset + v, B0 = bottom.Offset + v, B1 = bottom.Offset + v, T = 0, Initial = Vector3.Distance(_x[top.Offset + v], _x[bottom.Offset + v]), Rest = 0.5f });
            }
            _plackets.Add((top, top == plus ? minus : plus, (float)-b.X - AllowanceAt(plus.Instance.Piece)));
            _overlapping.Add(plus.Instance.Piece.Source.Id);
            _log.Add($"overlap: {Name(top)} over {Name(top == plus ? minus : plus)}");
        }
    }

    /// <summary>Seam allowance of the front edge (the bounds of a piece include it, its mesh does not).</summary>
    private static float AllowanceAt(EvaluatedPiece piece) =>
        (float)(piece.SeamLine.Min(q => q.X) - piece.Bounds.X);

    private static Vector3 VertexNormal(DrapedPiece p, int v)
    {
        var n = Vector3.Zero;
        var idx = p.Indices;
        for (var t = 0; t < idx.Length; t += 3)
            if (idx[t] == v || idx[t + 1] == v || idx[t + 2] == v)
                n += Vector3.Cross(p.Positions[idx[t + 1]] - p.Positions[idx[t]], p.Positions[idx[t + 2]] - p.Positions[idx[t]]);
        return n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitZ;
    }

    // ================================================================== cloth against cloth

    private bool[] _nearSeam = [];
    private int[] _particlePiece = [];
    private readonly List<Contact> _contacts = [];

    private struct Contact
    {
        public int P;
        public int Piece;
        public int Tri;
        public float Sign;
    }

    /// <summary>+1 or -1 for the pieces of the left and the right trouser leg, 0 for all others.</summary>
    private int[] _leg = [];
    /// <summary>+1 for sleeves, -1 for fronts and backs, 0 for all others.</summary>
    private int[] _part = [];
    /// <summary>Height below which the two legs of trousers are apart.</summary>
    private float _legsApart = float.MinValue;

    private void BuildCollisionFlags()
    {
        _leg = _pieces.Select(p => p.Instance.Region.StartsWith("leg", StringComparison.Ordinal) ? p.Instance.Side : 0).ToArray();
        _part = _pieces.Select(p => _object ? 0 : p.Instance.Region is "sleeve-left" or "sleeve-right" ? 1 : p.Instance.Region is "front" or "back" ? -1 : 0).ToArray();
        _legsApart = _object ? float.MinValue : (float)_body.CrotchY - 1;
        _nearSeam = new bool[_x.Length];
        _particlePiece = new int[_x.Length];
        for (var k = 0; k < _pieces.Count; k++)
            for (var i = 0; i < _pieces[k].Mesh.VertexCount; i++) _particlePiece[_pieces[k].Offset + i] = k;
        var seam = new bool[_x.Length];
        foreach (var at in _attach)
        {
            seam[at.A] = true;
            seam[at.B0] = true;
            seam[at.B1] = true;
        }
        Array.Copy(seam, _nearSeam, seam.Length);
        foreach (var p in _pieces)
            for (var t = 0; t < p.Indices.Length; t += 3)
            {
                int a = p.Offset + p.Indices[t], b = p.Offset + p.Indices[t + 1], c = p.Offset + p.Indices[t + 2];
                if (seam[a] || seam[b] || seam[c]) _nearSeam[a] = _nearSeam[b] = _nearSeam[c] = true;
            }
    }

    /// <summary>Finds particle–triangle pairs of different pieces that are close (once per frame).</summary>
    private readonly Dictionary<long, List<int>> _grid = [];
    private Contact[] _contactSlots = [];
    private int[] _contactCount = [];

    private static long CellKey(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (uint)(z & 0x1FFFFF);

    /// <summary>Finds cloth particles close to triangles of other pieces (spatial hash of triangles, parallel queries).</summary>
    private void FindContacts()
    {
        const float cell = 2.5f;
        const float radius = 1.6f;
        const int maxPer = 6;
        bool Legs(int a, int b) => _leg[a] * _leg[b] < 0;
        foreach (var l in _grid.Values) l.Clear();
        if (_grid.Count > 200_000) _grid.Clear();
        for (var k = 0; k < _pieces.Count; k++)
        {
            var p = _pieces[k];
            if (!p.Simulated) continue;
            var idx = p.Indices;
            for (var t = 0; t < idx.Length; t += 3)
            {
                var a = _x[p.Offset + idx[t]];
                var b = _x[p.Offset + idx[t + 1]];
                var c = _x[p.Offset + idx[t + 2]];
                var min = Vector3.Min(a, Vector3.Min(b, c)) - new Vector3(radius);
                var max = Vector3.Max(a, Vector3.Max(b, c)) + new Vector3(radius);
                var code = k * 1_000_000 + t;
                for (var x = (int)MathF.Floor(min.X / cell); x <= (int)MathF.Floor(max.X / cell); x++)
                for (var y = (int)MathF.Floor(min.Y / cell); y <= (int)MathF.Floor(max.Y / cell); y++)
                for (var z = (int)MathF.Floor(min.Z / cell); z <= (int)MathF.Floor(max.Z / cell); z++)
                {
                    var key = CellKey(x, y, z);
                    if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = [];
                    list.Add(code);
                }
            }
        }
        if (_contactSlots.Length != _x.Length * maxPer)
        {
            _contactSlots = new Contact[_x.Length * maxPer];
            _contactCount = new int[_x.Length];
        }
        Parallel.For(0, _x.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
        {
            _contactCount[i] = 0;
            if (_w[i] == 0) return;
            var key = CellKey((int)MathF.Floor(_x[i].X / cell), (int)MathF.Floor(_x[i].Y / cell), (int)MathF.Floor(_x[i].Z / cell));
            if (!_grid.TryGetValue(key, out var list) || list.Count == 0) return;
            var own = _particlePiece[i];
            var ownLayer = _pieces[own].Layer;
            var found = 0;
            foreach (var code in list)
            {
                var k = code / 1_000_000;
                var t = code % 1_000_000;
                if (k == own || Legs(own, k) && _x[i].Y < _legsApart) continue;
                var p = _pieces[k];
                int ia = p.Offset + p.Indices[t], ib = p.Offset + p.Indices[t + 1], ic = p.Offset + p.Indices[t + 2];
                if (_nearSeam[i] && (_nearSeam[ia] || _nearSeam[ib] || _nearSeam[ic])) continue;
                var (q, _) = ClosestOnTriangle(_x[i], _x[ia], _x[ib], _x[ic]);
                var d = _x[i] - q;
                if (d.LengthSquared() > radius * radius) continue;
                var n = Vector3.Cross(_x[ib] - _x[ia], _x[ic] - _x[ia]);
                if (n.LengthSquared() < 1e-12f) continue;
                // layered pieces keep their order; a sleeve and the body of the garment lie outside each other (they may
                // start crossed under the arm); other pieces of the same layer keep the side they are on now
                float sign = ownLayer > p.Layer ? 1 : ownLayer < p.Layer ? -1 : _part[own] * _part[k] < 0 || Vector3.Dot(d, n) >= 0 ? 1 : -1;
                _contactSlots[i * maxPer + found] = new Contact { P = i, Piece = k, Tri = t, Sign = sign };
                if (++found >= maxPer) break;
            }
            _contactCount[i] = found;
        });
        _contacts.Clear();
        for (var i = 0; i < _x.Length; i++)
            for (var j = 0; j < _contactCount[i]; j++) _contacts.Add(_contactSlots[i * maxPer + j]);
    }

    private void SolveContacts()
    {
        const float gap = 0.25f;
        foreach (var c in _contacts)
        {
            var p = _pieces[c.Piece];
            int ia = p.Offset + p.Indices[c.Tri], ib = p.Offset + p.Indices[c.Tri + 1], ic = p.Offset + p.Indices[c.Tri + 2];
            var (q, bary) = ClosestOnTriangle(_x[c.P], _x[ia], _x[ib], _x[ic]);
            var nn = Vector3.Cross(_x[ib] - _x[ia], _x[ic] - _x[ia]);
            var l = nn.Length();
            if (l < 1e-9f) continue;
            var n = nn / l * c.Sign;
            var dist = Vector3.Dot(_x[c.P] - q, n);
            if (dist >= gap) continue;
            // only when the particle is over the triangle (not beside it)
            if (Vector3.DistanceSquared(_x[c.P] - n * dist, q) > 0.04f) continue;
            // part slowly: a deep overlap corrected at once would shoot the cloth away and wind it up into a knot
            var corr = Math.Min(gap - dist, 0.05f);
            var wp = _w[c.P];
            var wa = _w[ia] * bary.X;
            var wb = _w[ib] * bary.Y;
            var wc = _w[ic] * bary.Z;
            var wsum = wp + wa * bary.X + wb * bary.Y + wc * bary.Z;
            if (wsum <= 0) continue;
            var s = corr / wsum;
            _x[c.P] += n * (s * wp);
            _x[ia] -= n * (s * wa);
            _x[ib] -= n * (s * wb);
            _x[ic] -= n * (s * wc);
        }
    }

    private void AddAttach(int a, int b0, int b1, float t)
    {
        if (t < 0.02f) Union(a, b0);
        else if (t > 0.98f) Union(a, b1);
        if (a == b0 || a == b1) return;
        var target = Vector3.Lerp(_x[b0], _x[b1], t);
        _attach.Add(new Attach { A = a, B0 = b0, B1 = b1, T = t, Initial = Vector3.Distance(_x[a], target) });
    }

    public static (Vector3 P, Vector3 Bary) ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return (a, new Vector3(1, 0, 0));
        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return (b, new Vector3(0, 1, 0));
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            var v = d1 / (d1 - d3);
            return (a + ab * v, new Vector3(1 - v, v, 0));
        }
        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return (c, new Vector3(0, 0, 1));
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            var w = d2 / (d2 - d6);
            return (a + ac * w, new Vector3(1 - w, 0, w));
        }
        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            var w = (d4 - d3) / (d4 - d3 + (d5 - d6));
            return (b + (c - b) * w, new Vector3(0, 1 - w, w));
        }
        var denom = 1 / (va + vb + vc);
        var vv = vb * denom;
        var ww = vc * denom;
        return (a + ab * vv + ac * ww, new Vector3(1 - vv - ww, vv, ww));
    }

    // ================================================================== solver

    private long _tContacts, _tCloth, _tSeams, _tBody;
    private readonly List<(string, double)> _phase = [];

    private void Solve(DrapeResult result, List<PocketBinding> pockets)
    {
        var dt = 1f / 60 / _o.Substeps;
        // objects are shaped without gravity (a filled bag or pillow carries its own weight) and set down afterwards
        var gravity = _object ? Vector3.Zero : new Vector3(0, -981, 0);
        var closeFrames = Math.Max(1, (int)(_o.Frames * 0.35));
        var lastProgress = Stopwatch.StartNew();
        var n = _x.Length;
        if (Array.TrueForAll(_w, w => w == 0)) return;
        SplitByPiece();
        for (var frame = 0; frame < _o.Frames; frame++)
        {
            if (_o.Cancel.IsCancellationRequested) return;
            // seams close gradually during the first part of the simulation
            var seamFactor = Math.Max(0, 1 - (frame + 1) / (float)closeFrames);
            // gravity fades in while the seams are being sewn
            var g = gravity * Math.Clamp(frame / (float)closeFrames, 0.15f, 1);
            var damping = frame < closeFrames ? 0.94f : 0.985f;
            var t0 = Stopwatch.GetTimestamp();
            // contacts change slowly: search every other frame (closest points are updated every substep)
            if (frame % 2 == 0) FindContacts();
            _tContacts += Stopwatch.GetTimestamp() - t0;
            for (var s = 0; s < _o.Substeps; s++)
            {
                for (var i = 0; i < n; i++)
                {
                    if (_w[i] == 0) continue;
                    _v[i] = (_v[i] + g * dt) * damping;
                    _p[i] = _x[i];
                    _x[i] += _v[i] * dt;
                }
                var ta = Stopwatch.GetTimestamp();
                if (_object)
                {
                    // small and few pieces: sharing them out would cost more than it saves
                    foreach (var p in _parts)
                    {
                        SolveStretch(dt, p.Stretch);
                        SolveBend(dt, p.Bend);
                    }
                    SolveBend(dt, _acrossPieces);
                    Inflate(Math.Clamp((frame - closeFrames * 0.5f) / closeFrames, 0, 1));
                    foreach (var p in _parts) SolveStretch(dt, p.Stretch);
                }
                else
                {
                    Parallel.ForEach(_parts, p =>
                    {
                        SolveStretch(dt, p.Stretch);
                        SolveBend(dt, p.Bend);
                        SolveStretch(dt, p.Stretch);
                    });
                    SolveBend(dt, _acrossPieces);
                }
                var tb = Stopwatch.GetTimestamp();
                SolveSeams(seamFactor);
                SolveContacts();
                var tc = Stopwatch.GetTimestamp();
                SolveCollisions();
                var td = Stopwatch.GetTimestamp();
                _tCloth += tb - ta; _tSeams += tc - tb; _tBody += td - tc;
                var inv = 1 / dt;
                for (var i = 0; i < n; i++)
                    if (_w[i] != 0) _v[i] = (_x[i] - _p[i]) * inv;
                if (_object) RemoveRigidMotion();
            }
            if (_o.Progress != null && lastProgress.Elapsed >= _o.ProgressInterval)
            {
                lastProgress.Restart();
                ShapeCollars(final: false);
                WriteBack();
                UpdateNormals(pockets);
                _o.Progress(result, (frame + 1) / (float)_o.Frames);
            }
        }
    }

    /// <summary>
    /// Objects are shaped in the air: they keep their place and orientation while the seams close and the shape fills
    /// out, so the linear and angular momentum of the cloth is taken away (only deformation remains).
    /// </summary>
    private void RemoveRigidMotion()
    {
        double m = 0;
        var c = Vector3.Zero;
        var mv = Vector3.Zero;
        for (var i = 0; i < _x.Length; i++)
        {
            if (_w[i] == 0) continue;
            var mi = 1 / _w[i];
            m += mi;
            c += _x[i] * mi;
            mv += _v[i] * mi;
        }
        if (m <= 0) return;
        c /= (float)m;
        var vMean = mv / (float)m;
        var l = Vector3.Zero;
        float ixx = 0, iyy = 0, izz = 0, ixy = 0, ixz = 0, iyz = 0;
        for (var i = 0; i < _x.Length; i++)
        {
            if (_w[i] == 0) continue;
            var mi = 1 / _w[i];
            var r = _x[i] - c;
            l += Vector3.Cross(r, _v[i] - vMean) * mi;
            ixx += mi * (r.Y * r.Y + r.Z * r.Z);
            iyy += mi * (r.X * r.X + r.Z * r.Z);
            izz += mi * (r.X * r.X + r.Y * r.Y);
            ixy -= mi * r.X * r.Y;
            ixz -= mi * r.X * r.Z;
            iyz -= mi * r.Y * r.Z;
        }
        var inertia = new Matrix4x4(ixx, ixy, ixz, 0, ixy, iyy, iyz, 0, ixz, iyz, izz, 0, 0, 0, 0, 1);
        if (!Matrix4x4.Invert(inertia, out var invI)) return;
        var w = Vector3.TransformNormal(l, invI);
        for (var i = 0; i < _x.Length; i++)
        {
            if (_w[i] == 0) continue;
            _v[i] -= vMean + Vector3.Cross(w, _x[i] - c);
        }
    }

    /// <summary>Puts the finished object down: its lowest point on the floor, centred over the origin.</summary>
    private void SetOnFloor()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var i = 0; i < _x.Length; i++)
        {
            if (_w[i] == 0) continue;
            min = Vector3.Min(min, _x[i]);
            max = Vector3.Max(max, _x[i]);
        }
        if (min.X == float.MaxValue) return;
        var shift = new Vector3(-(min.X + max.X) / 2, 0.3f - min.Y, -(min.Z + max.Z) / 2);
        for (var i = 0; i < _x.Length; i++) _x[i] += shift;
    }

    private Vector3[] _inflateN = [];
    /// <summary>Outward push per substep at full pressure (cm).</summary>
    private const float InflateStep = 0.07f;

    /// <summary>
    /// Sewn objects are shown filled out, the way a bag is photographed with paper inside or a pillow with its insert:
    /// every particle is pushed a little along its outward normal and the stretch constraints keep the fabric taut.
    /// </summary>
    private void Inflate(float amount)
    {
        if (amount <= 0) return;
        if (_inflateN.Length != _x.Length) _inflateN = new Vector3[_x.Length];
        Array.Clear(_inflateN);
        foreach (var p in _pieces)
        {
            if (p.Instance.Region == "flat-lying") continue;
            var o = p.Offset;
            var idx = p.Indices;
            for (var t = 0; t < idx.Length; t += 3)
            {
                int a = o + idx[t], b = o + idx[t + 1], c = o + idx[t + 2];
                var n = Vector3.Cross(_x[b] - _x[a], _x[c] - _x[a]);
                _inflateN[a] += n;
                _inflateN[b] += n;
                _inflateN[c] += n;
            }
        }
        var step = InflateStep * amount;
        // pressure pushes every wall outwards but must not move the object as a whole (an open bag would fly away like
        // a rocket): the mean push is taken away again
        var sum = Vector3.Zero;
        var count = 0;
        for (var i = 0; i < _x.Length; i++)
        {
            var n = _inflateN[i];
            if (_w[i] == 0 || n == Vector3.Zero) continue;
            var l = n.Length();
            _inflateN[i] = l > 1e-9f ? n * (step / l) : Vector3.Zero;
            sum += _inflateN[i];
            count++;
        }
        var mean = count > 0 ? sum / count : Vector3.Zero;
        for (var i = 0; i < _x.Length; i++)
            if (_w[i] != 0 && _inflateN[i] != Vector3.Zero) _x[i] += _inflateN[i] - mean;
    }

    /// <summary>
    /// The constraints inside one piece touch no other piece, so the pieces are solved side by side; the few that cross a
    /// fold or a seam follow one after the other. The result does not depend on the number of threads.
    /// </summary>
    private (Range Stretch, Range Bend)[] _parts = [];
    private Range _acrossPieces;

    private void SplitByPiece()
    {
        int Owner((int I, int J, float L, float Compliance) c) => _particlePiece[c.I] == _particlePiece[c.J] ? _particlePiece[c.I] : _pieces.Count;
        // (a stable sort: within a piece the order stays)
        _stretch = [.. _stretch.OrderBy(Owner)];
        _bend = [.. _bend.OrderBy(Owner)];
        Range Of((int, int, float, float)[] list, int piece)
        {
            var from = Array.FindIndex(list, c => Owner(c) == piece);
            return from < 0 ? 0..0 : from..(Array.FindLastIndex(list, c => Owner(c) == piece) + 1);
        }
        _parts = [.. Enumerable.Range(0, _pieces.Count).Where(k => _pieces[k].Simulated).Select(k => (Of(_stretch, k), Of(_bend, k)))
            .OrderByDescending(p => p.Item1.End.Value - p.Item1.Start.Value)];
        _acrossPieces = Of(_bend, _pieces.Count);
    }

    private void SolveStretch(float dt, Range part)
    {
        var idt2 = 1 / (dt * dt);
        var compressAlpha = 2e-4f * idt2;
        for (var k = part.Start.Value; k < part.End.Value; k++)
        {
            var (i, j, rest, stretchC) = _stretch[k];
            var wi = _w[i];
            var wj = _w[j];
            var wsum = wi + wj;
            if (wsum == 0) continue;
            var d = _x[j] - _x[i];
            var len = d.Length();
            if (len < 1e-7f) continue;
            var c = len - rest;
            // fabric resists stretching strongly but buckles easily under compression
            var alpha = c < 0 ? compressAlpha : stretchC * idt2;
            var s = c / (wsum + alpha);
            var corr = d * (s / len);
            _x[i] += corr * wi;
            _x[j] -= corr * wj;
        }
    }

    private void SolveBend(float dt, Range part)
    {
        var idt2 = 1 / (dt * dt);
        for (var k = part.Start.Value; k < part.End.Value; k++)
        {
            var (i, j, rest, compliance) = _bend[k];
            var wi = _w[i];
            var wj = _w[j];
            var wsum = wi + wj;
            if (wsum == 0) continue;
            var d = _x[j] - _x[i];
            var len = d.Length();
            if (len < 1e-7f) continue;
            var c = len - rest;
            if (c > 0) continue; // only resist folding (stretch is handled by the edges)
            var s = c / (wsum + compliance * idt2);
            var corr = d * (s / len);
            _x[i] += corr * wi;
            _x[j] -= corr * wj;
        }
    }

    private void SolveSeams(float seamFactor)
    {
        foreach (var at in _attach)
        {
            var wa = _w[at.A];
            var w0 = _w[at.B0] * (1 - at.T);
            var w1 = _w[at.B1] * at.T;
            var target = Vector3.Lerp(_x[at.B0], _x[at.B1], at.T);
            var d = _x[at.A] - target;
            var len = d.Length();
            var rest = Math.Max(at.Rest, at.Initial * seamFactor);
            if (len <= rest || len < 1e-7f) continue;
            var c = len - rest;
            var wsum = wa + w0 * (1 - at.T) + w1 * at.T;
            if (wsum <= 0) continue;
            var corr = d * (c / len / wsum);
            _x[at.A] -= corr * wa;
            _x[at.B0] += corr * w0;
            _x[at.B1] += corr * w1;
        }
    }

    /// <summary>
    /// Garments that hang from the waist (trousers, shorts, skirts) are held there by elastic, a belt or a fitted band;
    /// pieces worn only in front (aprons, scarves) by their straps and ties. Their top edge must not slide down.
    /// </summary>
    private void HoldTops()
    {
        _holdY = new float[_x.Length];
        Array.Fill(_holdY, float.NaN);
        if (_object) return;
        var sim = _pieces.Where(p => p.Simulated).ToList();
        if (sim.Count == 0) return;
        var top = sim.Max(p => p.Positions.Max(q => q.Y));
        var lower = top < _body.WaistY + 8;
        var frontOnly = !_pieces.Any(p => p.Instance.Region is "back" or "leg-back" or "sleeve-left" or "sleeve-right" or "hood");
        if (!lower && !frontOnly) return;
        foreach (var p in sim)
        {
            var pieceTop = lower ? top : p.Positions.Max(q => q.Y);
            for (var i = 0; i < p.Positions.Length; i++)
            {
                var q = _x[p.Offset + i];
                if (p.Positions[i].Y > pieceTop - 2.5f) _holdY[p.Offset + i] = q.Y - 1;
                // apron ties: the sides at the waist are tied behind the body
                if (frontOnly && !lower && p.Instance.Region == "front" && MathF.Abs(q.Y - (float)_body.WaistY) < 1.5f && MathF.Abs(q.X) > 12)
                    _w[p.Offset + i] = 0;
            }
        }
        _heldAtWaist = lower && !frontOnly;
        _log.Add(lower ? "held at the waist" : "held at the top");
    }

    /// <summary>
    /// The top of trousers and skirts is worn against the body: elastic gathers it to the waist, a fitted band lies on it
    /// (its underlap is part of the drawn length). The rows at the waist are shortened round the body, the fullness
    /// returns below; a waist cut smaller than the body keeps its size.
    /// </summary>
    private void FitWaist()
    {
        const float casing = 3;
        if (!_heldAtWaist || _overlapping.Count > 0) return;
        var sim = _pieces.Where(p => p.Simulated).ToList();
        var top = sim.Max(p => Enumerable.Range(p.Offset, p.Mesh.VertexCount).Max(i => _x[i].Y));
        float ring = 0;
        var bands = sim.Where(p => p.Instance.Region == "waistband").ToList();
        // a waistband starts on the edge it is sewn to, which need not be level: its upper edge goes round the waist
        float Level(DrapedPiece p, int e) => p.Mesh.EdgeVertices[e].Average(v => _x[p.Offset + v].Y);
        foreach (var p in bands)
        {
            var longest = p.Mesh.EdgeArc.Max(a => a[^1]);
            ring += Enumerable.Range(0, p.Mesh.EdgeArc.Length).Where(e => p.Mesh.EdgeArc[e][^1] > longest * 0.4f)
                .GroupBy(e => MathF.Round(Level(p, e))).MaxBy(g => g.Key)!.Sum(e => p.Mesh.EdgeArc[e][^1]);
        }
        foreach (var p in bands.Count > 0 ? [] : sim)
            for (var e = 0; e < p.Mesh.EdgeVertices.Length; e++)
            {
                var y = p.Mesh.EdgeVertices[e].Select(v => _x[p.Offset + v].Y).ToList();
                if (y.Min() > top - 2.5f && MathF.Abs(y[0] - y[^1]) < 0.5f * p.Mesh.EdgeArc[e][^1]) ring += p.Mesh.EdgeArc[e][^1];
            }
        var band = bands.Count == 0 ? casing : top - bands.Min(p => Enumerable.Range(p.Offset, p.Mesh.VertexCount).Min(i => _x[i].Y));
        if (ring < 20 || band > 25) return;
        // one entry per centimetre below the top edge
        var fit = new float[60];
        for (var k = 0; k < fit.Length; k++)
            fit[k] = k <= band + 1 ? Math.Clamp(_man.Girth(top - k, WaistLift + 0.1f) / ring, 0.55f, 1) : fit[k - 1];
        var gather = fit[(int)band];
        // also when nothing has to be gathered: a waistband cut to the body lies on it, in the small of the back too
        _snug = new bool[_x.Length];
        for (var i = 0; i < _x.Length; i++)
            if (_x[i].Y > top - band - 0.5f && _w[i] > 0)
            {
                _snug[i] = true;
                _thickness[i] = WaistLift;
            }
        if (gather > 0.995f)
        {
            _log.Add($"waist lies on the body: {ring:0.0} cm");
            return;
        }
        var fade = 7 + 40 * (1 - gather);
        float Around(float depth)
        {
            var k = Math.Clamp((int)MathF.Round(depth), 0, fit.Length - 1);
            var t = Math.Clamp((depth - band) / fade, 0, 1);
            return fit[k] + (1 - fit[k]) * t * t * (3 - 2 * t);
        }
        void Shorten((int I, int J, float L, float Compliance)[] list)
        {
            for (var k = 0; k < list.Length; k++)
            {
                var (i, j, l, c) = list[k];
                var depth = top - (_x[i].Y + _x[j].Y) / 2;
                var d = _x[j] - _x[i];
                if (depth > band + fade || d.LengthSquared() < 1e-8f) continue;
                var up = d.Y * d.Y / d.LengthSquared();
                var a = Around(depth);
                list[k] = (i, j, l * MathF.Sqrt(up + (1 - up) * a * a), c);
            }
        }
        Shorten(_stretch);
        Shorten(_bend);
        _log.Add($"waist fitted: {ring:0.0} -> {ring * gather:0.0} cm");
    }

    private void SolveCollisions()
    {
        const float staticFriction = 0.8f;
        const float kineticFriction = 0.4f;
        // particles collide with the body independently: split the work across cores
        var chunks = Math.Max(1, Math.Min(Environment.ProcessorCount * 2, _x.Length / 512));
        Parallel.For(0, chunks, chunk =>
        {
            var end = (int)((long)_x.Length * (chunk + 1) / chunks);
            for (var i = (int)((long)_x.Length * chunk / chunks); i < end; i++)
                CollideWithBody(i, staticFriction, kineticFriction);
        });
    }

    private void CollideWithBody(int i, float staticFriction, float kineticFriction)
    {
        {
            if (_w[i] == 0 || _object) return; // objects are shaped in the air and set down on the floor afterwards
            var th = _thickness[i];
            if (_x[i].Y < _holdY[i]) _x[i].Y = _holdY[i];
            if (_x[i].Y < th)
            {
                // the floor
                _x[i].Y = th;
                var mv = _x[i] - _p[i];
                _x[i].X -= mv.X * 0.8f;
                _x[i].Z -= mv.Z * 0.8f;
            }
            // the trouser legs hang side by side: between the thighs neither gets caught inside the other
            if (_x[i].Y < _legsApart && _leg[_particlePiece[i]] is var side && side != 0 && _x[i].X * side < 0.12f) _x[i].X = 0.12f * side;
            var d = _man.Sample(_x[i], out var nrm);
            if (d >= th)
            {
                // the band is held from all sides: it neither sags at the back nor stands off the small of the back
                if (_snug.Length > 0 && _snug[i] && d > th + 0.1f && d < 8) _x[i] -= nrm * ((d - th - 0.1f) * 0.2f);
                return;
            }
            var depth = th - d;
            _x[i] += nrm * depth;
            // Coulomb friction: small tangential motion sticks, larger motion is slowed down
            var move = _x[i] - _p[i];
            var tangential = move - nrm * Vector3.Dot(move, nrm);
            var tl = tangential.Length();
            if (tl < staticFriction * depth) _x[i] -= tangential;
            else if (tl > 1e-9f) _x[i] -= tangential * Math.Min(1, kineticFriction * depth / tl);
        }
    }

    // ================================================================== output

    private void WriteBack()
    {
        foreach (var p in _pieces)
            if (p.Simulated || _collars.Any(c => c.Piece == p))
                Array.Copy(_x, p.Offset, p.Positions, 0, p.Mesh.VertexCount);
    }

    internal static Vector3[] ComputeNormals(DrapedPiece p)
    {
        var n = new Vector3[p.Positions.Length];
        var idx = p.Indices;
        for (var t = 0; t < idx.Length; t += 3)
        {
            var fn = Vector3.Cross(p.Positions[idx[t + 1]] - p.Positions[idx[t]], p.Positions[idx[t + 2]] - p.Positions[idx[t]]);
            n[idx[t]] += fn;
            n[idx[t + 1]] += fn;
            n[idx[t + 2]] += fn;
        }
        for (var i = 0; i < n.Length; i++)
        {
            var l = n[i].Length();
            n[i] = l > 1e-12f ? n[i] / l : Vector3.UnitZ;
        }
        return n;
    }
}
