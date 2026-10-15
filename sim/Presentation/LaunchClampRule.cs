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

    /// <summary>Release clip time after <paramref name="deltaSeconds"/>, held at the clip's end.</summary>
    public static double AdvanceReleaseTime(double current, double deltaSeconds, double clipDuration) =>
        SysMath.Min(clipDuration, current + deltaSeconds);
}
