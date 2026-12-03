// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// When a head draws a body as quadtree terrain instead of its far-away globe (plan 058, moved here by plan 261 so both heads
/// use one rule).
/// </summary>
public static class TerrainDisplayRule
{
    /// <summary>
    /// Camera distance from the body centre, as a multiple of the body radius, below which terrain is drawn
    /// (1.17 is about 100 km altitude on the home body).
    /// </summary>
    public const double DefaultDistanceMultiplier = 1.17;

    /// <summary>
    /// Bodies with a sea: water at the datum over their terrain, drawn by the heads and acted on by the sim (contact floored at the datum, buoyancy). The home body, the
    /// veiled world and the ocean moon: the three bodies whose scene carries a "&lt;Body&gt;Ocean" root (<c>ProceduralTerrainReader</c>). Plan 1623: this was the home body
    /// only while the sim floored every mapped body at the datum, so a craft on the veiled world's sea floated over a drawn sea floor up to 1.5 km down (issue 8).
    /// </summary>
    public static readonly IReadOnlyCollection<int> OceanBodyIds = new[] { 5, 3, 12 };

    /// <summary>
    /// Plan 1646: a body drawn with water at its datum: a stock sea body (<see cref="OceanBodyIds"/>) or a planet pack body whose surface says it has an
    /// ocean (<see cref="Periapsis.Data.Scene.BodySurface.HasOcean"/>, read once per config database). The heads ask this, not the list.
    /// </summary>
    public static bool IsOceanBody(int bodyId) =>
        OceanBodyIds.Contains(bodyId) || Periapsis.Data.Scene.BodySurfaces.For(bodyId) is { HasOcean: true };

    /// <summary>
    /// True when the camera is close enough for terrain. Both distances must be in the same unit; the focus condition
    /// (only the focused body) stays with the head.
    /// </summary>
    public static bool WantsTerrain(
        double cameraDistanceFromCentre, double bodyRadius, double multiplier = DefaultDistanceMultiplier) =>
        cameraDistanceFromCentre < multiplier * bodyRadius;

    /// <summary>
    /// Plan 1669 (owner): seconds of real time ahead of the show threshold from which a body's terrain is built hidden. A descent at time warp (the player warps low, timing the suicide burn)
    /// covers the fixed band (<paramref name="bandDistance"/>) in a second or two; the build is a step a frame plus the first chunks' bakes, so it starts this long before it is needed.
    /// </summary>
    public const double PrebuildLeadSeconds = 15.0;

    /// <summary>
    /// Plan 1669: true when a body's terrain should be built (hidden) now: the camera is inside the show distance or the fixed prebuild band, or, closing on the body at
    /// <paramref name="closingSpeed"/> (metres of camera distance per second of real time, warp included; zero or less when not closing), it reaches the show distance within
    /// <paramref name="leadSeconds"/>.
    /// </summary>
    public static bool WantsPrebuild(double cameraDistanceFromCentre, double showDistance, double bandDistance, double closingSpeed, double leadSeconds = PrebuildLeadSeconds)
    {
        if (cameraDistanceFromCentre < showDistance || cameraDistanceFromCentre < bandDistance)
            return true;
        return closingSpeed > 0 && (cameraDistanceFromCentre - showDistance) < closingSpeed * leadSeconds;
    }
}
