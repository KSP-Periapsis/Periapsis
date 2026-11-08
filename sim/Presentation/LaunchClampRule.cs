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

    /// <summary>
    /// Plan 1580: how many sections make the tower when each section starts <paramref name="pitchMetres"/> below the one above it (a lattice girder whose last bay is
    /// meant to be overlapped by the next section's first bay, so the pitch is shorter than <paramref name="meshLengthMetres"/>): the stack is
    /// <c>(count - 1) * pitch + length</c> tall, and the count is the one whose height is nearest the drop, at least one. A pitch equal to the length is the plan 410 rule.
    /// </summary>
    public static int TowerStackCount(double headToGroundMetres, double pitchMetres, double meshLengthMetres) =>
        (int)SysMath.Max(1.0, SysMath.Round((headToGroundMetres - meshLengthMetres) / pitchMetres) + 1.0);

    /// <summary>The scale along the length of a stack of <paramref name="sectionCount"/> sections at <paramref name="pitchMetres"/> that reaches the ground exactly.</summary>
    public static double TowerStackScale(double headToGroundMetres, int sectionCount, double pitchMetres, double meshLengthMetres, double minScale = MinTowerScale) =>
        SysMath.Max(minScale, headToGroundMetres / ((SysMath.Max(1, sectionCount) - 1) * pitchMetres + meshLengthMetres));

    /// <summary>Two lattice nodes closer than this along the girder are one node (m).</summary>
    public const double NodeClusterGapMetres = 0.2;

    /// <summary>A vertex is part of a lattice node (a bracket) when its reach from the tower's axis is at least this share of the mesh's widest reach.</summary>
    public const double NodeReachShare = 0.99;

    /// <summary>
    /// Plan 1580: the distance from one stacked section to the next, read from the girder mesh's own lattice. Each vertex is a (z, reach) pair: z the distance below the truss
    /// origin along the tower, reach the distance from the tower's axis. The lattice nodes (brackets) are the clusters of vertices that reach the mesh's widest. A girder
    /// whose last bay is a bare stub (the ReStock one: nodes every 1 m, its 3 m mesh ending in an empty bay) is meant to have the next section start on its last node, so the
    /// pitch is that node's z: the stub is overlapped by the next section's first bay and every node of the stack is one lattice step from the next. A mesh whose only nodes
    /// are its two ends (the stock girder, a texture tube) gets its own length, as does one whose last node leaves less than a third of the mesh.
    /// </summary>
    public static double SectionPitch(System.Collections.Generic.IReadOnlyList<(double Z, double Reach)> vertices, double meshLengthMetres)
    {
        var widest = 0.0;
        foreach (var v in vertices)
            widest = SysMath.Max(widest, v.Reach);
        if (widest <= 0.0)
            return meshLengthMetres;
        var zs = new System.Collections.Generic.List<double>();
        foreach (var v in vertices)
        {
            if (v.Reach >= NodeReachShare * widest)
                zs.Add(v.Z);
        }
        if (zs.Count == 0)
            return meshLengthMetres;
        zs.Sort();
        var last = zs.Count - 1;
        var first = last;
        while (first > 0 && zs[first] - zs[first - 1] < NodeClusterGapMetres)
            first--;
        var sum = 0.0;
        for (var i = first; i <= last; i++)
            sum += zs[i];
        var node = sum / (last - first + 1);
        if (node >= meshLengthMetres - NodeClusterGapMetres || node < meshLengthMetres / 3.0)
            return meshLengthMetres;
        return node;
    }

    /// <summary>Release clip time after <paramref name="deltaSeconds"/>, held at the clip's end.</summary>
    public static double AdvanceReleaseTime(double current, double deltaSeconds, double clipDuration) =>
        SysMath.Min(clipDuration, current + deltaSeconds);
}
