namespace SewingCAD.Core.Rendering;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public Vec3 Normalized => Length < 1e-12 ? new Vec3(0, 0, 1) : this * (1 / Length);
    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    public static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    public static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;
}

/// <summary>
/// A simple parametric mannequin built from body measurements. World units are cm, Y up, Z towards the viewer (front),
/// X towards the mannequin's left (viewer's right). Floor at Y = 0.
/// </summary>
public sealed class BodyModel
{
    public double Height { get; }
    public double NeckBaseY { get; }
    public double ShoulderY { get; }
    public double ChestY { get; }
    public double WaistY { get; }
    public double HipY { get; }
    public double CrotchY { get; }
    public double NeckRadius { get; }
    public double ShoulderHalfWidth { get; }
    public double ArmLength { get; }
    public double UpperArmRadius { get; }
    public double WristRadius { get; }
    public double ThighRadius { get; }
    public double HeadRadius { get; }
    public bool Female { get; }
    /// <summary>Identifies the measurements the body was built from (for caching).</summary>
    public string Key { get; }

    private readonly List<(double Y, double A, double B, double Z)> _torso = [];

    private readonly (double A, double B, double Z)[] _slopes;

    /// <summary>Slopes of a monotone cubic through the sections: the body runs smoothly from one to the next, without ridges or overshoot.</summary>
    private static (double, double, double)[] Slopes(List<(double Y, double A, double B, double Z)> s)
    {
        double[] Of(Func<(double Y, double A, double B, double Z), double> value)
        {
            var m = new double[s.Count];
            for (var i = 1; i + 1 < s.Count; i++)
            {
                double h0 = s[i - 1].Y - s[i].Y, h1 = s[i].Y - s[i + 1].Y;
                var d0 = (value(s[i - 1]) - value(s[i])) / h0;
                var d1 = (value(s[i]) - value(s[i + 1])) / h1;
                if (d0 * d1 <= 0) continue;
                double w0 = 2 * h1 + h0, w1 = h1 + 2 * h0;
                m[i] = (w0 + w1) / (w0 / d0 + w1 / d1);
            }
            return m;
        }
        double[] a = Of(q => q.A), b = Of(q => q.B), z = Of(q => q.Z);
        return Enumerable.Range(0, s.Count).Select(i => (a[i], b[i], z[i])).ToArray();
    }

