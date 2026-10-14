// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

public class FlightControlsTests
{
    [Fact]
    public void Ninety_degree_pitch_about_right_maps_forward_onto_minus_Y()
    {
        // Identity: forward = +Z, up = +Y, right = +X.
        // Positive pitch is RH about +right; +90° takes +Z → −Y (see FlightControls remarks).
        var controls = new FlightControls(0, Quat.Identity, System.Math.PI / 2);

        var after = FlightControls.Integrate(controls, deltaTime: 1.0);
        var forward = after.Forward;

        Assert.Equal(0, forward.X, precision: 9);
        Assert.Equal(-1, forward.Y, precision: 9);
        Assert.Equal(0, forward.Z, precision: 9);
    }

    [Fact]
    public void Throttle_clamped_to_unit_interval()
    {
        Assert.Equal(0, new FlightControls(-0.5, Quat.Identity).Throttle, precision: 12);
        Assert.Equal(1, new FlightControls(1.5, Quat.Identity).Throttle, precision: 12);
        Assert.Equal(0.25, new FlightControls(0.25, Quat.Identity).Throttle, precision: 12);
    }

    [Fact]
    public void LookRotation_maps_body_forward_onto_world_axis()
    {
        var q = FlightControls.LookRotation(Vec3.UnitZ, Vec3.UnitY);
        var f = q.Rotate(Vec3.UnitZ);
        var u = q.Rotate(Vec3.UnitY);
        Assert.Equal(0, f.X, precision: 9);
        Assert.Equal(0, f.Y, precision: 9);
        Assert.Equal(1, f.Z, precision: 9);
        Assert.Equal(0, u.X, precision: 9);
        Assert.Equal(1, u.Y, precision: 9);
        Assert.Equal(0, u.Z, precision: 9);

        // Circular-orbit seed: prograde +Y, radial-out +X → body +Z maps to +Y.
        var qPrograde = FlightControls.LookRotation(Vec3.UnitY, Vec3.UnitX);
        var nose = qPrograde.Rotate(Vec3.UnitZ);
        Assert.Equal(0, nose.X, precision: 9);
        Assert.Equal(1, nose.Y, precision: 9);
        Assert.Equal(0, nose.Z, precision: 9);

        var right = qPrograde.Rotate(Vec3.UnitX);
        var up = qPrograde.Rotate(Vec3.UnitY);
        var reconstructed = Vec3.Cross(up, nose);
        Assert.Equal(right.X, reconstructed.X, precision: 9);
        Assert.Equal(right.Y, reconstructed.Y, precision: 9);
        Assert.Equal(right.Z, reconstructed.Z, precision: 9);
    }
}
