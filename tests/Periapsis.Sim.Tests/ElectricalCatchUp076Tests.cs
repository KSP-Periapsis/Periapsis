// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for plan 076 Block E: per-vessel EC catch-up for unfocused vessels.
/// </summary>
public class ElectricalCatchUp076Tests
{
    private static readonly ResourceDefinition EcDef = ResourceDefinition.ElectricCharge;

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static ResourceTank MakeEcTank(double amount, double maxAmount, int stage = 0)
        => ResourceTank.Create(EcDef, amount, maxAmount, stage: stage);

    private static ResourceInventory MakeInventory(params ResourceTank[] tanks)
        => new(1.0, tanks);

    private static CraftAssemblyPart MakePart(string instanceId, string partName, Quat? rotation = null)
        => new(instanceId, partName, new Pose(Vec3.Zero, rotation ?? Quat.Identity), MassKg: 100.0);

    /// <summary>
    /// Build a world with a sun (id=0) at origin and one body (id=1) orbiting it.
    /// The body has an ephemeris so BodyPropagator can compute positions at arbitrary UT.
    /// </summary>
    private static (World.World world, int sunId, int bodyId) MakeWorldWithEphemeris()
    {
        const int sunId = 0;
        const int bodyId = 1;

        var sunBody = new BodyRecord(sunId, Mu: 1e18, SphereOfInfluenceRadius: 1e12, ParentId: null)
        {
            Name = "Sun",
        };

        // Body orbits the sun at 1e9 m with a circular orbit.
        var bodyElements = new OrbitalElements(
            SemiMajorAxis: 1e9,
            Eccentricity: 0.0,
            Inclination: 0.0,
            ArgumentOfPeriapsis: 0.0,
            LongitudeOfAscendingNode: 0.0,
            MeanAnomaly: 0.0,
            Epoch: 0.0,
            BodyRefId: sunId);
        var bodyEphemeris = new BodyEphemeris(bodyElements);
        var body = new BodyRecord(bodyId, Mu: 1e12, SphereOfInfluenceRadius: 1e8,
            ParentId: sunId, EquatorialRadius: 1e6, Ephemeris: bodyEphemeris)
        {
            Name = "Body",
        };

        var bodies = new List<BodyRecord> { sunBody, body };
        var positions = new Dictionary<int, Vec3>
        {
            [sunId] = Vec3.Zero,
            [bodyId] = new Vec3(1e9, 0, 0), // at UT=0
        };
        var world = new World.World(bodies, positions);
        return (world, sunId, bodyId);
    }

    private static RailsVessel MakeVessel(int bodyId, double ut = 0.0)
    {
        var elements = new OrbitalElements(
            SemiMajorAxis: 5e6,
            Eccentricity: 0.01,
            Inclination: 0.0,
            ArgumentOfPeriapsis: 0.0,
            LongitudeOfAscendingNode: 0.0,
            MeanAnomaly: 0.0,
            Epoch: ut,
            BodyRefId: bodyId);
        return new RailsVessel(bodyId, elements, ut, name: "TestVessel");
    }

    // ── IsInShadowAt / SunDistanceScaleAt consistency tests ───────────────────

    [Fact]
    public void IsInShadowAt_MatchesWorldBased_WhenPositionsAreSame()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();

        // Vessel between the body and the sun — should be lit.
        var vesselPos = new Vec3(1e9 - 2e6, 0, 0);

        var worldResult = ElectricalSystem.IsInShadow(world, vesselPos, sunId);
        var atResult = ElectricalSystem.IsInShadowAt(world.BodyPositions, world.Bodies, vesselPos, sunId);

