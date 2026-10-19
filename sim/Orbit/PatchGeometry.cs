// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 384: where on a patched segment the closest approach and (for a closed orbit) the farthest point are, and when. The closest approach
/// only counts when it happens while the path is inside the sphere (an escape path's periapsis lies before its entry and is not marked).
/// </summary>
public static class PatchGeometry
{
    /// <summary>Slack (s) for a periapsis that falls just outside the patch times.</summary>
    private const double TimeSlack = 1.0;

    /// <summary>Periapsis of the patch conic: distance from the body centre, time and body-relative position. False when it lies outside the time the path is in the sphere.</summary>
    public static bool TryPeriapsis(double mu, ForwardOrbitPath.Patch patch, out double radius, out double ut, out Vec3 position)
    {
        radius = 0;
        ut = 0;
        position = Vec3.Zero;
        var el = patch.Elements;
        if (mu <= 0 || !double.IsFinite(el.SemiMajorAxis) || !double.IsFinite(el.Eccentricity))
            return false;
        var n = TwoBody.MeanMotion(mu, el.SemiMajorAxis);
        if (!double.IsFinite(n) || n <= 0)
            return false;
        if (el.Eccentricity < 1.0)
        {
            var m = OrbitalMath.WrapTwoPi(el.MeanAnomaly + n * (patch.EntryUt - el.Epoch));
            ut = patch.EntryUt + OrbitalMath.WrapTwoPi(-m) / n;
        }
        else
        {
            var m = el.MeanAnomaly + n * (patch.EntryUt - el.Epoch);
            ut = patch.EntryUt - m / n;
        }
        var end = patch.ExitUt ?? double.PositiveInfinity;
        if (ut < patch.EntryUt - TimeSlack || ut > end + TimeSlack)
            return false;
        ut = System.Math.Max(patch.EntryUt, ut);
        if (patch.ExitUt is double exit)
            ut = System.Math.Min(exit, ut);
        radius = el.SemiMajorAxis * (1.0 - el.Eccentricity);
        position = TwoBody.StateFromElements(mu, el, ut).Position;
        return true;
    }

    /// <summary>Apoapsis of a closed patch conic (its distance, time, body-relative position). False for an open one.</summary>
    public static bool TryApoapsis(double mu, ForwardOrbitPath.Patch patch, out double radius, out double ut, out Vec3 position)
    {
        radius = 0;
        ut = 0;
        position = Vec3.Zero;
        var el = patch.Elements;
        if (mu <= 0 || el.Eccentricity >= 1.0 - 1e-10 || el.SemiMajorAxis <= 0)
            return false;
        var n = TwoBody.MeanMotion(mu, el.SemiMajorAxis);
        var m = OrbitalMath.WrapTwoPi(el.MeanAnomaly + n * (patch.EntryUt - el.Epoch));
        ut = patch.EntryUt + OrbitalMath.WrapTwoPi(System.Math.PI - m) / n;
        radius = TwoBody.ApoapsisRadius(el.SemiMajorAxis, el.Eccentricity);
        position = TwoBody.StateFromElements(mu, el, ut).Position;
        return true;
    }
}
