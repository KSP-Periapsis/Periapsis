// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Orbit;

internal static class OrbitalMath
{
    public const double DegToRad = System.Math.PI / 180.0;
    public const double RadToDeg = 180.0 / System.Math.PI;
    public const double TwoPi = 2.0 * System.Math.PI;

    /// <summary>Near-circular / near-equatorial freeze threshold (docs/09 §2.2).</summary>
    public const double DegenerateEpsilon = 1e-10;

    public static double WrapTwoPi(double angle)
    {
        angle %= TwoPi;
        if (angle < 0)
            angle += TwoPi;
        return angle;
    }

    public static double WrapPi(double angle)
    {
        angle = WrapTwoPi(angle);
        if (angle > System.Math.PI)
            angle -= TwoPi;
        return angle;
    }

    public static double ClampAcos(double x) =>
        System.Math.Acos(System.Math.Clamp(x, -1.0, 1.0));
}