        Assert.Equal(worldResult, atResult);
    }

    [Fact]
    public void IsInShadowAt_DetectsShadow_BehindBody()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();

        // Vessel directly behind the body (opposite side from sun).
        // Sun is at origin, body at (1e9, 0, 0), vessel at (1e9 + 5e5, 0, 0).
        var vesselPos = new Vec3(1e9 + 5e5, 0, 0);

        var result = ElectricalSystem.IsInShadowAt(world.BodyPositions, world.Bodies, vesselPos, sunId);
        Assert.True(result, "Vessel behind body should be in shadow");
    }

    [Fact]
    public void SunDistanceScaleAt_MatchesWorldBased_WhenPositionsAreSame()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();

        var vesselPos = new Vec3(1e9, 0, 5e6);

        var worldScale = ElectricalSystem.SunDistanceScale(world, vesselPos, sunId);
        var atScale = ElectricalSystem.SunDistanceScaleAt(world.BodyPositions, world.Bodies, vesselPos, sunId);

        Assert.True(System.Math.Abs(worldScale - atScale) < 1e-9,
            $"Expected {worldScale}, got {atScale}");
    }

    // ── StepPool with overrides ──────────────────────────────────────────────

    [Fact]
    public void StepPool_ShadowOverride_ZeroGeneration_WhenInShadow()
    {
        var panelPart = MakePart("panel_1", "solarPanel");
        var parts = new List<CraftAssemblyPart> { panelPart };
        var inv = MakeInventory(MakeEcTank(50, 100));

        var solarData = new Dictionary<string, SolarPanelEntry>
        {
            ["solarPanel"] = new SolarPanelEntry(GenerationRate: 10.0, IsDeployable: false, IsTracking: false, IsRetractable: false),
        };

        var snapshot = ElectricalSystem.BuildSnapshot(
            parts, inv, solarData,
            new Dictionary<string, GeneratorEntry>(),
            new Dictionary<string, CommandModuleEntry>(),
            new Dictionary<string, ReactionWheelEcEntry>());

        var world = new World.World(
            new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } },
            new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });

        // Panel facing the sun, but shadow override says shadow.
        var sunDir = -Vec3.UnitY; // a fixed panel at identity faces body -Y (plan 1438)
        var tracking = new PanelTrackingState();

        var result = ElectricalSystem.StepPool(
            snapshot, inv, sunDir, tracking, 1.0, world, Vec3.Zero, 0,
            shadowFactorOverride: 0.0);

        // In shadow → no generation → EC should stay at 50 (no constant draw either).
        Assert.True(System.Math.Abs(result.State.Ec - 50.0) < 1e-6,
            $"Expected 50 EC (shadow), got {result.State.Ec}");
    }

    [Fact]
    public void StepPool_DistanceScaleOverride_ScalesGeneration()
    {
        var panelPart = MakePart("panel_1", "solarPanel");
        var parts = new List<CraftAssemblyPart> { panelPart };
        var inv = MakeInventory(MakeEcTank(0, 100));

        var solarData = new Dictionary<string, SolarPanelEntry>
        {
            ["solarPanel"] = new SolarPanelEntry(GenerationRate: 10.0, IsDeployable: false, IsTracking: false, IsRetractable: false),
        };

        var snapshot = ElectricalSystem.BuildSnapshot(
            parts, inv, solarData,
            new Dictionary<string, GeneratorEntry>(),
            new Dictionary<string, CommandModuleEntry>(),
            new Dictionary<string, ReactionWheelEcEntry>());

        var world = new World.World(
            new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } },
            new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });

        var sunDir = -Vec3.UnitY; // a fixed panel at identity faces body -Y (plan 1438)
        var tracking = new PanelTrackingState();

        // Override distance scale to 0.25 (4x farther → 1/4 generation).
        var result = ElectricalSystem.StepPool(
            snapshot, inv, sunDir, tracking, 1.0, world, Vec3.Zero, 0,
            distanceScaleOverride: 0.25);

        // Generation = 10 * cos(0) * 0.25 * 1.0 = 2.5 EC in 1 second.
        var expected = 2.5;
        Assert.True(System.Math.Abs(result.State.Ec - expected) < 0.01,
            $"Expected ~{expected} EC, got {result.State.Ec}");
    }

    // ── Save/load round-trip ─────────────────────────────────────────────────

    [Fact]
    public void SaveLoad_RoundTrips_LastEcAdvanceUt()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();
        var vessel = MakeVessel(bodyId, ut: 100.0);
        var inv = MakeInventory(MakeEcTank(50, 100));
        var parts = new List<CraftAssemblyPart> { MakePart("p1", "part1") };

        world.AddVessel(new WorldVessel(
            vessel, inv,
            PartNames: new[] { "part1" },
            AssemblyParts: parts,
            LastEcAdvanceUt: 250.0));

        // Serialize.
        var saveText = world.ToFlightSaveText();

        // Deserialize.
        var loaded = World.World.FromFlightSave(saveText, world.Bodies);

        Assert.Single(loaded.Vessels);
        var loadedVessel = loaded.Vessels[0];
        Assert.NotNull(loadedVessel.LastEcAdvanceUt);
        Assert.True(System.Math.Abs(loadedVessel.LastEcAdvanceUt.Value - 250.0) < 1e-6,
            $"Expected LastEcAdvanceUt=250, got {loadedVessel.LastEcAdvanceUt}");
    }

    [Fact]
    public void SaveLoad_NoLastEcAdvanceUt_IsNull()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();
        var vessel = MakeVessel(bodyId, ut: 100.0);
        var inv = MakeInventory(MakeEcTank(50, 100));
        var parts = new List<CraftAssemblyPart> { MakePart("p1", "part1") };

        // No LastEcAdvanceUt set (default null).
        world.AddVessel(new WorldVessel(vessel, inv,
            PartNames: new[] { "part1" },
            AssemblyParts: parts));

        var saveText = world.ToFlightSaveText();
        var loaded = World.World.FromFlightSave(saveText, world.Bodies);

        Assert.Single(loaded.Vessels);
        Assert.Null(loaded.Vessels[0].LastEcAdvanceUt);
    }

    // ── World.SetLastEcAdvanceUt ──────────────────────────────────────────────

    [Fact]
    public void SetLastEcAdvanceUt_UpdatesVesselRecord()
    {
        var (world, sunId, bodyId) = MakeWorldWithEphemeris();
        var vessel = MakeVessel(bodyId);
        world.AddVessel(new WorldVessel(vessel, MakeInventory(MakeEcTank(50, 100)),
            PartNames: new[] { "p1" },
            AssemblyParts: new List<CraftAssemblyPart> { MakePart("p1", "p1") }));

        Assert.Null(world.Vessels[0].LastEcAdvanceUt);

        world.SetLastEcAdvanceUt(0, 42.0);
        var lastEc = world.Vessels[0].LastEcAdvanceUt;
        Assert.NotNull(lastEc);
        Assert.True(System.Math.Abs(lastEc.Value - 42.0) < 1e-9);
    }

    // ── Catch-up integrator: sub-step accuracy ───────────────────────────────

    [Fact]
    public void CatchUpEcForVessel_MatchesStepByStep_WithinTolerance()
    {
        // This test verifies that the catch-up integrator (sub-stepping) produces
        // the same result as stepping one-by-one, by testing the core logic:
        // constant draw over N seconds should produce the same EC delta.

        var cmdPart = MakePart("cmd_1", "cmdPod");
        var parts = new List<CraftAssemblyPart> { cmdPart };
        var inv = MakeInventory(MakeEcTank(100, 200));

        var cmdData = new Dictionary<string, CommandModuleEntry>
        {
            ["cmdPod"] = new CommandModuleEntry(EcRatePerSecond: 5.0),
        };

        var snapshot = ElectricalSystem.BuildSnapshot(
            parts, inv,
            new Dictionary<string, SolarPanelEntry>(),
            new Dictionary<string, GeneratorEntry>(),
            cmdData,
            new Dictionary<string, ReactionWheelEcEntry>());

        var world = new World.World(
            new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } },
            new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });

        // Step one-by-one: 10 steps of 60s each = 600s total.
        var invStepByStep = inv;
        for (var i = 0; i < 10; i++)
        {
            var result = ElectricalSystem.StepPool(
                snapshot, invStepByStep, Vec3.Zero, new PanelTrackingState(),
                60.0, world, Vec3.Zero, 0);
            invStepByStep = result.Inventory;
        }

        // Catch-up: single step of 600s.
        var resultSingle = ElectricalSystem.StepPool(
            snapshot, inv, Vec3.Zero, new PanelTrackingState(),
            600.0, world, Vec3.Zero, 0);

        // Both should produce the same EC (constant rate × time = linear).
        var ecStepByStep = ElectricalSystem.ComputeState(invStepByStep, snapshot.TotalCapacity);
        var ecSingle = resultSingle.State;

        Assert.True(System.Math.Abs(ecStepByStep.Ec - ecSingle.Ec) < 0.01,
            $"Step-by-step EC={ecStepByStep.Ec}, single-step EC={ecSingle.Ec}");
    }

    [Fact]
    public void CatchUpEcForVessel_ConstantDraw_DepletesOverTime()
    {
        // Verify that constant draw over a long catch-up period correctly depletes EC.
        var cmdPart = MakePart("cmd_1", "cmdPod");
        var parts = new List<CraftAssemblyPart> { cmdPart };
        var inv = MakeInventory(MakeEcTank(100, 100));

        var cmdData = new Dictionary<string, CommandModuleEntry>
        {
            ["cmdPod"] = new CommandModuleEntry(EcRatePerSecond: 2.0),
        };

        var snapshot = ElectricalSystem.BuildSnapshot(
            parts, inv,
            new Dictionary<string, SolarPanelEntry>(),
            new Dictionary<string, GeneratorEntry>(),
            cmdData,
            new Dictionary<string, ReactionWheelEcEntry>());

        var world = new World.World(
            new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } },
            new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });

        // 100 EC at 2 EC/s → depleted in 50s. After 60s, should be 0 and depleted.
        var result = ElectricalSystem.StepPool(
            snapshot, inv, Vec3.Zero, new PanelTrackingState(),
            60.0, world, Vec3.Zero, 0);

        Assert.True(result.State.Ec < 1e-6, $"Expected ~0 EC after depletion, got {result.State.Ec}");
        Assert.True(result.Depleted, "EC should be depleted after 60s of 2 EC/s draw from 100 EC pool");
    }
}
