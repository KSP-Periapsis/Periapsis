// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 1581: Lambert's problem by universal variables (the textbook bisection on the universal variable z): the conic about a body of <c>mu</c> from <c>r1</c> to <c>r2</c> in a given time,
/// travelling the prograde way about <c>normal</c>. Returns the velocity at both ends. Used by the transfer planner's search over departure time and flight time.
/// </summary>
public static class Lambert
{
    /// <summary>
    /// The departure and arrival velocities of the conic from <paramref name="r1"/> to <paramref name="r2"/> in <paramref name="seconds"/>, turning counter-clockwise about <paramref name="normal"/>
    /// (the transfer angle is under 180 degrees when <c>r1 x r2</c> points along it, over otherwise). False when no such conic exists or the geometry is degenerate (the two on a line through the centre).
    /// </summary>
    public static bool TrySolve(double mu, Vec3 r1, Vec3 r2, double seconds, Vec3 normal, out Vec3 v1, out Vec3 v2)
    {
        v1 = default;
        v2 = default;
        var m1 = r1.Magnitude;
        var m2 = r2.Magnitude;
        if (!(m1 > 0.0) || !(m2 > 0.0) || !(seconds > 0.0) || !(mu > 0.0))
            return false;
        var cosTheta = System.Math.Clamp(Vec3.Dot(r1, r2) / (m1 * m2), -1.0, 1.0);
        var theta = System.Math.Acos(cosTheta);
        if (Vec3.Dot(Vec3.Cross(r1, r2), normal) < 0.0)
            theta = OrbitalMath.TwoPi - theta;
        var sinTheta = System.Math.Sin(theta);
        if (System.Math.Abs(sinTheta) < 1e-4)
            return false;
        var a = sinTheta * System.Math.Sqrt(m1 * m2 / (1.0 - System.Math.Cos(theta)));
        var sqrtMu = System.Math.Sqrt(mu);

        double Y(double z)
        {
            StumpffSC(z, out var s, out var c);
            return m1 + m2 + a * (z * s - 1.0) / System.Math.Sqrt(c);
        }

        double F(double z)
        {
            StumpffSC(z, out var s, out var c);
            var y = Y(z);
            return System.Math.Pow(y / c, 1.5) * s + a * System.Math.Sqrt(y) - sqrtMu * seconds;
        }

        var hi = 4.0 * System.Math.PI * System.Math.PI - 1e-6;
        var lo = -40.0;
        // y must be positive: raise the lower end until it is (it is already for a transfer angle under 180 degrees).
        var guard = 0;
        while (Y(lo) <= 0.0 && guard++ < 400)
            lo += 0.25 * System.Math.Max(1.0, System.Math.Abs(lo));
        if (guard >= 400 || Y(lo) <= 0.0)
            return false;
        var flo = F(lo);
        var fhi = F(hi);
        if (!double.IsFinite(flo) || !double.IsFinite(fhi) || flo > 0.0 || fhi < 0.0)
            return false;
        for (var i = 0; i < 200; i++)
        {
            var mid = 0.5 * (lo + hi);
            var fm = F(mid);
            if (fm < 0.0)
                lo = mid;
            else
                hi = mid;
            if (hi - lo < 1e-12 * System.Math.Max(1.0, System.Math.Abs(mid)))
                break;
        }
        var z = 0.5 * (lo + hi);
        var yy = Y(z);
        if (!(yy > 0.0))
            return false;
        var f = 1.0 - yy / m1;
        var g = a * System.Math.Sqrt(yy / mu);
        var gDot = 1.0 - yy / m2;
        if (!(System.Math.Abs(g) > 0.0))
            return false;
        v1 = (r2 - r1 * f) / g;
        v2 = (r2 * gDot - r1) / g;
        return double.IsFinite(v1.X + v1.Y + v1.Z) && double.IsFinite(v2.X + v2.Y + v2.Z);
    }

    private static void StumpffSC(double z, out double s, out double c)
    {
        if (z > 1e-8)
        {
            var q = System.Math.Sqrt(z);
            s = (q - System.Math.Sin(q)) / (q * q * q);
            c = (1.0 - System.Math.Cos(q)) / z;
        }
        else if (z < -1e-8)
        {
            var q = System.Math.Sqrt(-z);
            s = (System.Math.Sinh(q) - q) / (q * q * q);
            c = (System.Math.Cosh(q) - 1.0) / -z;
        }
        else
        {
            s = 1.0 / 6.0;
            c = 0.5;
        }
    }
}
