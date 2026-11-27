// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 024's actual promise, end to end on a real session: a craft whose engine gimbals, under
/// thrust, turns because of that gimbal — and the deflection the physics used is the one that
/// reaches the renderer.
/// <para>
/// Every other 024 test exercises one seam: <see cref="GimbalAuthorityTests"/> the capacity blend,
/// <see cref="GimbalThrustRotationTests"/> the thrust rotation, <see cref="GimbalMountBuildTests"/>
/// the catalogue join. None of them would notice if the chain between them were broken — if the
/// mounts never reached <c>ControlTorque</c>, or the deflection never reached
/// <see cref="RenderFrameSnapshot"/>, every one of those tests would still pass while the feature
/// did nothing in the game. That gap is what this class covers.
/// </para>
/// <para>
/// The fixture deliberately gives the craft <b>no reaction wheels and no RCS</b>, so the gimbal is
/// the only source of control torque there is. If the craft rotates, the gimbal did it.
/// </para>
/// </summary>
public class GimbalEndToEndTests
{
    // A pod with no reaction wheels, and an engine that gimbals 5 degrees — the stock cone on the
    // engines that carry the narrowest one. Masses are in stock tonnes (converted to kg on load).
    internal const string GimballedPartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }

        PART
        {
            name = test.engine
            title = Test Gimballed Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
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
                gimbalRange = 5
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 4000
                maxAmount = 4000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    // Engine below the pod, so the lever arm runs along body -Z — the ordinary aft mounting the
    // deflection sign convention is written for.
    internal const string GimballedCraftText = """
        ship = Gimbal Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.engine_2
        }

        PART
        {
            part = test.engine_2
            pos = 0,-4,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        """;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(GimballedPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = System.IO.Path.Combine(
            TestTemp.Root, "periapsis-gimbal-e2e-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "gimbal-test.craft");
        System.IO.File.WriteAllText(craftPath, GimballedCraftText);

        return DemoFreePlaySession.Create(
            bodyId: 2,
            // A pad launch, deliberately, not an orbital burn. In orbit the session hands the
            // vessel back to rails as soon as it judges the step a coast, and the rails path runs
            // no attitude dynamics — so it runs no gimbal either, and the snapshot correctly
            // reports no deflection. A launch is both the scenario 024 exists for and the one that
            // stays in the physics path long enough to assert on.
            altitudeAboveSurface: 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            // Attitude dynamics — and therefore the whole gimbal path — is gated on a PhysicsConfig
            // being present (see DemoFreePlaySession.AttitudeDynamicsAvailable). Without one the
            // session falls back to the kinematic attitude integrator, which rotates the craft from
            // the commanded rate regardless of whether it has any torque authority at all, and no
            // assertion about the gimbal would mean anything.
            physicsConfig: DragCubeSamplerTests.Fixture());
    }

    private static void Fly(DemoFreePlaySession session, double throttle, double pitchRate, int steps)
    {
        session.SetControls(session.CurrentControls with { Throttle = throttle, PitchRate = pitchRate });
        for (var i = 0; i < steps; i++)
            session.Step(0.05);
    }

    [Fact]
    public void ThrottledPitchCommandDeflectsTheNozzleAndTurnsTheCraft()
    {
        var session = Session();
        var before = session.EffectiveAttitude.Rotate(Vec3.UnitZ);

        // Assert while the rate error is still large. The deflection is proportional to the
        // remaining error, so it decays as the craft spins up toward the commanded rate — sampling
        // seconds later measures a craft that has already got what it asked for, not a broken
        // gimbal. With tau = 0.25 s (from plan 026), the craft converges 8× faster than before
        // (tau was 2.0 s). Re-derived: 0.4 s / 8 ≈ 0.05 s = 1 step, but use 2 steps (0.1 s)
        // for measurable rotation. The error is still large enough at 0.1 s for a meaningful test.
        // Plan 2083: the key ramps up over 0.2 s and the actuators lag 0.15 s, so the torque is only built by about 0.3 s; the window is 6 steps for that
        // (the physics is the same, the horizon is longer).
        Fly(session, throttle: 1.0, pitchRate: 0.1, steps: 6);
        Assert.True(
            session.AttitudeDynamicsActive,
            "attitude dynamics never engaged, so this fixture cannot say anything about torque");

        var frame = session.CaptureFrame();
        var vessel = frame.Vessels[DemoFreePlaySession.PrimaryVesselIndex];

        Assert.True(
            System.Math.Abs(vessel.GimbalPitchRadians) > 1e-6,
            "the render snapshot carries no gimbal deflection, so the chain from the catalogue " +
            "join through ControlTorque to the snapshot is broken somewhere — the renderer would " +
            $"draw a straight nozzle while the physics steered (pitch={vessel.GimbalPitchRadians:E3})");

        // Within the declared cone: 5 degrees is 0.0873 rad, and the aggregate can never exceed it.
        Assert.True(
            System.Math.Abs(vessel.GimbalPitchRadians) <= 5.0 * System.Math.PI / 180.0 + 1e-9,
            $"deflection {vessel.GimbalPitchRadians:F5} rad exceeds the part's 5 degree cone");

        // And it actually rotated: demand = I × omega / tau = 8350 × 0.1 / 0.25 = 3340 N·m
        // (previously 417 N·m at tau = 2.0, from plan 026's 8× increase). That is still well inside
        // the gimbal's ~70 kN·m capacity, so it supplies the whole demand, giving
        // alpha = 3340 / 8350 ≈ 0.4 rad/s², and 0.1 s of acceleration gives ~2e-3 rad rotation.
        // The threshold sits well below that and far above the engine-shut case in the next test,
        // which must be indistinguishable from zero.
        var after = session.EffectiveAttitude.Rotate(Vec3.UnitZ);
        var turned = System.Math.Acos(System.Math.Clamp(Vec3.Dot(before.Normalized, after.Normalized), -1, 1));
        Assert.True(
            turned > 1.5e-3,
            $"craft turned only {turned:E3} rad under a pitch command with the engine lit — the " +
            "gimbal is the only torque source in this fixture, so it produced no usable authority");
    }

    [Fact]
    public void TheSameCommandWithTheEngineShutDoesNothing()
    {
        // The other half of the claim, and the one that proves the gimbal is what moved the craft
        // above rather than some other torque leaking in: identical input, throttle at zero.
        var session = Session();
        var before = session.EffectiveAttitude.Rotate(Vec3.UnitZ);

        Fly(session, throttle: 0.0, pitchRate: 0.1, steps: 40);

        var frame = session.CaptureFrame();
        var vessel = frame.Vessels[DemoFreePlaySession.PrimaryVesselIndex];

        Assert.Equal(0.0, vessel.GimbalPitchRadians);

        var after = session.EffectiveAttitude.Rotate(Vec3.UnitZ);
        var turned = System.Math.Acos(System.Math.Clamp(Vec3.Dot(before.Normalized, after.Normalized), -1, 1));
        Assert.True(
            turned < 0.01,
            $"craft turned {turned:E3} rad with the engine SHUT and no reaction wheels or RCS " +
            "aboard — something is producing torque that should not exist, which would also mean " +
            "the throttle gating that preserves 021's aerodynamic-departure property is leaking");
    }

    [Fact]
    public void OppositePitchCommandsDeflectOppositeWays()
    {
        // The sign, at session level. The first implementation of the deflection derivation took a
        // magnitude, so both commands deflected the nozzle the same way; a one-sided test passed.
        // Re-derived for plan 026: tau = 0.25 s (8× faster), so sampling point reduced from 0.4 s
        // (steps: 8) to 0.1 s (steps: 2) using the same derivation as ThrottledPitchCommandDeflectsTheNozzleAndTurnsTheCraft.
        var up = Session();
        Fly(up, throttle: 1.0, pitchRate: 0.1, steps: 2);
        var upDeflection = up.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].GimbalPitchRadians;

        var down = Session();
        Fly(down, throttle: 1.0, pitchRate: -0.1, steps: 2);
        var downDeflection = down.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].GimbalPitchRadians;

        Assert.True(System.Math.Abs(upDeflection) > 1e-6, "no deflection for a nose-up command");
        Assert.True(System.Math.Abs(downDeflection) > 1e-6, "no deflection for a nose-down command");
        Assert.True(
            System.Math.Sign(upDeflection) != System.Math.Sign(downDeflection),
            $"nose-up deflected {upDeflection:F5} rad and nose-down deflected {downDeflection:F5} " +
            "rad — same sign means the nozzle tilts the same way whichever way the pilot steers");
    }
}
