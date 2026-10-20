// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Where the pad's and the runway's spawn markers are in the space-centre's own metres at the levels the buildings are built at (plan 417): the launch pad's marker anchors the site on the sim's pad,
/// the runway's two end markers lie along the strip. The three differ from level to level (docs/17 section 7.1; the strip's west end is at x = -1153, -1185 and -1303 for levels 1 to 3), so a
/// runway launch at any level but the top one needs these rather than the measured level-3 constants. Taken from the install's markers (<c>FacilitySiteSource.TryGetSpawnMarkerSiteOffset</c>) by the head.
/// </summary>
public readonly record struct RunwaySiteMarkers((double X, double Y, double Z) PadMarker, (double X, double Y, double Z) End09, (double X, double Y, double Z) End27);

/// <summary>The two ends of the runway strip in body-fixed metres, as the drawn markers stand.</summary>
/// <param name="Threshold">The west end (<c>End09</c>), where a runway launch starts.</param>
/// <param name="FarEnd">The east end (<c>End27</c>), which the craft is aimed at.</param>
public readonly record struct RunwayStrip(Vec3 Threshold, Vec3 FarEnd);

/// <summary>
/// The runway launch at any facility level (plan 417; closes the tier 1 and 2 stand-off in known-bugs). The site is a flat plane laid tangent at the pad marker, so a marker's body-fixed place is
/// <see cref="SpaceCentreSiteFrame.LocalToBodyFixed"/> of its site offset (the drawn strip, curvature included), and the craft starts a little above that point along the local vertical.
/// </summary>
public static class RunwayStripRules
{
    /// <summary>The strip for these markers when the site hangs off the sim's pad position <paramref name="padBodyFixed"/>.</summary>
    public static RunwayStrip Resolve(Vec3 padBodyFixed, RunwaySiteMarkers markers)
    {
        var frame = SpaceCentreSiteFrame.Create(new GVec(padBodyFixed.X, padBodyFixed.Y, padBodyFixed.Z), markers.PadMarker);
        var a = frame.LocalToBodyFixed(markers.End09);
        var b = frame.LocalToBodyFixed(markers.End27);
        return new RunwayStrip(new Vec3(a.X, a.Y, a.Z), new Vec3(b.X, b.Y, b.Z));
    }

    /// <summary>
    /// The spawn position (the threshold raised by <paramref name="clearanceMetres"/> along the local vertical) and the nose (along the strip, levelled at the threshold), as
    /// <see cref="DemoFreePlaySession.ResolveRunwayBodyFixedPosition"/> and <see cref="DemoFreePlaySession.ResolveRunwayNoseBodyFixed"/> give them for the level-3 strip.
    /// </summary>
    public static (Vec3 Spawn, Vec3 Nose) SpawnOf(RunwayStrip strip, double clearanceMetres)
    {
        var up = strip.Threshold.Normalized;
        var spawn = strip.Threshold + up * clearanceMetres;
        var along = strip.FarEnd - strip.Threshold;
        var level = along - up * Vec3.Dot(along, up);
        var nose = level.SqrMagnitude > 1e-12 ? level.Normalized : Vec3.UnitX;
        return (spawn, nose);
    }
}
