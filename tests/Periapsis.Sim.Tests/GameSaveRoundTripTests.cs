// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Round-trip invariant test: save a world, load it back, and verify the loaded state matches
/// what was saved — not what the loader recomputes. Tests per-vessel resource inventory, attitude,
/// staging index, and part assembly tree, plus universal time and orbital elements.
/// </summary>
public class GameSaveRoundTripTests
{
    [Fact]
    public void RoundTripPreservesStateAcrossSerializationCycle()
    {
        // Build test world with two vessels: one on rails, one in physics
        // Both with non-trivial fuel, non-identity attitude, multi-part assembly
        var bodies = new List<BodyRecord>
        {
            new(1, 3.5316e14, 1e18, null, 6.957e8),                 // Star
            new(5, 3.2e12, 1e11, 1, 6.371e6),                       // Home body
        };

        // Vessel 1: on rails with resources and attitude
        var elements1 = new OrbitalElements(
            SemiMajorAxis: 250000,      // 250 km average altitude
            Eccentricity: 0.1,
            Inclination: 0.5,           // ~28.6 degrees (radians)
            ArgumentOfPeriapsis: 0.3,
            LongitudeOfAscendingNode: 1.0,
            MeanAnomaly: 1.5,
            Epoch: 1000.0,
            BodyRefId: 5);
        var vessel1 = new RailsVessel(5, elements1, 1000.0, "Orbiter");

        // Resources: 2 tanks with fuel
        var tankDef1 = new ResourceDefinition("LiquidFuel", 0.005);
        var tank1 = new ResourceTank(tankDef1, 200, 360);
        var tank2 = new ResourceTank(tankDef1, 150, 360);
        var inventory1 = new ResourceInventory(1.0, new[] { tank1, tank2 }, currentStage: 0);

        // Attitude: non-identity rotation
        var attitude1 = Quat.FromAxisAngle(new Vec3(1, 0, 0), 0.5);

        // Assembly parts: pod + tank linked
        var assemblyParts1 = new List<CraftAssemblyPart>
        {
            new("pod_1", "test.pod", new Pose(Vec3.Zero, Quat.Identity), 0.8, Stage: 0),
            new("tank_1", "test.tank", new Pose(new Vec3(0, -1.5, 0), Quat.Identity), 0.125, Stage: 0),
        };

        // Vessel 2: in physics mode with different state
        var elements2 = new OrbitalElements(
            SemiMajorAxis: 125000,
            Eccentricity: 0.05,
            Inclination: 0.1,
            ArgumentOfPeriapsis: 1.0,
            LongitudeOfAscendingNode: 2.0,
            MeanAnomaly: 0.5,
            Epoch: 900.0,
            BodyRefId: 5);
        var vessel2 = new RailsVessel(5, elements2, 900.0, "Lander");

        // Different fuel state
        var tank3 = new ResourceTank(tankDef1, 300, 360);
        var inventory2 = new ResourceInventory(0.5, new[] { tank3 }, currentStage: 1);

        // Different attitude
        var attitude2 = Quat.FromAxisAngle(new Vec3(0, 1, 0), 1.2);

        // Assembly parts
        var assemblyParts2 = new List<CraftAssemblyPart>
        {
            new("pod_2", "test.pod", new Pose(Vec3.Zero, Quat.Identity), 0.8, Stage: 1),
        };

        // Create world with max(epoch1, epoch2) as UT
        var worldUT = System.Math.Max(elements1.Epoch, elements2.Epoch);
        var world = new SimWorld(bodies, BuildDefaultPositions(bodies), worldUT);
        world.AddVessel(vessel1, inventory1, new[] { "test.pod", "test.tank" }, "ORBITING", assemblyParts1, attitude1, onRails: true);
        world.AddVessel(vessel2, inventory2, new[] { "test.pod" }, "LANDED", assemblyParts2, attitude2, onRails: false);

        // Serialize
        var saveText = world.ToFlightSaveText();
        Assert.NotEmpty(saveText);

        // Deserialize
        var loadedWorld = SimWorld.FromFlightSave(saveText, bodies);

        // Verify UT is preserved
        const double utEpsilon = 1e-9;
        Assert.True(System.Math.Abs(loadedWorld.UniversalTime - worldUT) < utEpsilon,
            $"UT mismatch: expected {worldUT}, got {loadedWorld.UniversalTime}");

        // Verify vessel count
        Assert.Equal(2, loadedWorld.Vessels.Count);

        // Verify vessel 1 state
        var loaded1 = loadedWorld.Vessels[0];
        AssertOrbitalElementsClose(vessel1.Elements, loaded1.Vessel.Elements, "Vessel 1 orbit");
        AssertQuatsClose(attitude1, loaded1.Attitude ?? Quat.Identity, "Vessel 1 attitude");
        AssertInventoriesClose(inventory1, loaded1.Inventory, "Vessel 1 inventory");
        Assert.Equal(assemblyParts1.Count, loaded1.AssemblyParts?.Count ?? 0);
        Assert.True(loaded1.OnRails, "Vessel 1 mode: expected Rails");
        Assert.Equal(inventory1.CurrentStage, loaded1.Inventory?.CurrentStage ?? -1);

        // Verify vessel 2 state
        var loaded2 = loadedWorld.Vessels[1];
        AssertOrbitalElementsClose(vessel2.Elements, loaded2.Vessel.Elements, "Vessel 2 orbit");
        AssertQuatsClose(attitude2, loaded2.Attitude ?? Quat.Identity, "Vessel 2 attitude");
        AssertInventoriesClose(inventory2, loaded2.Inventory, "Vessel 2 inventory");
        Assert.Equal(assemblyParts2.Count, loaded2.AssemblyParts?.Count ?? 0);
        Assert.False(loaded2.OnRails, "Vessel 2 mode: expected Physics");
        Assert.Equal(inventory2.CurrentStage, loaded2.Inventory?.CurrentStage ?? -1);
    }

