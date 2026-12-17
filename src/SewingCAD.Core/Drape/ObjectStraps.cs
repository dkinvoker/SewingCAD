using System.Numerics;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Drape;

/// <summary>
/// Handles of sewn objects: a strap piece (placement region "strap") becomes a flat loop standing up from the top edge of
/// the object, its ends sewn <see cref="Placement.Offset"/> cm left and right of the middle. A piece cut twice gives one
/// handle on the front and one on the back. The strap is folded lengthwise (in four when it is wider than 6 cm).
/// </summary>
public static class ObjectStraps
{
    /// <summary>Length of each end sewn inside the object (cm).</summary>
    public const float SewnIn = 2.5f;

    public static List<DrapedPiece> Build(Project project, EvaluatedProject ev, List<DrapedPiece> pieces, double spacing)
    {
        var result = new List<DrapedPiece>();
        var hosts = pieces.Where(p => p.Simulated).ToList();
        if (hosts.Count == 0) return result;
        var mainPiece = hosts.MaxBy(p => p.Instance.Piece.Bounds.Width * p.Instance.Piece.Bounds.Height)!.Instance.Piece;
        foreach (var strap in ev.Pieces.Where(p => p.IsValid && p.Source.Placement.Region == "strap" && !p.Source.Placement.Hidden))
        {
            var mesh = PieceMesher.Build(strap, spacing, false);
            if (mesh == null) continue;
            var copies = Math.Max(1, strap.Source.CutCount);
            for (var c = 0; c < copies; c++)
            {
                var side = c % 2 == 0 ? 1 : -1;
                var host = hosts.FirstOrDefault(h => h.Instance.Piece == mainPiece && h.Instance.Side == side)
                           ?? hosts.First(h => h.Instance.Piece == mainPiece);
                var built = Build(project, strap, mesh, host, (float)strap.Source.Placement.Offset, side, c == 0);
                if (built != null) result.Add(built);
            }
        }
        return result;
    }

