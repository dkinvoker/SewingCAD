using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Rendering;

public sealed class GarmentSceneOptions
{
    public bool ShowMannequin { get; set; } = true;
    public bool ShowSeams { get; set; } = true;
    public bool ShowAccessories { get; set; } = true;
    public bool ShowEmbroidery { get; set; } = true;
    /// <summary>Instruction step: only its pieces are shown, in the step's poses.</summary>
    public int? Step { get; set; }
    /// <summary>Decal resolution (texels per cm).</summary>
    public float OverlayPxPerCm { get; set; } = 14;
    /// <summary>Backdrop colour to use instead of the project's (e.g. a dark studio in the app's dark theme).</summary>
    public string? Background { get; set; }
}

/// <summary>
/// Turns a draped garment into a renderable scene: mannequin, fabric materials with photographed weave maps, decals in
/// each piece's own coordinates (seams, topstitching, embroidery, labels, patches, zippers) and small 3D accessories
/// (buttons, snaps, rivets, buckles).
/// </summary>
public static class GarmentScene
{
    public static Vector3 MannequinColor => new(0.5f, 0.47f, 0.43f);

    public static Scene Build(Project project, DrapeResult drape, GarmentSceneOptions? options = null)
    {
        var o = options ?? new GarmentSceneOptions();
        var scene = new Scene();
        var bg = ColorSpace.HexToLinear(o.Background ?? (string.IsNullOrEmpty(project.Preview.Background) ? "#E6E6E6" : project.Preview.Background));
        scene.BackgroundTop = bg * 1.05f;
        scene.BackgroundBottom = bg * 0.82f;
        if (o.ShowMannequin && !drape.IsObject)
            scene.Objects.Add(new SceneObject
            {
                Name = "mannequin", Mesh = drape.Mannequin.Mesh,
                Material = new SceneMaterial { BaseColor = MannequinColor, Roughness = 0.45f, F0 = 0.035f },
                Ao = BakeAo(drape.Mannequin.Mesh, drape.Mannequin, 0.6f),
            });

        var step = o.Step is { } si && si >= 0 && si < project.Instructions.Count ? project.Instructions[si] : null;
        var pieces = drape.Pieces.Concat(drape.Straps).Where(p => step is not { Pieces.Count: > 0 } || step.Pieces.Contains(p.Instance.Piece.Source.Id)).ToList();
        var cords = new GarmentCords(project, drape);
        foreach (var dp in pieces)
        {
            var mesh = dp.ToMesh();
            var posed = step != null && step.Poses.ContainsKey(dp.Instance.Piece.Source.Id);
            if (posed) ApplyPose(mesh, step!.Poses[dp.Instance.Piece.Source.Id]);
            var src = dp.Instance.Piece.Source;
            var mat = FabricLibrary.For(project.FindMaterial(src.MaterialId));
            var canvas = PaintOverlay(project, dp, o, SeenMirrored(dp, drape));
            if (canvas != null && !canvas.IsEmpty)
            {
                var (c, h) = canvas.ToTextures();
                mat.Overlay = c;
                mat.OverlayHeight = h;
                mat.OverlayRect = canvas.Rect;
            }
            var obj = new SceneObject { Name = src.Name, Mesh = mesh, Material = mat, Ao = drape.IsObject ? null : BakeAo(mesh, drape.Mannequin, 0) };
            obj.ComputeTangents();
            scene.Objects.Add(obj);
            if (!o.ShowAccessories) continue;
            AddAccessories(scene, project, dp, mesh);
            cords.Add(scene, dp, mesh, posed);
        }
        cords.AddStraps(scene);
        return scene;
    }

    /// <summary>
    /// Ambient occlusion from the mannequin's distance field, sampled along the normal (both sides for cloth): armpits,
    /// the crotch and cloth lying close to the body get darker. Used by the OpenGL view (the software renderer has SSAO).
    /// </summary>
    public static float[] BakeAo(TriMesh mesh, Mannequin body, float start)
    {
        var ao = new float[mesh.Positions.Length];
        Parallel.For(0, ao.Length, i =>
        {
            var p = mesh.Positions[i];
            var n = mesh.Normals[i];
            float occ = 0;
            foreach (var d in new[] { 1.5f, 3f, 6f })
            {
                var q = p + n * (d + start);
                var s = body.Distance(q);
                occ += Math.Clamp((d - s) / d, 0, 1) / d * 1.5f;
            }
            ao[i] = Math.Clamp(1 - occ * 0.9f, 0.35f, 1);
        });
        return ao;
    }

    // ================================================================== poses (instruction steps)

