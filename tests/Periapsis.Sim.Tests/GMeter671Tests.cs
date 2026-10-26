// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 671: the g mode of the box above the navball.</summary>
public class GMeter671Tests
{
    private static VesselForceSnapshot Forces(Vec3 thrust) =>
        new(thrust, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero);

    [Fact]
    public void Coasting_in_orbit_is_zero_g_and_a_burn_is_thrust_over_mass_in_g()
    {
        const double mass = 1000.0;
        Assert.Equal("0.0 g", HudText.GForceText(CrewPortraitRules.GLoad(VesselForceSnapshot.Zero, mass)));
        var burn = CrewPortraitRules.GLoad(Forces(new Vec3(0, 0, 2.5 * mass * CrewPortraitRules.StandardGravity)), mass);
        Assert.Equal(2.5, burn, 9);
        Assert.Equal("2.5 g", HudText.GForceText(burn));
    }

    [Fact]
    public void On_the_pad_the_meter_reads_one_g()
    {
        var s = EvaSessionTests.CreatePodOnTheGround();
        for (var i = 0; i < 10; i++)
            s.Step(0.1);
        s.CaptureFrame();
        var snapshot = s.BuildFlightHudSnapshot()!.Value;
        Assert.InRange(snapshot.GForce, 0.95, 1.05);
        Assert.Equal("1.0 g", HudText.HeadingBoxValue(HudText.HeadingBoxMode.GForce, snapshot));
    }

    [Fact]
    public void The_tone_warns_near_the_limit_and_is_neutral_without_limits()
    {
        Assert.Equal(0, HudText.GForceTone(1.0, 5.4));
        Assert.Equal(1, HudText.GForceTone(4.0, 5.4));
        Assert.Equal(2, HudText.GForceTone(5.5, 5.4));
        Assert.Equal(0, HudText.GForceTone(30.0, 0.0));
    }
}
