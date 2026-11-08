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
        => TrySolve(mu, r1, r2, seconds, normal, 0, false, out v1, out v2);

    /// <summary>
    /// Plan 1584: as above for a conic that goes <paramref name="revolutions"/> whole turns about the centre before it arrives (zero: the direct one). A multi-turn flight time has two conics
    /// (a flatter and a rounder one): <paramref name="upperBranch"/> picks the one with the larger universal variable (the rounder, shorter-period one).
    /// A phasing transfer between near-equal orbits is one of these.
    /// </summary>
    public static bool TrySolve(double mu, Vec3 r1, Vec3 r2, double seconds, Vec3 normal, int revolutions, bool upperBranch, out Vec3 v1, out Vec3 v2)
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

        double hi, lo;
        var increasing = true; // F rises through zero between lo and hi (the direct conic and a multi-turn one's upper branch)
        if (revolutions <= 0)
        {
            hi = 4.0 * System.Math.PI * System.Math.PI - 1e-6;
            lo = -40.0;
            // y must be positive: raise the lower end until it is (it is already for a transfer angle under 180 degrees).
            var guard = 0;
            while (Y(lo) <= 0.0 && guard++ < 400)
                lo += 0.25 * System.Math.Max(1.0, System.Math.Abs(lo));
            if (guard >= 400 || Y(lo) <= 0.0)
                return false;
        }
        else
        {
            var twoPi = 2.0 * System.Math.PI;
            var zLo = twoPi * revolutions * twoPi * revolutions * (1.0 + 1e-9) + 1e-9;
            var zHi = twoPi * (revolutions + 1) * twoPi * (revolutions + 1) * (1.0 - 1e-9) - 1e-9;
            // The flight time as a function of z falls to a minimum and rises again; the conics of a longer time lie either side of it.
            double Ft(double z)
            {
                var y = Y(z);
                if (!(y > 0.0))
                    return double.PositiveInfinity;
                var f = F(z);
                return double.IsFinite(f) ? f : double.PositiveInfinity;
            }
            double a0 = zLo, b0 = zHi;
            for (var i = 0; i < 80; i++)
            {
                var m1z = a0 + (b0 - a0) / 3.0;
                var m2z = b0 - (b0 - a0) / 3.0;
                if (Ft(m1z) < Ft(m2z))
                    b0 = m2z;
                else
                    a0 = m1z;
            }
            var zMin = 0.5 * (a0 + b0);
            if (!(Ft(zMin) < 0.0))
                return false;
            if (upperBranch)
            {
                lo = zMin;
                hi = zHi;
            }
            else
            {
                lo = zLo;
                hi = zMin;
                increasing = false;
            }
            if (!(Ft(increasing ? hi : lo) > 0.0))
                return false;
        }
        if (revolutions <= 0)
        {
            var flo = F(lo);
            var fhi = F(hi);
            if (!double.IsFinite(flo) || !double.IsFinite(fhi) || flo > 0.0 || fhi < 0.0)
                return false;
        }
        for (var i = 0; i < 200; i++)
        {
            var mid = 0.5 * (lo + hi);
            var fm = revolutions <= 0 ? F(mid) : (Y(mid) > 0.0 ? F(mid) : double.PositiveInfinity);
            // Where F rises, a negative value is below the root; where it falls (the lower branch), a positive one is.
            var below = increasing ? fm < 0.0 : fm > 0.0;
            if (below)
                lo = mid;
            else
                hi = mid;
            if (hi - lo < 1e-11 * System.Math.Max(1.0, System.Math.Abs(mid)))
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