    private static void ApplyPose(TriMesh mesh, PieceTransform pose)
    {
        var c = Vector3.Zero;
        foreach (var p in mesh.Positions) c += p;
        c /= Math.Max(1, mesh.Positions.Length);
        var rot = Matrix4x4.CreateRotationX((float)(pose.RotX * Math.PI / 180)) *
                  Matrix4x4.CreateRotationY((float)((pose.RotY + (pose.Flipped ? 180 : 0)) * Math.PI / 180)) *
                  Matrix4x4.CreateRotationZ((float)(pose.RotZ * Math.PI / 180));
        var t = new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z);
        for (var i = 0; i < mesh.Positions.Length; i++) mesh.Positions[i] = Vector3.Transform(mesh.Positions[i] - c, rot) + c + t;
        mesh.ComputeNormals();
    }

    // ================================================================== decals

    private static Vector2 V(Vec2 p) => new((float)p.X, (float)p.Y);

    /// <summary>
    /// True when the pattern drawing of a piece appears mirrored on the garment, seen from outside: the other copy of a
    /// pair, a back whose drawn half is the wearer's left, a sleeve. Text painted as drawn would read backwards there.
    /// </summary>
    internal static bool SeenMirrored(DrapedPiece dp, DrapeResult drape)
    {
        double sum = 0;
        var (idx, uv, pos) = (dp.Indices, dp.Mesh.Uv, dp.Positions);
        for (var t = 0; t < idx.Length; t += 3)
        {
            int a = idx[t], b = idx[t + 1], c = idx[t + 2];
            var n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            var facing = 1f;
            // the winding was chosen before the piece was sewn on (a band may have been turned round since)
            if (!drape.IsObject)
            {
                drape.Mannequin.Sample((pos[a] + pos[b] + pos[c]) / 3, out var outward);
                facing = Vector3.Dot(n, outward) >= 0 ? 1 : -1;
            }
            Vector2 d1 = uv[b] - uv[a], d2 = uv[c] - uv[a];
            // y points down on the drawing: an unmirrored triangle that runs anticlockwise on the garment has a negative area
            sum += (d1.X * d2.Y - d2.X * d1.Y) * facing;
        }
        return sum > 0;
    }

    /// <summary>A decoration that runs across most of a pair's piece (the stitching of jeans pockets) is sewn on both copies.</summary>
    private static bool OnBothCopies(EvaluatedPiece piece, (float Min, float Max) extent) =>
        piece.Source.MirroredPair && !piece.Source.Placement.Region.StartsWith("sleeve", StringComparison.Ordinal) && extent.Max - extent.Min > 0.6 * piece.Bounds.Width;

    private static OverlayCanvas? PaintOverlay(Project project, DrapedPiece dp, GarmentSceneOptions o, bool mirrored)
    {
        var piece = dp.Instance.Piece;
        var src = piece.Source;
        var b = piece.Bounds;
        var canvas = new OverlayCanvas((float)b.X - 1, (float)b.Y - 1, (float)b.Width + 2, (float)b.Height + 2, o.OverlayPxPerCm);
        var material = project.FindMaterial(src.MaterialId);
        var baseColor = ColorSpace.HexToLinear(material?.Color ?? "#DDDDDD");
        var primary = dp.Instance.Primary;

        if (o.ShowSeams)
        {
            // every sewn edge sinks a little into the seam and its allowance shows as a soft ridge next to it
            foreach (var e in piece.Edges)
            {
                if (e.Source.IsFold || e.Points.Count < 2) continue;
                var pts = e.Points.Select(V).ToList();
                for (var i = 0; i + 1 < pts.Count; i++) canvas.Groove(pts[i], pts[i + 1], 0.5f, 0.5f);
                var inset = Inset(piece, pts, 0.55f);
                for (var i = 0; i + 1 < inset.Count; i++) canvas.Segment(inset[i], inset[i + 1], 0.7f, Vector3.Zero, 0, 0.18f, heightOnly: true);
            }
            foreach (var seam in project.Seams)
            {
                foreach (var (pieceId, edge) in seam.AllEdges())
                {
                    if (pieceId != src.Id || seam.TopstitchRows <= 0 || edge >= piece.Edges.Count) continue;
                    var thread = ColorSpace.HexToLinear(string.IsNullOrEmpty(seam.ThreadColor) ? project.ThreadColor : seam.ThreadColor);
                    var sl = (float)Math.Max(0.15, seam.StitchLength / 10);
                    var pts = piece.Edges[edge].Points.Select(V).ToList();
                    for (var row = 1; row <= seam.TopstitchRows; row++)
                    {
                        var line = Inset(piece, pts, (float)seam.TopstitchDistance * row);
                        canvas.Polyline(line, 0.075f, thread, 1, 0.5f, sl * 0.8f, sl * 0.2f);
                    }
                }
            }
        }

        if (o.ShowSeams) PaintInnerLines(canvas, project, dp, baseColor);

        // a motif across the fold continues on the other half; a back is seen from behind, so there the drawn half is the other one
        float? fold = null;
        if (piece.Edges.FirstOrDefault(e => e.Source.IsFold) is { } foldEdge && Math.Abs(foldEdge.Points[0].X - foldEdge.Points[^1].X) < 0.1)
            fold = (float)foldEdge.Points[0].X;
        var embroideries = o.ShowEmbroidery ? project.Embroideries.Where(e => e.PieceId == src.Id && e.Strokes.Any(q => q.Points.Count > 1)).ToList() : [];
        if (embroideries.Count > 0)
        {
            var xs = embroideries.SelectMany(e => e.Strokes).SelectMany(q => q.Points.Where((_, i) => i % 2 == 0)).ToList();
            var extent = ((float)xs.Min(), (float)xs.Max());
            var both = OnBothCopies(piece, extent);
            if (primary || fold != null || both)
            {
                // a single motif is turned round its own middle, so that it stays in place and still reads the right way
                canvas.MirrorAt = !mirrored || both ? null : fold ?? (extent.Item1 + extent.Item2) / 2;
                foreach (var emb in embroideries) PaintEmbroidery(canvas, emb);
            }
        }

        if (o.ShowAccessories)
            foreach (var acc in project.Accessories.Where(a => a.PieceId == src.Id && !GarmentCords.IsHanging(project, piece, a)))
            {
                var text = acc.Type is AccessoryTypes.Label or AccessoryTypes.Patch;
                var trim = acc.Type is AccessoryTypes.Ribbon or AccessoryTypes.Lace;
                if (!primary && !(text && fold != null) && !trim) continue;
                canvas.MirrorAt = null;
                if (text && mirrored && AccessoryGeometry.Positions(project, acc) is { Count: > 0 } at)
                    canvas.MirrorAt = fold ?? (float)at.Average(p => p.X);
                PaintAccessory(canvas, project, acc, baseColor, project.Pieces.Any(q => q.Placement.Region.StartsWith("leg", StringComparison.Ordinal)));
            }
        canvas.MirrorAt = null;
        return canvas;
    }

    private static bool Says(string label, params string[] words) => words.Any(w => label.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the lines drawn inside a piece look like when it is sewn: darts are seams, pocket lines are openings with a welt or a stitched edge.</summary>
    private static void PaintInnerLines(OverlayCanvas canvas, Project project, DrapedPiece dp, Vector3 fabric)
    {
        var piece = dp.Instance.Piece;
        foreach (var dart in dp.Mesh.Darts)
            foreach (var leg in new[] { dart.Select(d => dp.Mesh.Uv[d.A]).ToList(), dart.Select(d => dp.Mesh.Uv[d.B]).ToList() })
            {
                // straight pieces in one go: overlapping ends would show as a row of dots
                var from = 0;
                for (var i = 1; i < leg.Count; i++)
                {
                    if (i + 1 < leg.Count && PieceMesher.DistanceToSegment(leg[i], leg[from], leg[i + 1]) < 0.02f) continue;
                    canvas.Groove(leg[from], leg[i], 0.3f, 0.35f);
                    from = i;
                }
            }

        var thread = ColorSpace.HexToLinear(project.ThreadColor);
        void Stitch(List<Vector2> line) => canvas.Polyline(line, 0.075f, thread, 1, 0.5f, 0.24f, 0.06f);
        foreach (var line in piece.InternalLines.Where(l => l.Points.Count > 1))
        {
            var label = line.Source.Label;
            if (!Says(label, "kiesze", "pocket") || Says(label, "obłoż", "facing", "worek", "bag", "przegród", "divider")) continue;
            var pts = line.Points.Select(V).ToList();
            bool AtEdge(Vector2 q) => piece.Edges.Any(e => e.Points.Zip(e.Points.Skip(1)).Any(l => PieceMesher.DistanceToSegment(q, V(l.First), V(l.Second)) < 0.6f));
            var onEdge = AtEdge(pts[0]) || AtEdge(pts[^1]);
            var slit = fabric * 0.18f;
            if (onEdge)
            {
                // a slanted front pocket: its folded edge lies on the part below, stitched along the side of the panel
                var centre = V(piece.SeamLine.Aggregate(new Vec2(0, 0), (sum, q) => sum + q) * (1.0 / piece.SeamLine.Count));
                canvas.Polyline(pts, 0.14f, slit, 0.9f, -0.5f);
                foreach (var d in new[] { 0.35f, 0.95f }) Stitch(Beside(pts, centre, d));
                continue;
            }
            foreach (var (from, to, fromEnd, toEnd) in AcrossDarts(dp.Mesh, pts[0], pts[^1])) Welt(from, to, fromEnd, toEnd);

            void Welt(Vector2 a, Vector2 b, bool aEnd, bool bEnd)
            {
                var along = Vector2.Normalize(b - a);
                var up = new Vector2(along.Y, -along.X);
                if (up.Y > 0) up = -up;
                List<Vector2> Box(float low, float high) => [a + up * low, b + up * low, b + up * high, a + up * high];
                var ends = new[] { (At: a, Way: along, Real: aEnd), (At: b, Way: -along, Real: bEnd) }.Where(e => e.Real).ToList();
                if (dp.Instance.Region.StartsWith("leg", StringComparison.Ordinal))
                {
                    // a double welt (jetted) pocket: two narrow lips meeting in the slit
                    canvas.FillPolygon(Box(-0.6f, 0.6f), fabric * 0.93f, 1, 0.55f);
                    canvas.Segment(a, b, 0.13f, slit, 1, -0.6f);
                    foreach (var side in new[] { -0.6f, 0.6f }) canvas.Segment(a + up * side, b + up * side, 0.09f, fabric * 0.55f, 0.75f, -0.3f);
                    foreach (var end in ends) canvas.Segment(end.At - up * 0.6f, end.At + up * 0.6f, 0.09f, fabric * 0.55f, 0.75f, -0.3f);
                    return;
                }
                // a single welt standing up from the line it is sewn to, its ends stitched down
                const float height = 2.2f;
                canvas.FillPolygon(Box(0, height), fabric * 0.95f, 1, 0.6f);
                canvas.Segment(a, b, 0.1f, fabric * 0.5f, 0.8f, -0.3f);
                canvas.Segment(a + up * height, b + up * height, 0.13f, slit, 1, -0.6f);
                foreach (var (at, way, _) in ends)
                {
                    canvas.Segment(at, at + up * height, 0.1f, fabric * 0.5f, 0.8f, -0.3f);
                    Stitch([at + way * 0.2f + up * 0.1f, at + way * 0.2f + up * (height - 0.1f)]);
                }
            }
        }
    }

    /// <summary>
    /// A pocket is marked on the piece after its darts have been sewn: a line across a dart is drawn in two parts, turned so
    /// that they make one straight line when the dart is closed.
    /// </summary>
    private static List<(Vector2 From, Vector2 To, bool FromEnd, bool ToEnd)> AcrossDarts(PieceMesh mesh, Vector2 a, Vector2 b)
    {
        static Vector2 Turned(Vector2 v, float angle) => new(v.X * MathF.Cos(angle) - v.Y * MathF.Sin(angle), v.X * MathF.Sin(angle) + v.Y * MathF.Cos(angle));
        foreach (var dart in mesh.Darts.Where(d => d[0].A != d[0].B))
        {
            var tip = mesh.Uv[dart[^1].A];
            var legs = new[] { mesh.Uv[dart[0].A], mesh.Uv[dart[0].B] };
            float? Along(Vector2 mouth, out float t)
            {
                Vector2 r = b - a, s = mouth - tip;
                var cross = r.X * s.Y - r.Y * s.X;
                t = MathF.Abs(cross) < 1e-6f ? -1 : ((tip.X - a.X) * s.Y - (tip.Y - a.Y) * s.X) / cross;
                var u = MathF.Abs(cross) < 1e-6f ? -1 : ((tip.X - a.X) * r.Y - (tip.Y - a.Y) * r.X) / cross;
                return t is > 0 and < 1 && u is > 0 and < 1 ? u * s.Length() : null;
            }
            if (Along(legs[0], out var t0) is not { } r0 || Along(legs[1], out var t1) is not { } r1) continue;
            if (t0 > t1) legs = [legs[1], legs[0]];
            var reach = (r0 + r1) / 2;
            Vector2 first = Vector2.Normalize(legs[0] - tip), second = Vector2.Normalize(legs[1] - tip);
            var half = MathF.Atan2(first.X * second.Y - first.Y * second.X, Vector2.Dot(first, second)) / 2;
            var way = b - a;
            Vector2 p = tip + first * reach, q = tip + second * reach;
            return [(p - Turned(way, -half) * Math.Min(t0, t1), p, true, false), (q, q + Turned(way, half) * (1 - Math.Max(t0, t1)), false, true)];
        }
        return [(a, b, true, true)];
    }

    /// <summary>A line moved by d cm to the side where a place lies.</summary>
    private static List<Vector2> Beside(List<Vector2> line, Vector2 towards, float d)
    {
        var way = line[^1] - line[0];
        var across = new Vector2(-way.Y, way.X);
        var sign = Vector2.Dot(towards - line[0], across) >= 0 ? 1 : -1;
        return line.Select((q, i) =>
        {
            var t = line[Math.Min(line.Count - 1, i + 1)] - line[Math.Max(0, i - 1)];
            return t.LengthSquared() < 1e-9f ? q : q + Vector2.Normalize(new Vector2(-t.Y, t.X)) * (d * sign);
        }).ToList();
    }

    /// <summary>Edge polyline moved into the piece by d cm.</summary>
    private static List<Vector2> Inset(EvaluatedPiece piece, List<Vector2> e, float d)
    {
        var sign = Polygon.SignedArea(piece.SeamLine) > 0 ? 1f : -1f;
        var result = new List<Vector2>(e.Count);
        for (var i = 0; i < e.Count; i++)
        {
            var a = e[Math.Max(0, i - 1)];
            var b = e[Math.Min(e.Count - 1, i + 1)];
            var t = b - a;
            if (t.LengthSquared() < 1e-10f) { result.Add(e[i]); continue; }
            t = Vector2.Normalize(t);
            var n = new Vector2(-t.Y, t.X) * sign;
            result.Add(e[i] + n * d);
        }
        return result;
    }

    private static void PaintEmbroidery(OverlayCanvas canvas, Embroidery emb)
    {
        foreach (var s in emb.Strokes)
        {
            var pts = new List<Vector2>();
            for (var i = 0; i + 1 < s.Points.Count; i += 2)
                pts.Add(new Vector2((float)s.Points[i], (float)s.Points[i + 1]));
            if (pts.Count < 2) continue;
            if (s.Closed) pts.Add(pts[0]);
            var color = ColorSpace.HexToLinear(s.Color);
            var light = Vector3.Lerp(color, Vector3.One, 0.3f);
            var w = (float)Math.Max(0.08, s.Width / 10);
            switch (s.Stitch)
            {
                case "running":
                    canvas.Polyline(pts, Math.Max(0.07f, w * 0.5f), color, 1, 0.5f, 0.3f, 0.15f);
                    break;
                case "backstitch":
                    canvas.Polyline(pts, Math.Max(0.08f, w * 0.55f), color, 1, 0.55f, 0.22f, 0.03f);
                    break;
                case "french-knot":
                    foreach (var p in Resample(pts, Math.Max(0.35f, w * 2.2f)))
                    {
                        canvas.FillCircle(p, w * 0.9f, color * 0.85f, 1, 1f);
                        canvas.FillCircle(p - new Vector2(w * 0.25f), w * 0.35f, light, 0.8f, 1.2f);
                    }
                    break;
                case "cross":
                    foreach (var p in Resample(pts, 0.4f))
                    {
                        const float d = 0.15f;
                        canvas.Segment(p + new Vector2(-d, -d), p + new Vector2(d, d), Math.Max(0.06f, w * 0.4f), color, 1, 0.5f);
                        canvas.Segment(p + new Vector2(d, -d), p + new Vector2(-d, d), Math.Max(0.06f, w * 0.4f), color * 0.9f, 1, 0.6f);
                    }
                    break;
                case "fill" when s.Closed:
                {
                    // satin fill: parallel threads across the shape, slightly raised
                    canvas.FillPolygon(pts, color, 1, 0.6f);
                    var minY = pts.Min(p => p.Y);
                    var maxY = pts.Max(p => p.Y);
                    for (var y = minY; y <= maxY; y += 0.07f)
                    {
                        var xs = new List<float>();
                        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                            if (pts[i].Y > y != pts[j].Y > y)
                                xs.Add(pts[i].X + (y - pts[i].Y) / (pts[j].Y - pts[i].Y) * (pts[j].X - pts[i].X));
                        xs.Sort();
                        for (var k = 0; k + 1 < xs.Count; k += 2)
                            canvas.Segment(new Vector2(xs[k], y), new Vector2(xs[k + 1], y + 0.05f), 0.045f, light, 0.35f, 0.9f);
                    }
                    canvas.Polyline(pts, Math.Max(0.08f, w * 0.5f), color * 0.8f, 1, 0.9f);
                    break;
                }
                case "chain":
                    canvas.Polyline(pts, w, color * 0.9f, 1, 0.7f);
                    canvas.Polyline(pts, w * 0.4f, light, 0.8f, 0.9f, w * 1.6f, w * 0.4f);
                    break;
                default: // satin, stem
                    canvas.Polyline(pts, w, color * 0.9f, 1, 0.8f);
                    canvas.Polyline(pts, w * 0.35f, light, 0.6f, 1f);
                    break;
            }
        }
    }

    private static List<Vector2> Resample(List<Vector2> pts, float step)
    {
        var result = new List<Vector2> { pts[0] };
        float acc = 0;
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            var len = Vector2.Distance(pts[i], pts[i + 1]);
            var s = step - acc;
            while (s <= len)
            {
                result.Add(Vector2.Lerp(pts[i], pts[i + 1], s / len));
                s += step;
            }
            acc = len - (s - step);
        }
        return result;
    }

    private static void PaintAccessory(OverlayCanvas canvas, Project project, Accessory acc, Vector3 fabric, bool concealed)
    {
        var color = ColorSpace.HexToLinear(acc.Color);
        var size = (float)acc.Size;
        var thread = ColorSpace.HexToLinear(project.ThreadColor);
        switch (acc.Type)
        {
            case AccessoryTypes.Label or AccessoryTypes.Patch:
                foreach (var pos in AccessoryGeometry.Positions(project, acc))
                {
                    var c = V(pos);
                    var round = acc.Type == AccessoryTypes.Patch && acc.Finish != "leather" && acc.Text.Length <= 2;
                    var w = acc.Type == AccessoryTypes.Label ? size * 1.8f : size;
                    var h = acc.Type == AccessoryTypes.Label ? size * 0.75f : size * (round ? 1 : 0.7f);
                    var shape = round ? Circle(c, size / 2) : RoundedRect(c, w, h, Math.Min(w, h) * 0.12f);
                    canvas.FillPolygon(shape, color, 1, 0.55f);
                    // merrowed / stitched border
                    var border = acc.Finish == "leather" ? color * 0.6f : Vector3.Lerp(color, Vector3.One, 0.25f);
                    var inner = round ? Circle(c, size / 2 - 0.15f) : RoundedRect(c, w - 0.3f, h - 0.3f, Math.Min(w, h) * 0.1f);
                    inner.Add(inner[0]);
                    canvas.Polyline(inner, 0.06f, acc.Type == AccessoryTypes.Label ? border : thread, 1, 0.75f, 0.2f, 0.06f);
                    if (!string.IsNullOrEmpty(acc.Text))
                    {
                        var textColor = color.X + color.Y + color.Z > 1.2f ? new Vector3(0.05f) : new Vector3(0.92f, 0.9f, 0.85f);
                        var th = Math.Min(h * 0.45f, w * 0.8f / Math.Max(1, acc.Text.Length) * 1.1f);
                        canvas.Text(acc.Text, c, th, textColor, th * 0.14f, 0.8f);
                    }
                }
                break;
            case AccessoryTypes.Zipper when IsInvisible(acc) && AccessoryGeometry.Line(project, acc) is var (a, b):
            {
                // invisible zip: hidden in the seam, only the small pull shows at the top
                var pa = V(a);
                var dir = Vector2.Normalize(V(b) - pa);
                canvas.FillPolygon(RoundedRect(pa + dir * 0.9f, 0.5f, 1.4f, 0.2f), color * 0.8f, 1, 0.8f);
                break;
            }
            case AccessoryTypes.Zipper when concealed && AccessoryGeometry.Line(project, acc) is var (a, b):
            {
                // trouser fly: the zip hides under a placket; only its J-shaped topstitching and the fold show
                var pa = V(a);
                var pb = V(b);
                var dir = Vector2.Normalize(pb - pa);
                var nrm = new Vector2(-dir.Y, dir.X);
                if (Vector2.Dot(nrm, new Vector2(1, 0)) < 0) nrm = -nrm;
                canvas.Segment(pa, pb, 0.12f, fabric * 0.45f, 0.8f, -0.4f);
                var len = Vector2.Distance(pa, pb);
                var line = new List<Vector2>();
                for (var k = 0; k <= 24; k++)
                {
                    var t = k / 24f;
                    var s = t * len;
                    var off = 3.2f;
                    // the stitching curves back to the centre at the bottom
                    if (s > len - off) off = MathF.Sqrt(Math.Max(0, off * off - (s - (len - off)) * (s - (len - off)))) ;
                    line.Add(pa + dir * s + nrm * off);
                }
                canvas.Polyline(line, 0.075f, thread, 1, 0.5f, 0.24f, 0.06f);
                canvas.Segment(pa + nrm * 3.2f, pa + nrm * 0.2f, 0.2f, Vector3.Zero, 0, 0.3f, heightOnly: true);
                break;
            }
            case AccessoryTypes.Zipper when AccessoryGeometry.Line(project, acc) is var (a, b):
            {
                var pa = V(a);
                var pb = V(b);
                var tape = Vector3.Lerp(color, Vector3.Zero, 0.2f);
                canvas.Segment(pa, pb, Math.Max(0.9f, size * 1.2f), tape, 1, 0.3f);
                var metal = acc.Finish == "metal";
                var teeth = metal ? new Vector3(0.75f, 0.68f, 0.45f) : color;
                var dir = Vector2.Normalize(pb - pa);
                var nrm = new Vector2(-dir.Y, dir.X);
                var len = Vector2.Distance(pa, pb);
                for (var s = 0.1f; s < len; s += 0.22f)
                {
                    var p = pa + dir * s;
                    var side = (int)(s / 0.22f) % 2 == 0 ? 1 : -1;
                    canvas.Segment(p, p + nrm * (0.3f * side), 0.13f, teeth, 1, 1f);
                }
                // puller at the top
                canvas.FillPolygon(RoundedRect(pa + dir * 1.2f, 0.8f, 2.2f, 0.3f), metal ? new Vector3(0.6f) : color * 0.7f, 1, 1.2f);
                break;
            }
            case AccessoryTypes.Ribbon or AccessoryTypes.Lace
                when AccessoryGeometry.Line(project, acc) is var (a, b):
            {
                var pa = V(a);
                var pb = V(b);
                var dir = Vector2.Normalize(pb - pa);
                var nrm = new Vector2(-dir.Y, dir.X);
                var len = Vector2.Distance(pa, pb);
                switch (acc.Type)
                {
                    case AccessoryTypes.Ribbon:
                        canvas.Segment(pa, pb, size, color, 1, 0.35f);
                        canvas.Segment(pa + nrm * (size / 2 - 0.08f), pb + nrm * (size / 2 - 0.08f), 0.05f, color * 0.75f, 1, 0.45f);
                        canvas.Segment(pa - nrm * (size / 2 - 0.08f), pb - nrm * (size / 2 - 0.08f), 0.05f, color * 0.75f, 1, 0.45f);
                        break;
                    case AccessoryTypes.Lace:
                        canvas.Segment(pa, pb, size * 0.3f, color, 1, 0.4f);
                        for (var s = 0f; s < len; s += size * 0.5f)
                        {
                            var p = pa + dir * s + nrm * (size * 0.3f);
                            canvas.FillCircle(p, size * 0.25f, color, 0.95f, 0.4f);
                            canvas.FillCircle(p, size * 0.1f, fabric, 0.9f, 0);
                        }
                        break;
                }
                break;
            }
        }
    }

    private static bool IsInvisible(Accessory acc) =>
        acc.Name.Contains("kryty", StringComparison.OrdinalIgnoreCase) || acc.Name.Contains("invisible", StringComparison.OrdinalIgnoreCase) ||
        acc.Name.Contains("concealed", StringComparison.OrdinalIgnoreCase);

    private static List<Vector2> Circle(Vector2 c, float r)
    {
        var pts = new List<Vector2>();
        for (var i = 0; i < 48; i++)
        {
            var t = i * MathF.Tau / 48;
            pts.Add(c + new Vector2(MathF.Cos(t), MathF.Sin(t)) * r);
        }
        return pts;
    }

    private static List<Vector2> RoundedRect(Vector2 c, float w, float h, float r)
    {
        var pts = new List<Vector2>();
        r = Math.Min(r, Math.Min(w, h) / 2);
        var corners = new[] { new Vector2(w / 2 - r, h / 2 - r), new Vector2(-w / 2 + r, h / 2 - r), new Vector2(-w / 2 + r, -h / 2 + r), new Vector2(w / 2 - r, -h / 2 + r) };
        for (var k = 0; k < 4; k++)
            for (var i = 0; i <= 6; i++)
            {
                var t = (k + i / 6f) * MathF.PI / 2;
                pts.Add(c + corners[k] + new Vector2(MathF.Cos(t), MathF.Sin(t)) * r);
            }
        return pts;
    }

    // ================================================================== 3D accessories

    /// <summary>Point, normal and the direction of +x of the piece at piece coordinates (x, y) on the draped mesh.</summary>
    public static (Vector3 P, Vector3 N, Vector3 U)? Surface(TriMesh mesh, Vector2 uv)
    {
        var best = float.MaxValue;
        (Vector3, Vector3, Vector3)? result = null;
        var idx = mesh.Indices;
        for (var t = 0; t < idx.Length; t += 3)
        {
            int a = idx[t], b = idx[t + 1], c = idx[t + 2];
            Vector2 ua = mesh.Uvs[a], ub = mesh.Uvs[b], uc = mesh.Uvs[c];
            var d = (ub.Y - uc.Y) * (ua.X - uc.X) + (uc.X - ub.X) * (ua.Y - uc.Y);
            if (MathF.Abs(d) < 1e-10f) continue;
            var l0 = ((ub.Y - uc.Y) * (uv.X - uc.X) + (uc.X - ub.X) * (uv.Y - uc.Y)) / d;
            var l1 = ((uc.Y - ua.Y) * (uv.X - uc.X) + (ua.X - uc.X) * (uv.Y - uc.Y)) / d;
            var l2 = 1 - l0 - l1;
            var outside = Math.Max(0, -Math.Min(l0, Math.Min(l1, l2)));
            if (outside >= best) continue;
            best = outside;
            var cl0 = Math.Max(0, l0); var cl1 = Math.Max(0, l1); var cl2 = Math.Max(0, l2);
            var s = cl0 + cl1 + cl2;
            cl0 /= s; cl1 /= s; cl2 /= s;
            var p = mesh.Positions[a] * cl0 + mesh.Positions[b] * cl1 + mesh.Positions[c] * cl2;
            var n = Vector3.Normalize(mesh.Normals[a] * cl0 + mesh.Normals[b] * cl1 + mesh.Normals[c] * cl2);
            // dP/du from the triangle
            var e1 = mesh.Positions[b] - mesh.Positions[a];
            var e2 = mesh.Positions[c] - mesh.Positions[a];
            var d1 = ub - ua;
            var d2 = uc - ua;
            var r = d1.X * d2.Y - d2.X * d1.Y;
            var u = MathF.Abs(r) > 1e-12f ? (e1 * d2.Y - e2 * d1.Y) / r : Vector3.UnitX;
            u -= n * Vector3.Dot(u, n);
            u = u.LengthSquared() > 1e-12f ? Vector3.Normalize(u) : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n));
            result = (p, n, u);
            if (best == 0) break;
        }
        return result;
    }

    /// <summary>How far from the centre front the buttons of a fly lie at most, cm.</summary>
    private const float FlyWidth = 5;

    private static void AddAccessories(Scene scene, Project project, DrapedPiece dp, TriMesh pieceMesh)
    {
        foreach (var acc in project.Accessories.Where(a => a.PieceId == dp.Instance.Piece.Source.Id))
        {
            if (acc.Type is not (AccessoryTypes.Button or AccessoryTypes.Snap or AccessoryTypes.Rivet or AccessoryTypes.Buckle or AccessoryTypes.Clip)) continue;
            // fastenings of a front opening sit on one copy; rivets, and buttons of cuffs or pockets, on both
            var region = dp.Instance.Region;
            var drawAll = dp.Instance.Primary || region == "hood" || region.StartsWith("cuff", StringComparison.Ordinal) ||
                            (dp.Instance.Piece.Source.MirroredPair && (acc.Type == AccessoryTypes.Rivet || region is not ("front" or "back" or "leg-front")));
            // on trouser fronts only the fly is an opening, a button further out belongs to a pocket
            var awayFromFly = region == "leg-front" && dp.Instance.Piece.Source.MirroredPair;
            if (!drawAll && !awayFromFly) continue;
            var color = ColorSpace.HexToLinear(acc.Color);
            var metal = acc.Finish == "metal" || acc.Type is AccessoryTypes.Snap or AccessoryTypes.Rivet;
            var mat = new SceneMaterial
            {
                BaseColor = metal && acc.Finish != "metal" ? new Vector3(0.6f, 0.55f, 0.45f) : color,
                Roughness = metal ? 0.3f : acc.Finish switch { "pearl" => 0.25f, "horn" => 0.35f, "wood" => 0.6f, "leather" => 0.6f, _ => 0.3f },
                Metallic = metal ? 1 : 0,
                F0 = acc.Finish == "pearl" ? 0.08f : 0.045f,
                Sheen = acc.Finish == "pearl" ? 0.4f : 0,
            };
            var meshes = new List<TriMesh>();
            foreach (var pos in AccessoryGeometry.Positions(project, acc))
            {
                if (Surface(pieceMesh, V(pos)) is not var (p, n, u)) continue;
                if (!drawAll && MathF.Abs(p.X) < FlyWidth) continue;
                var size = (float)acc.Size;
                meshes.Add(acc.Type switch
                {
                    AccessoryTypes.Button => Button(p, n, u, size / 2, acc.Finish),
                    AccessoryTypes.Snap => Puck(p, n, u, size / 2, size * 0.22f, 0.8f),
                    AccessoryTypes.Rivet => Puck(p, n, u, size / 2, size * 0.3f, 1f),
                    AccessoryTypes.Buckle => Frame(p, n, u, size * 1.2f, size, size * 0.18f, size * 0.12f),
                    _ => Frame(p, n, u, size * 1.4f, size * 0.5f, size * 0.25f, size * 0.1f),
                });
            }
            if (meshes.Count == 0) continue;
            var merged = Merge(meshes);
            var obj = new SceneObject { Name = acc.Name, Mesh = merged, Material = mat };
            if (acc.Type == AccessoryTypes.Button)
            {
                // the holes and rim are a decal in the button's own disc coordinates
                mat.Overlay = ButtonFace(acc.Finish, color);
                var r = (float)acc.Size / 2;
                mat.OverlayRect = new Vector4(-r, -r, 2 * r, 2 * r);
                obj.ComputeTangents();
            }
            scene.Objects.Add(obj);
        }
    }

    internal static TriMesh Merge(List<TriMesh> list)
    {
        var pos = new List<Vector3>();
        var nor = new List<Vector3>();
        var uv = new List<Vector2>();
        var idx = new List<int>();
        foreach (var m in list)
        {
            var o = pos.Count;
            pos.AddRange(m.Positions);
            nor.AddRange(m.Normals);
            uv.AddRange(m.Uvs);
            idx.AddRange(m.Indices.Select(i => i + o));
        }
        return new TriMesh { Positions = [.. pos], Normals = [.. nor], Uvs = [.. uv], Indices = [.. idx] };
    }

    /// <summary>A sewn-on button: a rounded disc with a dished face, lifted off the fabric by its shank of thread.</summary>
    private static TriMesh Button(Vector3 p, Vector3 n, Vector3 u, float r, string finish)
    {
        var h = r * (finish == "wood" ? 0.38f : 0.3f);
        // profile (radius, height) from the centre of the face to the bottom
        var profile = new List<Vector2>
        {
            new(0, h * 0.78f), new(r * 0.55f, h * 0.72f), new(r * 0.78f, h * 0.86f), new(r * 0.9f, h * 1.0f),
            new(r * 0.98f, h * 0.88f), new(r, h * 0.55f), new(r * 0.97f, h * 0.15f), new(r * 0.85f, 0), new(0, 0),
        };
        return Lathe(p + n * 0.12f, n, u, profile, 28);
    }

    private static TriMesh Puck(Vector3 p, Vector3 n, Vector3 u, float r, float h, float dome)
    {
        var profile = new List<Vector2>();
        for (var i = 0; i <= 6; i++)
        {
            var t = i / 6f;
            profile.Add(new Vector2(r * MathF.Sin(t * MathF.PI / 2), h * (1 - dome + dome * MathF.Cos(t * MathF.PI / 2)) + h * 0.0f));
        }
        profile.Add(new Vector2(r, h * 0.2f));
        profile.Add(new Vector2(r * 0.9f, 0));
        profile.Add(new Vector2(0, 0));
        return Lathe(p + n * 0.05f, n, u, profile, 20);
    }

    /// <summary>Surface of revolution around n; texture coordinates are the planar disc coordinates (cm).</summary>
    private static TriMesh Lathe(Vector3 c, Vector3 n, Vector3 u, List<Vector2> profile, int seg)
    {
        var v = Vector3.Cross(n, u);
        var pos = new List<Vector3>();
        var uvs = new List<Vector2>();
        var idx = new List<int>();
        for (var k = 0; k < profile.Count; k++)
            for (var s = 0; s <= seg; s++)
            {
                var a = s * MathF.Tau / seg;
                var dir = u * MathF.Cos(a) + v * MathF.Sin(a);
                pos.Add(c + dir * profile[k].X + n * profile[k].Y);
                uvs.Add(new Vector2(MathF.Cos(a), MathF.Sin(a)) * profile[k].X);
            }
        for (var k = 0; k + 1 < profile.Count; k++)
            for (var s = 0; s < seg; s++)
            {
                int i0 = k * (seg + 1) + s, i1 = i0 + 1, i2 = i0 + seg + 1, i3 = i2 + 1;
                idx.AddRange([i0, i2, i1, i1, i2, i3]);
            }
        var m = new TriMesh { Positions = [.. pos], Uvs = [.. uvs], Indices = [.. idx] };
        m.ComputeNormals();
        // outward winding: the top centre normal must point along n
        if (Vector3.Dot(m.Normals[seg / 2], n) < 0)
        {
            for (var t = 0; t < m.Indices.Length; t += 3) (m.Indices[t + 1], m.Indices[t + 2]) = (m.Indices[t + 2], m.Indices[t + 1]);
            m.ComputeNormals();
        }
        return m;
    }

    /// <summary>A rectangular frame (buckle, clip) lying on the fabric.</summary>
    private static TriMesh Frame(Vector3 p, Vector3 n, Vector3 u, float w, float h, float bar, float thick)
    {
        var v = Vector3.Cross(n, u);
        var boxes = new List<TriMesh>
        {
            Box(p + v * (h / 2 - bar / 2), u, v, n, w, bar, thick),
            Box(p - v * (h / 2 - bar / 2), u, v, n, w, bar, thick),
            Box(p + u * (w / 2 - bar / 2), u, v, n, bar, h, thick),
            Box(p - u * (w / 2 - bar / 2), u, v, n, bar, h, thick),
            Box(p + n * thick * 0.2f, u, v, n, bar * 0.6f, h * 0.9f, thick * 1.2f),
        };
        return Merge(boxes);
    }

    private static TriMesh Box(Vector3 c, Vector3 u, Vector3 v, Vector3 n, float w, float h, float t)
    {
        var pos = new List<Vector3>();
        var nor = new List<Vector3>();
        var idx = new List<int>();
        void Face(Vector3 center, Vector3 a, Vector3 b, Vector3 normal)
        {
            var o = pos.Count;
            pos.AddRange([center - a - b, center + a - b, center + a + b, center - a + b]);
            nor.AddRange([normal, normal, normal, normal]);
            if (Vector3.Dot(Vector3.Cross(a, b), normal) > 0) idx.AddRange([o, o + 1, o + 2, o, o + 2, o + 3]);
            else idx.AddRange([o, o + 2, o + 1, o, o + 3, o + 2]);
        }
        var cc = c + n * (t / 2 + 0.05f);
        Face(cc + n * t / 2, u * w / 2, v * h / 2, n);
        Face(cc - n * t / 2, u * w / 2, v * h / 2, -n);
        Face(cc + u * w / 2, v * h / 2, n * t / 2, u);
        Face(cc - u * w / 2, v * h / 2, n * t / 2, -u);
        Face(cc + v * h / 2, u * w / 2, n * t / 2, v);
        Face(cc - v * h / 2, u * w / 2, n * t / 2, -v);
        return new TriMesh { Positions = [.. pos], Normals = [.. nor], Uvs = new Vector2[pos.Count], Indices = [.. idx] };
    }

    private static readonly Dictionary<string, Texture2D> ButtonFaces = [];

    private static Texture2D ButtonFace(string finish, Vector3 color)
    {
        var key = finish + color;
        lock (ButtonFaces)
        {
            if (ButtonFaces.TryGetValue(key, out var t)) return t;
            const int s = 64;
            var c = new OverlayCanvas(-1, -1, 2, 2, s / 2f);
            var dark = color * 0.35f;
            // four holes with thread crossing them, and a fine rim line
            foreach (var (x, y) in new[] { (-0.22f, -0.22f), (0.22f, -0.22f), (-0.22f, 0.22f), (0.22f, 0.22f) })
                c.FillCircle(new Vector2(x, y), 0.1f, dark, 1);
            c.Segment(new Vector2(-0.22f, -0.22f), new Vector2(0.22f, 0.22f), 0.07f, new Vector3(0.8f), 0.9f);
            c.Segment(new Vector2(0.22f, -0.22f), new Vector2(-0.22f, 0.22f), 0.07f, new Vector3(0.75f), 0.9f);
            var rim = new List<Vector2>();
            for (var i = 0; i <= 48; i++) rim.Add(new Vector2(MathF.Cos(i * MathF.Tau / 48), MathF.Sin(i * MathF.Tau / 48)) * 0.62f);
            c.Polyline(rim, 0.04f, color * 0.7f, 0.6f);
            t = c.ToTextures().Color;
            ButtonFaces[key] = t;
            return t;
        }
    }
}
