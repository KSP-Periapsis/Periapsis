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
    /// True when the camera is close enough for terrain. Both distances must be in the same unit; the focus condition
    /// (only the focused body) stays with the head.
    /// </summary>
    public static bool WantsTerrain(
        double cameraDistanceFromCentre, double bodyRadius, double multiplier = DefaultDistanceMultiplier) =>
        cameraDistanceFromCentre < multiplier * bodyRadius;
}
