// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Collision;

/// <summary>
/// Plan 440: a ground probe over a facility collision world (runway, pad, building tops): the nearest upward-facing surface along the ray.
/// The person outside stands on this where it finds something and on the drawn terrain where it does not.
/// </summary>
public sealed class WorldGroundProbe : IGroundProbe
{
    /// <summary>Smallest dot(surface normal, up) a hit may have to count as ground: walls are not.</summary>
    public const double MinFacing = 0.5;

    private readonly FacilityCollisionWorld _world;

    public WorldGroundProbe(FacilityCollisionWorld world) => _world = world ?? throw new ArgumentNullException(nameof(world));

    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        hit = default;
        if (maxLength <= 0 || !_world.TryRaycast(origin, unitDirection, maxLength, out var h, MinFacing))
            return false;
        hit = new GroundHit(h.Point, h.Normal.Normalized, h.Distance);
        return true;
    }
}
