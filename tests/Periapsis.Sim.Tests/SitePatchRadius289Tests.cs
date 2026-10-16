// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 289: a reported site hit is extended as a plane over a patch. A take-off roll carries the wheel several metres from the
/// reported point between reports, so the patch must grow with speed, or the paving is dropped and the wheel reports terrain.
/// </summary>
public class SitePatchRadius289Tests
{
    [Fact]
    public void AtRestThePatchIsTheBaseRadius()
    {
        Assert.Equal(DemoFreePlaySession.SiteSurfacePatchRadiusMetres, DemoFreePlaySession.SitePatchRadiusMetres(0, 0.1, 0.05), 9);
    }

    [Fact]
    public void ARollingWheelStaysInsideItsPatch()
    {
        // 130 m/s (the Aeris at 780 m), hit one 0.02 s step old, 0.02 s step to take: the wheel is 5.2 m from the reported point.
        const double speed = 130.0;
        var travelled = speed * 0.04;
        var point = new Vec3(0, 0, 600000);
        var normal = new Vec3(0, 0, 1);
        var wheel = new Vec3(travelled, 0, 600000.5);

        var oldPatch = new BoundedPlaneGroundProbe(point, normal, DemoFreePlaySession.SiteSurfacePatchRadiusMetres);
        Assert.False(oldPatch.TryCast(wheel, new Vec3(0, 0, -1), 5, out _));

        var patch = new BoundedPlaneGroundProbe(point, normal, DemoFreePlaySession.SitePatchRadiusMetres(speed, 0.02, 0.02));
        Assert.True(patch.TryCast(wheel, new Vec3(0, 0, -1), 5, out var hit));
        Assert.Equal(0.5, hit.Distance, 6);
    }
}
