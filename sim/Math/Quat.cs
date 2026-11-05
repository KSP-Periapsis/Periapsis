// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Math;

/// <summary>
/// Double-precision unit quaternion for assembly poses.
/// Component order for craft <c>rot = x,y,z,w</c> (docs/01 craft samples): <b>X, Y, Z, W</b>.
/// </summary>
public readonly struct Quat : IEquatable<Quat>
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double W { get; }

    public Quat(double x, double y, double z, double w)
    {
        X = x;
        Y = y;
        Z = z;
        W = w;
    }

    /// <summary>Identity rotation (x,y,z,w) = (0,0,0,1).</summary>
    public static Quat Identity => new(0, 0, 0, 1);

    /// <summary>Parse craft-style <c>x,y,z,w</c> (whitespace after commas OK). Null if invalid.</summary>
    public static Quat? TryParseCraft(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var parts = raw.Split(',');
        if (parts.Length != 4)
            return null;
        if (!double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var x)
            || !double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var y)
            || !double.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var z)
            || !double.TryParse(parts[3].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var w))
            return null;
        return new Quat(x, y, z, w);
    }

    public static Quat FromCraftComponents(double x, double y, double z, double w) => new(x, y, z, w);

    /// <summary>Unit quaternion for rotation of <paramref name="angleRadians"/> about axis.</summary>
    public static Quat FromAxisAngle(Vec3 axis, double angleRadians)
    {
        var a = axis.Normalized;
        if (a.SqrMagnitude == 0)
            return Identity;
        var half = 0.5 * angleRadians;
        var s = System.Math.Sin(half);
        return new Quat(a.X * s, a.Y * s, a.Z * s, System.Math.Cos(half));
    }

    /// <summary>
    /// Spherical interpolation from <paramref name="a"/> (t = 0) to <paramref name="b"/> (t = 1) along the shorter arc (plan 1485: a drawn pose between two physics ticks).
    /// Falls back to a normalised linear blend when the two are nearly the same rotation.
    /// </summary>
    public static Quat Slerp(Quat a, Quat b, double t)
    {
        var dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
        var sign = 1.0;
        if (dot < 0.0)
        {
            dot = -dot;
            sign = -1.0;
        }
        double wa, wb;
        if (dot > 0.9995)
        {
            wa = 1.0 - t;
            wb = t * sign;
        }
        else
        {
            var theta = System.Math.Acos(dot);
            var sinTheta = System.Math.Sin(theta);
            wa = System.Math.Sin((1.0 - t) * theta) / sinTheta;
            wb = System.Math.Sin(t * theta) / sinTheta * sign;
        }
        return new Quat(a.X * wa + b.X * wb, a.Y * wa + b.Y * wb, a.Z * wa + b.Z * wb, a.W * wa + b.W * wb).Normalized;
    }

    public Quat Normalized
    {
        get
        {
            var n = System.Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
            if (n < 1e-30)
                return Identity;
            return new Quat(X / n, Y / n, Z / n, W / n);
        }
    }

    /// <summary>Hamilton product: apply <paramref name="b"/> then <paramref name="a"/> (a * b).</summary>
    public static Quat operator *(Quat a, Quat b) =>
        new(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    /// <summary>Rotate vector by this quaternion (assumes unit quat for pure rotation).</summary>
    public Vec3 Rotate(Vec3 v)
    {
        // t = 2 * cross(q.xyz, v); v' = v + q.w * t + cross(q.xyz, t)
        var qv = new Vec3(X, Y, Z);
        var t = Vec3.Cross(qv, v) * 2.0;
        return v + t * W + Vec3.Cross(qv, t);
    }

    /// <summary>
    /// Conjugate (negate vector part). For unit quaternions this is also the inverse.
    /// </summary>
    public Quat Conjugate => new(-X, -Y, -Z, W);

    /// <summary>
    /// Inverse rotation. Assumes unit quaternion (returns conjugate).
    /// </summary>
    public Quat Inverse => Conjugate;

    /// <summary>
    /// Convert this sim-frame quaternion (right-handed, +Z up) to Unity-frame components
    /// (left-handed, +Y up). The Y↔Z axis relabelling plus handedness flip means the X
    /// component is negated and Y/Z are swapped: <c>(-x, z, y, w)</c>.
    /// Returns a Quat whose X/Y/Z/W can be read directly into a Unity Quaternion constructor.
    /// See docs/09-simulation-core.md §1.1.1.
    /// </summary>
    public Quat ToUnityHandedness() => new(-X, Z, Y, W);

    public bool Equals(Quat other) =>
        X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z) && W.Equals(other.W);

    public override bool Equals(object? obj) => obj is Quat o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z, W);
    public override string ToString() => $"({X}, {Y}, {Z}, {W})";
}
