// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// RCS join goes through <see cref="DemoFreePlaySession.BuildRcsThrusters"/> so the assembly→body
/// conversion is under test. Hand-built body-frame arms cannot see 021d's frame bug.
/// </summary>
public sealed class RcsThrusterBuildTests
{
    [Fact]
    public void Centreline_block_has_yaw_arm_and_no_roll_arm()
    {
        var block = PartDefinition.Parse(@"
PART
{
    name = centreRcs
    mass = 0.05
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var map = RcsData.BuildByPartName(new[] { block });

        // Assembly frame: stack along +Y, a centreline block below the CoM is (0, -4, 0).
        var parts = new[]
        {
            new CraftAssemblyPart("centreRcs", "centreRcs", new Pose(new Vec3(0, -4, 0), Quat.Identity), 0.05),
        };

        var thruster = Assert.Single(
            DemoFreePlaySession.BuildRcsThrusters(parts, Vec3.Zero, map));
        var arm = thruster.ComRelativePosition;

        Assert.Equal(0.0, arm.X, 9);
        Assert.Equal(0.0, arm.Y, 9);
        Assert.Equal(-4.0, arm.Z, 9);

        var pitchArm = System.Math.Sqrt(arm.Y * arm.Y + arm.Z * arm.Z);
        var yawArm = System.Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z);
        var rollArm = System.Math.Sqrt(arm.X * arm.X + arm.Y * arm.Y);
        Assert.Equal(4.0, pitchArm, 9);
        Assert.Equal(4.0, yawArm, 9);
        Assert.Equal(0.0, rollArm, 9);
    }
}
