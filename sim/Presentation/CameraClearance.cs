// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 333: keeps an orbit camera out of the ground and out of buildings. The camera wants to sit at <c>desired</c>, a
/// distance from the <c>target</c> it looks at. Two rules, both shared by the heads:
/// <list type="number">
/// <item>The line of sight must be clear. A solid thing on the way from the target to the camera (a building, a ridge of
/// terrain) pulls the camera in, to just in front of it.</item>
/// <item>The camera stays a little above the ground wherever it ends up: an end point under <see cref="GroundClearanceMetres"/>
/// of height is lifted straight up to it, so the view skims the surface instead of going under it.</item>
/// </list>
/// The queries are the head's: the terrain height above the ground at a point, and the first solid thing along a ray.
/// </summary>
public static class CameraClearance
{
    /// <summary>How far above the ground the camera stays (m).</summary>
    public const double GroundClearanceMetres = 1.0;

    /// <summary>How far in front of a blocking surface the camera stops (m).</summary>
    public const double ObstacleMarginMetres = 0.5;

    /// <summary>Terrain samples along the line of sight at most (a ridge between two samples can still slip through, a metre-sized one never).</summary>
    public const int MaxTerrainSamples = 48;

    /// <summary>The nearest the camera may be pulled to its target (m): it never ends up inside what it looks at.</summary>
    public const double MinPulledDistanceMetres = 1.5;

    /// <summary>A target this far under the ground is not standing on it but a body's centre (a body focus): the rule leaves the camera alone (plan 342).</summary>
    public const double BuriedTargetMetres = 100.0;

    /// <param name="target">What the camera looks at.</param>
    /// <param name="desired">Where the orbit puts the camera.</param>
    /// <param name="up">Unit local up at the target (away from the body); the camera is lifted along it.</param>
    /// <param name="heightAboveGround">Height of a point above the terrain under it (m); negative inside the ground.</param>
    /// <param name="obstacleDistance">Distance along a ray (origin, unit direction, longest distance) to the first solid thing, or null when clear.</param>
    public static Vec3 Constrain(
        Vec3 target, Vec3 desired, Vec3 up,
        Func<Vec3, double> heightAboveGround,
        Func<Vec3, Vec3, double, double?>? obstacleDistance)
    {
        var offset = desired - target;
        var distance = offset.Magnitude;
        if (distance < 1e-6)
            return desired;
        // Plan 342: a camera orbiting the body's own centre looks through all of the terrain by construction; pulling it to the surface made a
        // body focus sit on the ground instead of at its framing distance.
        if (heightAboveGround(target) < -BuriedTargetMetres)
            return desired;
        var direction = offset / distance;
        var reach = distance;

        // 1. Solid things on the line of sight.
        if (obstacleDistance is not null && obstacleDistance(target, direction, distance + ObstacleMarginMetres) is double hit)
            reach = System.Math.Min(reach, System.Math.Max(MinPulledDistanceMetres, hit - ObstacleMarginMetres));

        // 2. Terrain between the target and the camera: stop before the first sample that is under the surface. A target that
        // is itself on the ground is tolerated (its own ground is the first sample), so a few centimetres of slack keep it from collapsing.
        var samples = System.Math.Clamp((int)System.Math.Ceiling(reach / 4.0), 4, MaxTerrainSamples);
        for (var i = 1; i <= samples; i++)
        {
            var t = reach * i / samples;
            var p = target + direction * t;
            if (heightAboveGround(p) < -0.05)
            {
                var previous = reach * (i - 1) / samples;
                reach = System.Math.Max(MinPulledDistanceMetres, previous - ObstacleMarginMetres);
                break;
            }
        }

        var position = target + direction * reach;

        // 3. Stay above the ground.
        var height = heightAboveGround(position);
        if (height < GroundClearanceMetres)
            position += up * (GroundClearanceMetres - height);
        return position;
    }
}