    private static DrapedPiece? Build(Project project, EvaluatedPiece strap, PieceMesh mesh, DrapedPiece host, float offset, int side, bool primary)
    {
        // ends on the host's top edge
        var hb = host.Instance.Piece.Bounds;
        var cx = (float)(hb.X + hb.Width / 2);
        var top = (float)hb.Y;
        if (offset <= 0) offset = (float)hb.Width / 4;
        var (e1, n1) = Surface(host, new Vector2(cx - offset, top));
        var (e2, n2) = Surface(host, new Vector2(cx + offset, top));
        // the host's front copy is seen from the front: make the first end the viewer's left one
        if (e1.X > e2.X) (e1, e2, n1, n2) = (e2, e1, n2, n1);
        var faceN = Vector3.Normalize(n1 + n2 + new Vector3(0, 0, 1e-4f * side));
        var span = e2 - e1;
        var halfSpan = span.Length() / 2;
        if (halfSpan < 0.5f) return null;
        var d = span / (halfSpan * 2);
        var up = Vector3.UnitY - d * Vector3.Dot(Vector3.UnitY, d);
        up = up.LengthSquared() < 1e-6f ? Vector3.UnitY : Vector3.Normalize(up);
        var center = (e1 + e2) / 2;

        // strap axes in the flat piece: length along the longer side
        var b = strap.Bounds;
        var alongX = b.Width >= b.Height;
        var length = (float)(alongX ? b.Width : b.Height);
        var width = (float)(alongX ? b.Height : b.Width);
        var shownWidth = width > 6 ? width / 4 : width / 2;
        var arcLength = Math.Max(halfSpan * 2.2f, length - 2 * SewnIn);
        var bHeight = SolveHeight(halfSpan, arcLength);

        // the arch as a polyline with cumulative length
        const int samples = 160;
        var pts = new Vector3[samples + 1];
        var cum = new float[samples + 1];
        for (var i = 0; i <= samples; i++)
        {
            var t = MathF.PI * (1 - i / (float)samples);
            pts[i] = center + d * (halfSpan * MathF.Cos(t)) + up * (bHeight * MathF.Sin(t));
            if (i > 0) cum[i] = cum[i - 1] + Vector3.Distance(pts[i], pts[i - 1]);
        }
        var total = cum[samples];
        (Vector3 P, Vector3 T) At(float s)
        {
            if (s <= 0) return (e1 + up * s, up);
            if (s >= total) return (e2 - up * (s - total), -up);
            var k = Array.BinarySearch(cum, s);
            if (k < 0) k = Math.Max(1, ~k);
            k = Math.Clamp(k, 1, samples);
            var f = (s - cum[k - 1]) / Math.Max(1e-5f, cum[k] - cum[k - 1]);
            var tan = pts[k] - pts[k - 1];
            return (Vector3.Lerp(pts[k - 1], pts[k], f), Vector3.Normalize(tan));
        }

        var pos = new Vector3[mesh.VertexCount];
        var inward = -faceN * 0.5f; // the ends are sewn on the inside of the top edge
        for (var i = 0; i < pos.Length; i++)
        {
            var r = mesh.Rest[i];
            var a = alongX ? (r.X - (float)b.X) : (r.Y - (float)b.Y);
            var w = alongX ? (r.Y - (float)b.Y) : (r.X - (float)b.X);
            var s = a / length * (total + 2 * SewnIn) - SewnIn;
            var (p, tan) = At(s);
            var across = Vector3.Cross(faceN, tan);
            across = across.LengthSquared() < 1e-8f ? d : Vector3.Normalize(across);
            pos[i] = p + across * ((w / width - 0.5f) * shownWidth) + inward;
        }
        var idx = (int[])mesh.Indices.Clone();
        double agree = 0;
        for (var t = 0; t < idx.Length; t += 3)
            agree += Vector3.Dot(Vector3.Cross(pos[idx[t + 1]] - pos[idx[t]], pos[idx[t + 2]] - pos[idx[t]]), faceN);
        if (agree < 0)
            for (var t = 0; t < idx.Length; t += 3) (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);

        var instance = new PieceInstance
        {
            Piece = strap, Side = side, Primary = primary, Region = "strap", Map = (_, _) => null,
            Material = project.FindMaterial(strap.Source.MaterialId),
        };
        var dp = new DrapedPiece { Instance = instance, Mesh = mesh, Indices = idx, Positions = pos, Simulated = false };
        dp.Normals = GarmentDrape.ComputeNormals(dp);
        return dp;
    }

    /// <summary>Final position and normal of the host surface at a point of the flat piece (nearest mesh vertex).</summary>
    private static (Vector3 P, Vector3 N) Surface(DrapedPiece host, Vector2 uv)
    {
        var best = 0;
        var bestD = float.MaxValue;
        for (var i = 0; i < host.Mesh.Uv.Length; i++)
        {
            var dd = Vector2.DistanceSquared(host.Mesh.Uv[i], uv);
            if (dd < bestD)
            {
                bestD = dd;
                best = i;
            }
        }
        var n = host.Normals.Length > best ? host.Normals[best] : new Vector3(0, 0, host.Instance.Side);
        return (host.Positions[best], n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : new Vector3(0, 0, host.Instance.Side));
    }

    /// <summary>Height of the half ellipse over a half span a whose arc has the given length (Ramanujan).</summary>
    private static float SolveHeight(float a, float arc)
    {
        float Half(float bb) => MathF.PI * (3 * (a + bb) - MathF.Sqrt((3 * a + bb) * (a + 3 * bb))) / 2;
        float lo = 0, hi = arc;
        for (var i = 0; i < 50; i++)
        {
            var mid = (lo + hi) / 2;
            if (Half(mid) < arc) lo = mid; else hi = mid;
        }
        return (lo + hi) / 2;
    }
}
