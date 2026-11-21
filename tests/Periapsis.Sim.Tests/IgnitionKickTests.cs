// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1896 (ported from 1890): the body rate around a gimballed engine in a vacuum coast. The plan 1888 ascent saw the rate jump from
/// 0.01 to 0.44 rad/s between two samples a second apart, with the engine lit near apoapsis. Two findings, two tests:
/// <list type="bullet">
/// <item>Lighting a centred engine with no command changes the rate by almost nothing (the first test). Ignition is not the kick.</item>
/// <item>A deflected gimbal turns the craft by its own torque, once. The thrust line's moment (r x F, the deflected
/// direction) and the gimbal's torque in the control torque are the same moment, and the step counted both, so a
/// deflected engine turned the craft twice as fast as r x F allows (the second test).</item>
/// </list>
/// </summary>
public class IgnitionKickTests
{
    // Pod on top, tank, then a 1500 kN gimballed engine (3 degrees), all on the vessel axis. No reaction wheels and no
    // RCS, so the gimbal is the only source of control torque: any rotation is the engine's thrust line.
    internal const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }
        PART
        {
            name = test.tank
            title = Test Tank
            category = Propulsion
            mass = 2.0
            RESOURCE
            {
                name = LiquidFuel
                amount = 400000
                maxAmount = 400000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        PART
        {
            name = test.bigEngine
            title = Test Big Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 1500
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                atmosphereCurve
                {
                    key = 0 300
                }
            }
            MODULE
            {
                name = ModuleGimbal
                gimbalTransformName = gimbal
                gimbalRange = 3
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 400000
                maxAmount = 400000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    internal const string Craft = """
        ship = Ignition Kick
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
        }
        PART
        {
            part = test.tank_2
            pos = 0,-3,0
            rot = 0,0,0,1
            link = test.pod_1
            link = test.bigEngine_3
        }
        PART
        {
            part = test.bigEngine_3
            pos = 0,-7,0
            rot = 0,0,0,1
            link = test.tank_2
        }
        """;

    private const double Dt = 1.0 / 30.0;
    private const double ThrustNewtons = 1.5e6;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(TestTemp.Root, "periapsis-ignition-1896-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "ignition.craft");
        System.IO.File.WriteAllText(craftPath, Craft);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 100_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
    }

    /// <summary>The engine's position relative to the centre of mass, in the body frame.</summary>
    private static Vec3 EngineArm(DemoFreePlaySession s)
    {
        var parts = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        var com = Vec3.Zero;
        var mass = 0.0;
        foreach (var p in parts)
        {
            var m = (p.MassKg ?? 0) + p.CrewMassKg;
            com += p.LocalPose.Position * m;
            mass += m;
        }
        com /= mass;
        var body = DemoFreePlaySession.ToBodyFrameAboutCom(parts, com);
        return body.First(p => p.PartInstanceId.StartsWith("test.bigEngine", System.StringComparison.Ordinal)).LocalPose.Position;
    }

    [Fact]
    public void Lighting_a_centred_gimballed_engine_in_a_coast_does_not_kick_the_body_rate()
    {
        var s = Session();
        s.StabilityAssistEnabled = false;
        for (var i = 0; i < 30; i++)
            s.Step(Dt);
        Assert.True(s.AttitudeDynamicsActive, "attitude dynamics never engaged: the rate would be measured on the kinematic integrator");

        var before = s.AngularVelocity;
        s.SetControls(s.CurrentControls with { Throttle = 1.0 });
        s.Step(Dt);
        var kick = (s.AngularVelocity - before).Magnitude;
        Assert.True(kick < 0.02, $"lighting the centred engine changed the body rate by {kick:F5} rad/s in one tick");

        // The engine is reported as burning from the second tick (the first tick lights it).
        s.Step(Dt);
        Assert.NotEmpty(s.BurningEnginePartIds);
        for (var i = 0; i < 10; i++)
            s.Step(Dt);
        var total = (s.AngularVelocity - before).Magnitude;
        Assert.True(total < 0.02, $"the centred engine turned the body by {total:F5} rad/s over 11 ticks with no command");
    }

    [Fact]
    public void A_deflected_gimbal_turns_the_craft_by_its_own_thrust_moment_and_no_more()
    {
        var s = Session();
        s.StabilityAssistEnabled = false;
        // A pitch command with the engine lit: the stand-in deflects the gimbal, and the gimbal is the only torque.
        s.SetControls(s.CurrentControls with { Throttle = 1.0, PitchRate = 0.5 });
        for (var i = 0; i < 3; i++)
            s.Step(Dt);
        Assert.True(s.AttitudeDynamicsActive, "attitude dynamics never engaged: the torque would be measured on the kinematic integrator");

        var arm = EngineArm(s);
        var inertia = s.MomentOfInertiaAboutCom;
        const int ticks = 10;
        var w0 = s.AngularVelocity;
        var expectedSum = 0.0;
        var deflectedTicks = 0;
        for (var i = 0; i < ticks; i++)
        {
            s.Step(Dt);
            var deflection = s.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].GimbalPitchRadians;
            if (deflection == 0)
                continue;
            deflectedTicks++;
            // The thrust the deflected engine gives, along (0, -sin d, cos d) in the body frame, taken about the centre of mass.
            var direction = new Vec3(0, -System.Math.Sin(deflection), System.Math.Cos(deflection));
            expectedSum += ThrustNewtons * Vec3.Cross(arm, direction).Magnitude;
        }
        Assert.True(deflectedTicks > 0, "the gimbal never deflected, so this run says nothing about its torque");

        var expectedMean = expectedSum / ticks;
        var measuredMean = (s.AngularVelocity - w0).Magnitude * inertia / (ticks * Dt);
        Assert.True(
            System.Math.Abs(measuredMean - expectedMean) < 0.05 * expectedMean,
            $"the deflected engine turned the craft with a mean torque of {measuredMean:F0} N m, against r x F = {expectedMean:F0} N m " +
            $"(arm {arm}, I {inertia:F0} kg m2): the gimbal's moment is being counted more than once");
    }
}
