using System.Numerics;
using SewingCAD.Core.Evaluation;

namespace SewingCAD.Core.Drape;

/// <summary>
/// A scarf is worn gathered into lengthwise folds: a soft roll round the neck that opens out towards its ends. Folds of
/// one piece lying on each other are not simulated, so the shape is built: a wavy cross-section led round the neck and
/// down the chest.
/// </summary>
public sealed partial class GarmentDrape
{
    private static bool IsScarf(PieceInstance inst)
    {
        var b = inst.Piece.Bounds;
        var (length, width) = (Math.Max(b.Width, b.Height), Math.Min(b.Width, b.Height));
        return inst.Region == "neck" && length > 90 && length > 3 * width && width > 10;
    }

    /// <summary>The way of a scarf from one end over the back of the neck to the other: a place every centimetre with the directions along it, away from the body and across.</summary>
    private (Vector3 At, Vector3 Out, Vector3 Across)[] ScarfPath(double length)
    {
        float Neck(float t) => (float)_body.NeckRadius + t;
        var nb = (float)_body.NeckBaseY;
        var axis = new Vector3(0, 0, -0.6f);
        const float clear = 0.7f;
        // half the way, from the centre back to the front
        var half = new List<Vector3>();
        for (var k = 0; k <= 30; k++)
        {
            var angle = (180 - k / 30f * 148) * MathF.PI / 180;
            var forward = Math.Clamp((k - 9) / 21f, 0, 1);
            var dir = new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle));
            var p = axis + dir * Neck(-1) + new Vector3(0, nb + 2.2f - 8.5f * forward * forward, 0);
            for (var r = 0f; r < 30 && _man.Distance(p) < clear; r += 0.2f) p += dir * 0.2f;
            half.Add(p);
        }
        var front = half[^1];
        var hangs = front.X;
        for (var down = 1f; down < length; down++)
        {
            // it lies on the chest and hangs straight down from there
            var p = new Vector3(hangs + 1.2f * (1 - MathF.Exp(-down / 12)), front.Y - down, half[^1].Z - (down < 12 ? 3 : 0));
            while (_man.Distance(p) < clear) p.Z += 0.2f;
            if (p.Y < 1) break;
            half.Add(p);
        }
        for (var pass = 0; pass < 24; pass++)
            for (var k = 0; k + 1 < half.Count; k++)
            {
                // the other half is its mirror image
                var before = k == 0 ? half[1] with { X = -half[1].X } : half[k - 1];
                half[k] = half[k] * 0.5f + (before + half[k + 1]) * 0.25f;
                if (_man.Sample(half[k], out var n) is var d && d < clear) half[k] += n * (clear - d);
            }
        var line = half.Skip(1).Reverse().Concat(half.Select(p => p with { X = -p.X })).ToList();
        var arc = new List<float> { 0 };
        for (var k = 1; k < line.Count; k++) arc.Add(arc[^1] + Vector3.Distance(line[k - 1], line[k]));
        Vector3 On(float s)
        {
            var k = arc.BinarySearch(s) is var f && f >= 0 ? f : ~f;
            k = Math.Clamp(k, 1, line.Count - 1);
            return Vector3.Lerp(line[k - 1], line[k], (s - arc[k - 1]) / Math.Max(1e-4f, arc[k] - arc[k - 1]));
        }
        // the middle of the scarf at the centre back
        var count = (int)Math.Ceiling(length) + 1;
        var path = new (Vector3 At, Vector3 Out, Vector3 Across)[count];
        var outward = new Vector3[count];
        for (var k = 0; k < count; k++)
        {
            path[k].At = On(arc[^1] / 2 + k - (count - 1) / 2f);
            _man.Sample(path[k].At, out outward[k]);
            // round the neck it faces away from it, a little upwards
            var round = new Vector3(path[k].At.X, 0, path[k].At.Z - axis.Z);
            if (round.LengthSquared() > 1e-4f)
                outward[k] = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(round) * 0.9f + Vector3.UnitY * 0.45f, outward[k], Math.Clamp((MathF.Abs(k - (count - 1) / 2f) - 12) / 8, 0, 1)));
            // hanging free it faces forward
            var free = Math.Clamp((nb - 12 - path[k].At.Y) / 10, 0, 1);
            outward[k] = Vector3.Normalize(Vector3.Lerp(outward[k], new Vector3(0.12f * MathF.Sign(path[k].At.X), 0, 1), free));
        }
        for (var pass = 0; pass < 30; pass++)
            for (var k = 1; k + 1 < count; k++) outward[k] = Vector3.Normalize(outward[k] * 2 + outward[k - 1] + outward[k + 1]);
        for (var k = 0; k < count; k++)
        {
            var along = Vector3.Normalize(path[Math.Min(count - 1, k + 1)].At - path[Math.Max(0, k - 1)].At);
            path[k].Out = Vector3.Normalize(outward[k] - along * Vector3.Dot(outward[k], along));
            path[k].Across = Vector3.Cross(along, path[k].Out);
        }
        return path;
    }

    /// <summary>Height of a wave with the given number of folds over a width whose line is as long as the cloth is wide.</summary>
    private static float WaveHeight(float cloth, float width, float folds)
    {
        float low = 0, high = cloth;
        for (var it = 0; it < 18; it++)
        {
            var a = (low + high) / 2;
            float sum = 0;
            for (var k = 0; k < 32; k++)
            {
                var slope = a * MathF.PI * folds / width * MathF.Sin((k + 0.5f) / 32 * MathF.Tau);
                sum += width / 32 * MathF.Sqrt(1 + slope * slope);
            }
            if (sum > cloth) high = a;
            else low = a;
        }
        return low;
    }

    private void WrapScarf(EvaluatedPiece piece, PieceMesh mesh, Vector3[] pos, Vector3[] nrm, bool[] ok)
    {
        var upright = piece.Bounds.Height >= piece.Bounds.Width;
        float x0 = mesh.Uv.Min(q => q.X), x1 = mesh.Uv.Max(q => q.X), y0 = mesh.Uv.Min(q => q.Y), y1 = mesh.Uv.Max(q => q.Y);
        var (length, cloth) = upright ? (y1 - y0, x1 - x0) : (x1 - x0, y1 - y0);
        var path = ScarfPath(length);
        var folds = Math.Clamp(MathF.Round(cloth / 9), 2, 5);
        // gathered round the neck, more open at the ends
        var section = new (float Width, float Height)[path.Length];
        for (var k = 0; k < path.Length; k++)
        {
            var out01 = Math.Clamp((MathF.Abs(k - (path.Length - 1) / 2f) - 12) / Math.Max(1, length / 2 - 12), 0, 1);
            var width = Math.Min(cloth * 0.95f, cloth * (0.42f + 0.2f * out01) + 0.5f);
            section[k] = (width, WaveHeight(cloth, width, folds));
        }
        for (var i = 0; i < pos.Length; i++)
        {
            var q = mesh.Uv[i];
            var s = upright ? y1 - q.Y : x1 - q.X;
            var across = (upright ? q.X - (x0 + x1) / 2 : q.Y - (y0 + y1) / 2) / cloth;
            var at = Math.Clamp(s / length * (path.Length - 1), 0, path.Length - 1.001f);
            var k = (int)at;
            var t = at - k;
            var (p, o, w) = (Vector3.Lerp(path[k].At, path[k + 1].At, t), Vector3.Lerp(path[k].Out, path[k + 1].Out, t), Vector3.Lerp(path[k].Across, path[k + 1].Across, t));
            var (width, height) = (section[k].Width + (section[k + 1].Width - section[k].Width) * t, section[k].Height + (section[k + 1].Height - section[k].Height) * t);
            // no two folds are alike: they wander along the scarf and differ in depth
            var place = across + 0.022f * MathF.Sin(9 * across + 0.09f * s) + 0.012f * MathF.Sin(0.17f * s + 2);
            var turn = MathF.Cos(MathF.Tau * folds * place + 0.6f * MathF.Sin(0.05f * s));
            // soft wool turns in a round bend, not in a crease
            var wave = 0.5f - 0.5f * turn * (1.5f - 0.5f * turn * turn);
            // round in section: the outer folds lie lower than the middle ones
            var round = (1 - 2.4f * across * across) * (1 + 0.18f * MathF.Sin(5 * across + 0.07f * s));
            var lift = height * wave * round;
            var at3 = p + w * (across * width) + o * lift;
            // the folds lie on each other on the body, too
            var clear = 0.5f + 0.4f * lift;
            for (var it = 0; it < 2; it++)
                if (_man.Sample(at3, out var n) is var d && d < clear) at3 += n * (clear - d);
            pos[i] = at3;
            nrm[i] = o;
            ok[i] = true;
        }
    }
}
