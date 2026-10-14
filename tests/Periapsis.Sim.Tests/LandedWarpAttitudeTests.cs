// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// A landed craft co-rotates with the body under warp (playtest 2026-09-29: at rails warp on the
/// pad the craft and camera kept their inertial orientation while the planet turned underneath).
/// </summary>
public class LandedWarpAttitudeTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(5.0)]
    [InlineData(100.0)]
    public void Landed_craft_attitude_turns_with_the_body(double warp)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var body = session.World.Bodies.First(b => b.Id == 2);
        var ut0 = session.UniversalTime;
        var up0 = session.EffectiveAttitude.Rotate(Vec3.UnitY);

        for (int i = 0; i < 100; i++)
            session.Step(0.02 * warp * 10, warpRate: warp);

        var dTheta = body.RotationAngleAt(session.UniversalTime) - body.RotationAngleAt(ut0);
        var expected = Quat.FromAxisAngle(Vec3.UnitZ, dTheta).Rotate(up0);
        var actual = session.EffectiveAttitude.Rotate(Vec3.UnitY);
        var err = System.Math.Acos(System.Math.Clamp(Vec3.Dot(expected.Normalized, actual.Normalized), -1, 1)) * 180 / System.Math.PI;
        Assert.True(session.IsLanded);
        Assert.True(err < 0.05, $"warp {warp}x: body turned {dTheta * 180 / System.Math.PI:F3}°, attitude off by {err:F3}°");
    }
}
