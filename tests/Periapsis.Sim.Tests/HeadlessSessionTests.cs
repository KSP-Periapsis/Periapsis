// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Smoke for the same policy as tools/Headless (no tools project reference).</summary>
public class HeadlessSessionSmokeTests
{
    [Fact]
    public void Ten_rails_steps_circular_stays_on_radius()
    {
        const double mu = 1e14;
        const double R = 6e6;
        const double h = 200_000;
        var body = new BodyRecord(1, mu, 1e12, null, R);
        var world = new SimWorld(new[] { body }, new Dictionary<int, Vec3> { [1] = Vec3.Zero }, 0);
        world.AddVessel(new RailsVessel(1, new OrbitalElements(R + h, 0, 0, 0, 0, 0, 0, 1), 0, "HeadlessProbe"));

        for (var i = 0; i < 10; i++)
            world.AdvanceRails(1.0, 1.0);

        Assert.Equal(10, world.UniversalTime, precision: 6);
        var st = world.Vessels[0].Vessel.RelativeState(mu);
        Assert.Equal(R + h, st.Position.Magnitude, precision: 0);
    }
}
