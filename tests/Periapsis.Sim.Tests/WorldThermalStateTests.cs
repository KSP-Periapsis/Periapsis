// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 070 Block 4: part temperatures are partitioned by DecouplerSplit and RemoveParts,
/// destroyed part ids are dropped, and new vessels spawn at ambient.
/// </summary>
public class WorldThermalStateTests
{
    private static SimWorld MakeWorld()
    {
        var body = new BodyRecord(2, 1e14, 3.5316e12, null, 600_000);
        var positions = new Dictionary<int, Vec3> { [2] = Vec3.Zero };
        return new SimWorld(new[] { body }, positions);
    }

    private static RailsVessel MakeRails(int bodyId = 2)
    {
        var elements = new OrbitalElements(700_000, 0, 0, 0, 0, 0, 0, bodyId);
        return new RailsVessel(bodyId, elements, 0, "TestVessel");
    }

    /// <summary>
    /// Linear stack: pod → tank → decoupler → lowerTank → engine.
    /// Cutting at the decoupler with temperatures on both sides partitions them correctly.
    /// </summary>
    [Fact]
    public void DecouplerSplit_partitions_temperatures_by_part_ownership()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 8, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 6, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("dec_3", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "tank_2"),
            new CraftAssemblyPart("tank2_4", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_3"),
            new CraftAssemblyPart("eng_5", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank2_4"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        world.SetPartTemperatures(0, new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 300.0,
            ["tank_2"] = 350.0,
            ["dec_3"] = 400.0,
            ["tank2_4"] = 450.0,
            ["eng_5"] = 500.0,
        });

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_3" });

        Assert.Equal(1, debrisCount);
        var primary = world.Vessels[0];
        var debris = world.Vessels[1];

        // Primary should have pod and tank temperatures
        Assert.NotNull(primary.PartTemperatures);
        Assert.Equal(2, primary.PartTemperatures.Count);
        Assert.True(System.Math.Abs(primary.PartTemperatures["pod_1"] - 300.0) < 1e-9);
        Assert.True(System.Math.Abs(primary.PartTemperatures["tank_2"] - 350.0) < 1e-9);

        // Debris should have decoupler, lower tank, and engine temperatures
        Assert.NotNull(debris.PartTemperatures);
        Assert.Equal(3, debris.PartTemperatures.Count);
        Assert.True(System.Math.Abs(debris.PartTemperatures["dec_3"] - 400.0) < 1e-9);
        Assert.True(System.Math.Abs(debris.PartTemperatures["tank2_4"] - 450.0) < 1e-9);
        Assert.True(System.Math.Abs(debris.PartTemperatures["eng_5"] - 500.0) < 1e-9);
    }

    /// <summary>
    /// DecouplerSplit with null temperatures leaves both results at null.
    /// </summary>
    [Fact]
    public void DecouplerSplit_null_temperatures_stays_null()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_2" });

        Assert.Equal(1, debrisCount);
        Assert.Null(world.Vessels[0].PartTemperatures);
        Assert.Null(world.Vessels[1].PartTemperatures);
    }

    /// <summary>
    /// RemoveParts drops temperatures for destroyed parts and partitions the rest.
    /// </summary>
    [Fact]
    public void RemoveParts_drops_destroyed_temperatures_and_partitions_survivors()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_2"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        world.SetPartTemperatures(0, new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 300.0,
            ["tank_2"] = 350.0,    // This will be destroyed
            ["eng_3"] = 500.0,
        });

        var debrisCount = world.RemoveParts(0, new[] { "tank_2" });

        // After removal of tank_2, engine becomes orphaned and creates a debris vessel
        Assert.Equal(1, debrisCount);
        var primary = world.Vessels[0];
        var debris = world.Vessels[1];

        // Primary: pod only (tank_2 temperature dropped because it was destroyed)
        Assert.NotNull(primary.PartTemperatures);
        Assert.Single(primary.PartTemperatures);
        Assert.True(System.Math.Abs(primary.PartTemperatures["pod_1"] - 300.0) < 1e-9);
        Assert.False(primary.PartTemperatures.ContainsKey("tank_2"));

        // Debris: orphaned engine (inherits its temperature)
        Assert.NotNull(debris.PartTemperatures);
        Assert.Single(debris.PartTemperatures);
        Assert.True(System.Math.Abs(debris.PartTemperatures["eng_3"] - 500.0) < 1e-9);
    }

    /// <summary>
    /// Empty temperature map (no temperatures) after partitioning is stored as null.
    /// </summary>
    [Fact]
    public void DecouplerSplit_empty_temperatures_becomes_null()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        // Set temperatures but only on parts that will end up in debris
        world.SetPartTemperatures(0, new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["dec_2"] = 400.0,
            ["tank_3"] = 450.0,
        });

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_2" });

        // Primary gets an empty map (no temperatures for its parts), which becomes null
        Assert.Null(world.Vessels[0].PartTemperatures);

        // Debris gets the temperatures
        var debrisTemperatures = world.Vessels[1].PartTemperatures;
        Assert.NotNull(debrisTemperatures);
        Assert.Equal(2, debrisTemperatures.Count);
    }
}
