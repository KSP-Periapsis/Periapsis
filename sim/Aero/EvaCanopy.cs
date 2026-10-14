// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>
/// The drag of the canopy a person outside carries (plan 196): a drag cube sampled with the flow along the person's own up
/// axis, through the same <see cref="DragCubeSampler"/> every part uses.
/// </summary>
public static class EvaCanopy
{
    /// <summary>
    /// The canopy force on the person, in the frame <paramref name="velocityRelativeToAir"/> is given in.
    /// </summary>
    /// <param name="cube">The cube for the canopy's phase (<see cref="DragCubeBlend.ForParachuteState"/>).</param>
    /// <param name="velocityRelativeToAir">The person's velocity relative to the air, m/s.</param>
    /// <param name="personUp">The person's up axis (+Y of their attitude) in the same frame; the canopy hangs along it.</param>
    /// <param name="density">Air density, kg/m^3.</param>
    /// <param name="mach">Mach number.</param>
    /// <param name="physics">Global drag scalars and curves.</param>
    /// <remarks>
    /// The flow is taken along the person's up axis <c>[H]</c> (plan 196): in the cube's part frame the velocity is <c>-Y</c> when
    /// the person moves against their up axis (hanging below the canopy, descending) and <c>+Y</c> when they move along it. The
    /// sampler's force is antiparallel to that flow; the force returned here is the same magnitude antiparallel to the actual
    /// relative velocity, so a sideways airflow is slowed in its own direction rather than turned.
    /// </remarks>
    public static Vec3 Force(DragCube cube, Vec3 velocityRelativeToAir, Vec3 personUp, double density, double mach, PhysicsConfig physics)
    {
        var speed = velocityRelativeToAir.Magnitude;
        if (speed <= 0 || density <= 0)
            return Vec3.Zero;
        var flowAlongUp = Vec3.Dot(velocityRelativeToAir, personUp) >= 0 ? 1.0 : -1.0;
        var sample = DragCubeSampler.Sample(cube, new Vec3(0, flowAlongUp, 0), speed, mach, density, physics);
        return velocityRelativeToAir.Normalized * -sample.Force.Magnitude;
    }
}