    /// <summary>The values with Polish measurement names also available under their English names.</summary>
    private static IReadOnlyDictionary<string, double> Canonical(IReadOnlyDictionary<string, double> m)
    {
        var d = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (en, pl) in SewingCAD.Core.Editing.NameLocalizer.Pairs)
            if (!m.ContainsKey(en) && m.TryGetValue(pl, out var v)) d[en] = v;
        if (d.Count == 0) return m;
        foreach (var kv in m) d.TryAdd(kv.Key, kv.Value);
        return d;
    }

    public BodyModel(IReadOnlyDictionary<string, double> m, bool female, double armAngle = RestArmAngle)
    {
        // measurements may be named in Polish (talia, biodra) when the project was made in the Polish UI
        m = Canonical(m);
        double M(string n, double male, double fem) => m.TryGetValue(n, out var v) && v > 0 ? v : female ? fem : male;
        Female = female;
        Key = (female ? "f" : "m") + string.Join(";", new[] { "height", "chest", "waist", "hip", "neck", "shoulder", "backLength", "armLength", "upperArm", "wrist", "thigh", "rise", "head", "inseam" }
            .Select(n => m.TryGetValue(n, out var v) ? v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "")) +
            ";" + armAngle.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        ArmAngle = armAngle;
        Height = M("height", 178, 166);
        var chest = M("chest", 100, 92);
        var waist = M("waist", 86, 74);
        var hip = M("hip", 100, 100);
        var neck = M("neck", 40, 35);
        var shoulder = M("shoulder", 15.5, 13);
        var backLength = M("backLength", 45, 41);
        ArmLength = M("armLength", 63, 58);
        var upperArm = M("upperArm", 32, 28);
        var wrist = M("wrist", 18, 16);
        var thigh = M("thigh", 58, 56);
        var rise = M("rise", 27, 26);
        var head = M("head", 57, 55);

        NeckBaseY = Height * 0.853; // cervicale (C7) height of an average adult
        NeckRadius = neck / (2 * Math.PI);
        ShoulderY = NeckBaseY - 5.5;
        ChestY = NeckBaseY - backLength * 0.42;
        WaistY = NeckBaseY - backLength;
        HipY = WaistY - 20;
        CrotchY = WaistY - rise;
        // the inside leg length, when known, decides the crotch height (rise then only shapes the hips)
        if (m.TryGetValue("inseam", out var inseam) && inseam > 40) CrotchY = (CrotchY + inseam + 1) / 2;
        ShoulderHalfWidth = NeckRadius + shoulder;
        UpperArmRadius = upperArm / (2 * Math.PI);
        WristRadius = wrist / (2 * Math.PI);
        ThighRadius = thigh / (2 * Math.PI);
        HeadRadius = head / (2 * Math.PI) * 1.05;

        var (ca, cb) = EllipseFromPerimeter(chest, female ? 1.35 : 1.45);
        var (wa, wb) = EllipseFromPerimeter(waist, 1.32);
        var (ha, hb) = EllipseFromPerimeter(hip, 1.38);
        // (height, half width, half depth, z centre offset)
        _torso.Add((NeckBaseY + 2, NeckRadius, NeckRadius, -0.5));
        _torso.Add((NeckBaseY - 0.5, NeckRadius + 2.2, NeckRadius + 1.4, -0.7));
        _torso.Add((NeckBaseY - 2.8, NeckRadius + shoulder * 0.55, cb * 0.7, -1.1));
        _torso.Add((ShoulderY, ShoulderHalfWidth - 2.5, cb * 0.86, -1));
        _torso.Add((ShoulderY - 5, ShoulderHalfWidth - 3, cb * 0.98, -0.6));
        _torso.Add((ChestY, ca, cb, female ? 0.6 : 0));
        _torso.Add(((ChestY + WaistY) / 2, (ca + wa) / 2 * 0.98, (cb + wb) / 2, 0.3));
        // seen from the side the small of the back is hollow and the seat stands out behind it; the seat and the thighs
        // (added by the mannequin) make up the rest of the hip measurement
        _torso.Add((WaistY, wa * 0.985, wb * 0.985, 0.9));
        _torso.Add((HipY, ha * 0.95, hb * 0.89, -0.5));
        _torso.Add((CrotchY, ha * 0.92, hb * 0.84, -0.6));
        _torso.Add((CrotchY - 40, ha * 1.02, hb * 0.95, -0.6)); // only used for long garments (skirt-like extrapolation)
        _slopes = Slopes(_torso);
    }

    /// <summary>Half axes of an ellipse with the given perimeter and width/depth ratio.</summary>
    public static (double A, double B) EllipseFromPerimeter(double perimeter, double ratio)
    {
        var r = 1 / ratio;
        var k = Math.PI * (3 * (1 + r) - Math.Sqrt((3 + r) * (1 + 3 * r)));
        var a = perimeter / k;
        return (a, a * r);
    }

    public static double EllipsePerimeter(double a, double b) =>
        Math.PI * (3 * (a + b) - Math.Sqrt((3 * a + b) * (a + 3 * b)));

    /// <summary>Torso cross-section at height y: (half width, half depth, z centre).</summary>
    public (double A, double B, double Z) TorsoSection(double y)
    {
        if (y >= _torso[0].Y) return (_torso[0].A, _torso[0].B, _torso[0].Z);
        for (var i = 1; i < _torso.Count; i++)
        {
            if (y >= _torso[i].Y)
            {
                var p = _torso[i - 1];
                var q = _torso[i];
                var h = p.Y - q.Y;
                var t = (y - q.Y) / h;
                var (sq, sp) = (_slopes[i], _slopes[i - 1]);
                double t2 = t * t, t3 = t2 * t;
                double Cubic(double from, double to, double slopeFrom, double slopeTo) =>
                    (2 * t3 - 3 * t2 + 1) * from + (t3 - 2 * t2 + t) * h * slopeFrom + (3 * t2 - 2 * t3) * to + (t3 - t2) * h * slopeTo;
                return (Cubic(q.A, p.A, sq.A, sp.A), Cubic(q.B, p.B, sq.B, sp.B), Cubic(q.Z, p.Z, sq.Z, sp.Z));
            }
        }
        var l = _torso[^1];
        return (l.A, l.B, l.Z);
    }

    /// <summary>Point on a (scaled) torso ellipse; angle 0 = centre front, +90° = mannequin's left side, 180° = centre back.</summary>
    public (Vec3 P, Vec3 N) TorsoPoint(double y, double angleDeg, double scale, double lift = 0)
    {
        var (a, b, z) = TorsoSection(y);
        a = a * scale + lift;
        b = b * scale + lift;
        var r = angleDeg * Math.PI / 180;
        var p = new Vec3(a * Math.Sin(r), y, z + b * Math.Cos(r));
        var n = new Vec3(Math.Sin(r) / a, 0, Math.Cos(r) / b).Normalized;
        return (p, n);
    }

    /// <summary>
    /// Converts an arc length measured along the scaled torso ellipse from the centre front (or, by symmetry, the centre back)
    /// towards the mannequin's left side into an angle in degrees (negative arcs give negative angles). Arcs beyond half the
    /// perimeter keep wrapping around.
    /// </summary>
    public double ArcToAngle(double y, double arc, double scale)
    {
        var (a, b, _) = TorsoSection(y);
        a *= scale;
        b *= scale;
        var sign = Math.Sign(arc);
        arc = Math.Abs(arc);
        const double step = 1.0; // degrees
        double acc = 0;
        double px = 0, pz = b;
        for (var deg = step; deg <= 360; deg += step)
        {
            var r = deg * Math.PI / 180;
            double cx = a * Math.Sin(r), cz = b * Math.Cos(r);
            var seg = Math.Sqrt((cx - px) * (cx - px) + (cz - pz) * (cz - pz));
            if (acc + seg >= arc) return sign * (deg - step + step * (seg < 1e-9 ? 0 : (arc - acc) / seg));
            acc += seg;
            px = cx;
            pz = cz;
        }
        return sign * 360;
    }

    // ----------------------------------------------------------------- limbs

    public Vec3 ShoulderJoint(int side) => new(side * (ShoulderHalfWidth - UpperArmRadius * 0.75), ShoulderY - UpperArmRadius - 0.3, -1);

    /// <summary>Unit direction of the arm (hanging slightly away from the body).</summary>
    public Vec3 ArmDirection(int side) => new Vec3(side * Math.Sin(ArmAngle * Math.PI / 180), -Math.Cos(ArmAngle * Math.PI / 180), 0.05).Normalized;

    /// <summary>Angle of the arms from vertical (an A pose leaves room for the cloth under the arms).</summary>
    public double ArmAngle { get; } = RestArmAngle;
    public const double RestArmAngle = 18;

    public double ArmRadius(double s)
    {
        var t = Math.Clamp(s / ArmLength, 0, 1);
        var elbow = UpperArmRadius * 0.82;
        return t < 0.5 ? UpperArmRadius + (elbow - UpperArmRadius) * (t / 0.5) : elbow + (WristRadius - elbow) * ((t - 0.5) / 0.5);
    }

    /// <summary>Point on an arm tube: s = distance along the arm from the shoulder joint, angle 0 = outer side (away from body), ±180 = inner.</summary>
    public (Vec3 P, Vec3 N) ArmPoint(int side, double s, double angleDeg, double scale, double lift = 0)
    {
        var o = ShoulderJoint(side);
        var d = ArmDirection(side);
        var outward = new Vec3(side * Math.Cos(ArmAngle * Math.PI / 180), Math.Sin(ArmAngle * Math.PI / 180) * side * side, 0).Normalized;
        // make outward perpendicular to d
        outward = (outward - d * Vec3.Dot(outward, d)).Normalized;
        var fwd = Vec3.Cross(outward, d).Normalized * -side;
        if (fwd.Z < 0) fwd = -fwd;
        var r = ArmRadius(Math.Max(0, s)) * scale + lift;
        var ang = angleDeg * Math.PI / 180;
        var n = (outward * Math.Cos(ang) + fwd * Math.Sin(ang) * side).Normalized;
        var center = o + d * s;
        // round the shoulder cap: above the joint, curve the tube inwards over the shoulder
        if (s < 0) center = o + new Vec3(-side * Math.Abs(s) * 0.4, -s * 0.9, 0);
        return (center + n * r, n);
    }

    public Vec3 HipJoint(int side) => new(side * TorsoSection(CrotchY).A * 0.48, CrotchY + 4, -0.6);

    public double LegRadius(double s)
    {
        var len = CrotchY + 4;
        var t = Math.Clamp(s / len, 0, 1);
        var knee = ThighRadius * 0.62;
        var ankle = ThighRadius * 0.38;
        return t < 0.48 ? ThighRadius + (knee - ThighRadius) * (t / 0.48) : knee + (ankle - knee) * ((t - 0.48) / 0.52);
    }

    /// <summary>Point on a leg tube: s = distance down from the hip joint; angle 0 = front of the leg, +90 = outer side, -90 = inner side.</summary>
    public (Vec3 P, Vec3 N) LegPoint(int side, double s, double angleDeg, double scale, double lift = 0)
    {
        var o = HipJoint(side);
        var ang = angleDeg * Math.PI / 180;
        var n = new Vec3(side * Math.Sin(ang), 0, Math.Cos(ang));
        var r = LegRadius(s) * scale + lift;
        var c = new Vec3(o.X + side * s * 0.03, o.Y - s, o.Z);
        return (c + n * r, n);
    }

    public Vec3 HeadCenter => new(0, NeckBaseY + 6 + HeadRadius, 0.5);
}
