// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 096: stability assist holds an inertial attitude, and a landed or clamped craft co-rotates with the
/// body. If the hold is not carried with the craft it falls behind at the body's spin rate and the wheels
/// slowly lean the craft toward a stale target. Attitude here is measured in the body-fixed frame.
/// </summary>
[Trait("Tier", "Install")]
public sealed class LandedHold096Tests
{
    private const double StepSeconds = 1.0 / 30.0;
    private const double MaxDriftDegrees = 0.01;

    // The shared test body does not rotate, which would hide the bug. 21,600 s is 0.0167 deg/s, the home body's spin.
    private const string SpinningBodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private readonly ITestOutputHelper _out;

    public LandedHold096Tests(ITestOutputHelper output) => _out = output;

    private static Quat BodyFixedAttitude(DemoFreePlaySession session)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out _, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        return (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
    }

    private static double AngleDegrees(Quat a, Quat b)
    {
        var error = (a.Inverse * b).Normalized;
        var w = System.Math.Min(1.0, System.Math.Abs(error.W));
        return 2.0 * System.Math.Acos(w) * 180.0 / System.Math.PI;
    }

    private static void Run(DemoFreePlaySession session, double seconds, double step = StepSeconds)
    {
        var steps = (int)System.Math.Round(seconds / step);
        for (var i = 0; i < steps; i++)
            session.Step(step);
    }

    // -- plan 221: a stock craft on the pad in a world that starts after UT 0 ------------------------

    [InstallTheory]
    [InlineData(0.0)]
    [InlineData(5400.0)]
    [InlineData(10900.0)]
    [InlineData(11701.0)]
    [InlineData(12500.0)]
    public void Corpus_stock_craft_stands_on_the_pad_whatever_the_start_time(double startUt)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal 1.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase)) { _out.WriteLine("no craft or PartDatabase"); return; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: SpinningBodyText,
            spawnOnPad: true, elevationSampler: null, externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: densities, physicsConfig: DemoFreePlayRotationTests.MinimalPhysics(),
            dragCubes: DragCubeSet.ParseFile(partDatabase), startUniversalTime: startUt);
        session.Step(StepSeconds);
        Assert.True(session.AngularVelocity.Magnitude < 0.1,
            $"UT {startUt}: spun at {session.AngularVelocity.Magnitude:F3} rad/s after the first step");
        Run(session, 2.0);
        Assert.False(session.IsCrashed, $"crashed at UT {startUt}: {session.LastContactDecision}");
    }

    // -- stock Kerbal X: held on its clamps, then released --------------------------------------

    [InstallFact]
    public void Corpus_clamped_rocket_released_at_zero_throttle_keeps_its_body_fixed_attitude()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase)) { _out.WriteLine("no Kerbal X or PartDatabase"); return; }

        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: SpinningBodyText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics(),
            dragCubes: DragCubeSet.ParseFile(partDatabase));

        Assert.True(session.IsClampAttached, "Kerbal X should carry launch clamps");
        session.StabilityAssistEnabled = true;
        session.SetControls(session.CurrentControls with { Throttle = 0 });

        // Hold 60 s on the clamps: the unfixed hold target falls about 1 degree behind the ground meanwhile.
        Run(session, 60);
        Assert.True(session.IsClampHeld);

        // Fire stages at zero throttle until the clamps let go.
        for (var i = 0; i < 8 && session.IsClampAttached; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
            session.Step(StepSeconds);
        }
        Assert.False(session.IsClampAttached, "no stage released the clamps");
        session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = false });

        var before = BodyFixedAttitude(session);
        _out.WriteLine($"hold error at release {session.HoldAttitudeErrorDegrees:F4} deg, hold null {session.HoldAttitude is null}");
        Run(session, 20, 0.02);
        _out.WriteLine($"hold error at end {session.HoldAttitudeErrorDegrees:F4} deg");
        Assert.True(session.AttitudeDynamicsActive, "fixture must run real attitude dynamics");
        var drift = AngleDegrees(before, BodyFixedAttitude(session));
        _out.WriteLine($"body-fixed attitude change over 20 s after release: {drift:F5} deg");
        Assert.True(drift < MaxDriftDegrees, $"attitude turned {drift:F4} deg relative to the ground after release");
    }

    // -- a landed craft, no clamps ----------------------------------------------------------------

    private const string PartsText = """
        PART
        {
            name = demo.probeCore
            title = Demo Probe Core
            category = Pods
            mass = 0.0015
        }

        PART
        {
            name = demo.wheel
            title = Demo Reaction Wheel
            category = Control
            mass = 0.0005
            MODULE
            {
                name = ModuleReactionWheel
                PitchTorque = 0.5
                YawTorque = 0.5
                RollTorque = 0.5
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.5
                }
            }
        }

        PART
        {
            name = demo.fuelTank
            title = Demo Fuel Tank
            category = FuelTank
            mass = 0.004
            RESOURCE
            {
                name = ElectricCharge
                amount = 50
                maxAmount = 100
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    private const string CraftText = """
        ship = Landed Hold Test
        version = periapsis-demo
        type = VAB
        description = Synthetic craft for plan 096 (not stock).

        PART
        {
            part = demo.probeCore_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = demo.fuelTank_2
            link = demo.wheel_3
        }

        PART
        {
            part = demo.fuelTank_2
            pos = 0,2,0
            rot = 0,0,0,1
            attN = node_stack_top,demo.probeCore_1
        }

        PART
        {
            part = demo.wheel_3
            pos = 0,-0.5,0
            rot = 0,0,0,1
            attN = node_wheel,demo.probeCore_1
        }
        """;

    [InstallFact]
    public void Landed_craft_with_stability_assist_keeps_its_body_fixed_attitude()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-hold096-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "hold.craft");
        File.WriteAllText(craftPath, CraftText);

        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: SpinningBodyText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());

        Assert.False(session.IsClampAttached);
        session.StabilityAssistEnabled = true;
        session.SetControls(session.CurrentControls with { Throttle = 0 });
        Run(session, 1);
        Assert.True(session.IsLanded, "craft should be on the pad");
        Assert.True(session.AttitudeDynamicsActive, "fixture must run real attitude dynamics");

        var before = BodyFixedAttitude(session);
        _out.WriteLine($"hold error at start {session.HoldAttitudeErrorDegrees:F4} deg");
        Run(session, 120);
        _out.WriteLine($"hold error at end {session.HoldAttitudeErrorDegrees:F4} deg");
        Assert.True(session.IsLanded);
        Assert.True(session.AttitudeDynamicsActive);
        var drift = AngleDegrees(before, BodyFixedAttitude(session));
        _out.WriteLine($"body-fixed attitude change over 120 s landed: {drift:F5} deg");
        Assert.True(drift < MaxDriftDegrees, $"attitude turned {drift:F4} deg relative to the ground");
    }
}
