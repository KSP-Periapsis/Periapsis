// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1725: the stand-in vessel's motion as MechJeb reads it. A landed vessel has no sim velocity, so its orbit takes the ground's velocity from the
/// body's spin (zero before this change: MechJeb's launch heading was NaN on the pad); the vessel's angular momentum is MOI times the rate, in its frame.
/// Pure: no install, no game scene.
/// </summary>
public sealed class NativeVesselMotionTests
{
    [Fact]
    public void A_landed_vessels_velocity_is_the_spin_crossed_with_its_position()
    {
        // A point on the equator at x = 600 km turns about +Z at 2π/P: the velocity is ω ẑ × r = (-ω y, ω x, 0).
        var period = 21600.0;
        var w = 2.0 * Math.PI / period;
        var v = NativeModuleProvider.LandedBodyVelocity((600000.0, 0.0, 0.0), period);
        Assert.NotNull(v);
        Assert.InRange(v!.Value.X, -1e-9, 1e-9);
        Assert.InRange(v.Value.Y, w * 600000.0 - 1e-6, w * 600000.0 + 1e-6);
        Assert.Equal(0.0, v.Value.Z);
    }

    [Fact]
    public void A_landed_vessel_off_the_spin_axis_gets_a_nonzero_velocity()
    {
        // A pad at the body's surface, 306 km from the spin axis: the orbit is no longer zero, so MechJeb's orbit state is defined.
        var v = NativeModuleProvider.LandedBodyVelocity((-306126.0, -1014.97, 516119.0), 21549.4);
        Assert.NotNull(v);
        var speed = Math.Sqrt(v!.Value.X * v.Value.X + v.Value.Y * v.Value.Y + v.Value.Z * v.Value.Z);
        Assert.InRange(speed, 85.0, 95.0); // 2π / 21,549 s times the distance from the spin axis (306 km): about 89 m/s
    }

    [Fact]
    public void A_body_that_does_not_turn_or_a_vessel_on_the_spin_axis_has_no_ground_velocity()
    {
        Assert.Null(NativeModuleProvider.LandedBodyVelocity((600000.0, 0.0, 0.0), 0.0));
        Assert.Null(NativeModuleProvider.LandedBodyVelocity((0.0, 0.0, 600000.0), 21600.0));
    }

    [Fact]
    public void The_angular_momentum_is_the_moment_of_inertia_times_the_rate_in_the_vessels_frame()
    {
        var l = NativeModuleProvider.AngularMomentum(new Vector3(2885.97f, 332.046f, 2888.54f), new Vector3(0.5f, -0.25f, 0.1f));
        Assert.InRange(l.x, 1442.984f - 1e-2f, 1442.984f + 1e-2f);
        Assert.InRange(l.y, -83.0115f - 1e-2f, -83.0115f + 1e-2f);
        Assert.InRange(l.z, 288.854f - 1e-2f, 288.854f + 1e-2f);
    }

    [Fact]
    public void A_vessel_at_rest_has_zero_angular_momentum()
    {
        var l = NativeModuleProvider.AngularMomentum(new Vector3(2885.97f, 332.046f, 2888.54f), Vector3.zero);
        Assert.Equal(Vector3.zero, l);
    }

    [Fact]
    public void The_frame_MechJeb_reads_is_the_sims_frame_with_Z_up()
    {
        // Plan 1862: the stand-in's orbit vectors are world axes (Y up, the north pole is world Y); MechJeb takes them through Planetarium.Zup. The
        // sim's own vector p, mapped to the world as the vessel sync does (x, z, y), must come back through Zup as p itself (Z up, the pole is +Z).
        var p = (X: -306126.0, Y: -1014.97, Z: 516119.0);
        var local = Planetarium.Zup.WorldToLocal(new Vector3d(p.X, p.Z, p.Y));
        Assert.InRange(local.x - p.X, -1e-6, 1e-6);
        Assert.InRange(local.y - p.Y, -1e-6, 1e-6);
        Assert.InRange(local.z - p.Z, -1e-6, 1e-6);
    }

    [Fact]
    public void A_landed_vessels_ground_velocity_has_no_north_component_in_MechJebs_frame()
    {
        // Plan 1862: the spin is about the pole, so the ground's velocity lies in the horizontal plane of MechJeb's frame (its north is +Z). Before the
        // frame fix the pole was the equatorial axis and the velocity leaned north, which turned MechJeb's launch heading for inclination 0 to 48.97 degrees.
        var v = NativeModuleProvider.LandedBodyVelocity((-306126.0, -1014.97, 516119.0), 21549.4)!.Value;
        var world = new Vector3d(v.X, v.Z, v.Y);
        var local = Planetarium.Zup.WorldToLocal(world);
        Assert.InRange(local.z, -1e-9, 1e-9);
        Assert.InRange(local.x - v.X, -1e-9, 1e-9);
        Assert.InRange(local.y - v.Y, -1e-9, 1e-9);
    }
}