    private static IReadOnlyDictionary<int, Vec3> BuildDefaultPositions(IReadOnlyList<BodyRecord> bodies)
    {
        var positions = new Dictionary<int, Vec3>();
        foreach (var b in bodies)
            positions[b.Id] = Vec3.Zero;
        return positions;
    }

    private static void AssertOrbitalElementsClose(
        OrbitalElements expected, OrbitalElements actual, string context)
    {
        const double orbitEpsilon = 1e-6;

        Assert.True(System.Math.Abs(expected.SemiMajorAxis - actual.SemiMajorAxis) < orbitEpsilon,
            $"{context} SMA: expected {expected.SemiMajorAxis}, got {actual.SemiMajorAxis}");
        Assert.True(System.Math.Abs(expected.Eccentricity - actual.Eccentricity) < orbitEpsilon,
            $"{context} Eccentricity: expected {expected.Eccentricity}, got {actual.Eccentricity}");
        Assert.True(System.Math.Abs(expected.Inclination - actual.Inclination) < orbitEpsilon,
            $"{context} Inclination: expected {expected.Inclination}, got {actual.Inclination}");
        Assert.True(System.Math.Abs(expected.LongitudeOfAscendingNode - actual.LongitudeOfAscendingNode) < orbitEpsilon,
            $"{context} LAN: expected {expected.LongitudeOfAscendingNode}, got {actual.LongitudeOfAscendingNode}");
        Assert.True(System.Math.Abs(expected.ArgumentOfPeriapsis - actual.ArgumentOfPeriapsis) < orbitEpsilon,
            $"{context} AOP: expected {expected.ArgumentOfPeriapsis}, got {actual.ArgumentOfPeriapsis}");
    }

    private static void AssertQuatsClose(Quat expected, Quat actual, string context)
    {
        const double angleEpsilon = 1e-9;

        Assert.True(System.Math.Abs(expected.X - actual.X) < angleEpsilon,
            $"{context} X: expected {expected.X}, got {actual.X}");
        Assert.True(System.Math.Abs(expected.Y - actual.Y) < angleEpsilon,
            $"{context} Y: expected {expected.Y}, got {actual.Y}");
        Assert.True(System.Math.Abs(expected.Z - actual.Z) < angleEpsilon,
            $"{context} Z: expected {expected.Z}, got {actual.Z}");
        Assert.True(System.Math.Abs(expected.W - actual.W) < angleEpsilon,
            $"{context} W: expected {expected.W}, got {actual.W}");
    }

    private static void AssertInventoriesClose(ResourceInventory? expected, ResourceInventory? actual, string context)
    {
        const double epsilon = 1e-6;

        if (expected == null)
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        Assert.True(System.Math.Abs(expected.DryMassKg - actual.DryMassKg) < epsilon,
            $"{context} DryMassKg: expected {expected.DryMassKg}, got {actual.DryMassKg}");
        Assert.True(System.Math.Abs(expected.TotalMassKg - actual.TotalMassKg) < epsilon,
            $"{context} TotalMassKg: expected {expected.TotalMassKg}, got {actual.TotalMassKg}");
        Assert.Equal(expected.Tanks.Count, actual.Tanks.Count);

        for (var i = 0; i < expected.Tanks.Count; i++)
        {
            var expTank = expected.Tanks[i];
            var actTank = actual.Tanks[i];
            Assert.Equal(expTank.Definition.Name, actTank.Definition.Name);
            Assert.True(System.Math.Abs(expTank.Amount - actTank.Amount) < epsilon,
                $"{context} Tank {i} Amount: expected {expTank.Amount}, got {actTank.Amount}");
            Assert.True(System.Math.Abs(expTank.MaxAmount - actTank.MaxAmount) < epsilon,
                $"{context} Tank {i} MaxAmount: expected {expTank.MaxAmount}, got {actTank.MaxAmount}");
        }
    }
}
