// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// A launch clamp's geometric rule (plan 078 / 264): how far the tower must stretch to reach the ground from its head, and the
/// release clip's time. The ground height under the head comes from the head (a ray cast in Unity, the facility collision world or
/// the drawn deck in Godot); the rule only takes the resulting distance. Numbers are the install-measured ones from docs/21 §3.6.
/// </summary>
public static class LaunchClampRule
{
    /// <summary>How far the grey anchor box's top stands above the ground (m). Our choice.</summary>
    public const double AnchorProtrusionMetres = 0.1;

    /// <summary>Shortest truss scale along its length. Our choice; keeps a clamp mounted at ground level visible.</summary>
    public const double MinTowerScale = 0.05;

    /// <summary>Stored length of the truss mesh along its local -Y (m), from the install's mesh bounds.</summary>
    public const double TowerMeshLengthMetres = 2.54;

    /// <summary>How far above the head a ground probe starts (m). Our choice.</summary>
    public const double GroundProbeStartMetres = 50.0;

    /// <summary>Ground probe length (m). Our choice.</summary>
    public const double GroundProbeLengthMetres = 500.0;

    /// <summary>Truss scale along its length so its mesh reaches from the head down <paramref name="headToGroundMetres"/>.</summary>
    public static double TowerScale(
        double headToGroundMetres, double minScale = MinTowerScale, double meshLengthMetres = TowerMeshLengthMetres) =>
        SysMath.Max(minScale, headToGroundMetres / meshLengthMetres);

    /// <summary>
    /// Plan 410: how many copies of the lattice section make the tower. The original does not stretch one lattice over the whole drop; the section the model ships (one
    /// <see cref="TowerMeshLengthMetres"/> girder whose texture repeats) is stacked, so the count is the nearest whole number of sections to the drop, at least one.
    /// </summary>
    public static int TowerSectionCount(double headToGroundMetres, double meshLengthMetres = TowerMeshLengthMetres) =>
        (int)SysMath.Max(1.0, SysMath.Round(headToGroundMetres / meshLengthMetres));

    /// <summary>The small scale along the length each of <paramref name="sectionCount"/> sections takes so the stack reaches the ground exactly (0.5 to 1.5 for one section, 0.75 to 1.25 for two, and so on).</summary>
    public static double TowerSectionScale(double headToGroundMetres, int sectionCount, double minScale = MinTowerScale, double meshLengthMetres = TowerMeshLengthMetres) =>
        SysMath.Max(minScale, headToGroundMetres / (SysMath.Max(1, sectionCount) * meshLengthMetres));

    /// <summary>Release clip time after <paramref name="deltaSeconds"/>, held at the clip's end.</summary>
    public static double AdvanceReleaseTime(double current, double deltaSeconds, double clipDuration) =>
        SysMath.Min(clipDuration, current + deltaSeconds);
}
