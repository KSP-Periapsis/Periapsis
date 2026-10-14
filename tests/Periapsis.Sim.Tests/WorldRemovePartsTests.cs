// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 062 Block 4: World.RemoveParts tests.
/// </summary>
public class WorldRemovePartsTests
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
    /// Root destroyed → heaviest piece is primary.
    /// </summary>
    [Fact]
    public void Root_destroyed_heaviest_piece_is_primary()
    {
        var world = MakeWorld();
        // pod (root) → tank → engine. Destroy pod. Tank+engine survive as one piece.
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_2"),
        };
        var inventory = new ResourceInventory(4500, new List<ResourceTank>(), 0);
        world.AddVessel(MakeRails(), inventory, parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["tank_2"] = 1200, ["eng_3"] = 500,
        };

        var debrisCount = world.RemoveParts(0, new HashSet<string> { "pod_1" }, dryMass);

        Assert.Equal(0, debrisCount); // only one surviving piece, no debris
        Assert.Single(world.Vessels);
        var primary = world.Vessels[0];
        Assert.Equal(2, primary.AssemblyParts!.Count);
        Assert.Contains(primary.AssemblyParts, p => p.PartInstanceId == "tank_2");
        Assert.Contains(primary.AssemblyParts, p => p.PartInstanceId == "eng_3");
        // Dry mass should be tank + engine = 1200 + 500 = 1700.
        Assert.Equal(1700, primary.Inventory!.DryMassKg, precision: 1);
    }

    /// <summary>
    /// Middle part destroyed → two pieces.
    /// </summary>
    [Fact]
    public void The_primary_keeps_its_launch_site_when_a_part_breaks_off()
    {
        // Owner 2026-10-08: a rover launched from the runway lost a part, and its Esc menu then
        // offered "Revert to VAB" because the rebuilt record dropped the launch site.
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 0, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(), new ResourceInventory(5000), parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        world.SetLaunchSite(0, "Runway");
        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["dec_2"] = 100, ["tank_3"] = 1200,
        };

        world.RemoveParts(0, new HashSet<string> { "dec_2" }, dryMass);

        Assert.Equal("Runway", world.Vessels[0].LaunchSite);
    }

    [Fact]
    public void Middle_part_destroyed_two_pieces()
    {
        var world = MakeWorld();
        // pod → decoupler → tank → engine. Destroy decoupler.
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
            new CraftAssemblyPart("eng_4", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_3"),
        };
        world.AddVessel(MakeRails(), new ResourceInventory(5000), parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["dec_2"] = 100, ["tank_3"] = 1200, ["eng_4"] = 500,
        };

        var debrisCount = world.RemoveParts(0, new HashSet<string> { "dec_2" }, dryMass);

        Assert.Equal(1, debrisCount);
        Assert.Equal(2, world.Vessels.Count);

        // Primary: pod (root survived).
        Assert.Single(world.Vessels[0].AssemblyParts!);
        Assert.Equal("pod_1", world.Vessels[0].AssemblyParts![0].PartInstanceId);

        // Debris: tank + engine (lost parent, became orphan root).
        Assert.Equal(2, world.Vessels[1].AssemblyParts!.Count);
    }

    /// <summary>
    /// Destroyed parts' tanks are dropped.
    /// </summary>
    [Fact]
    public void Destroyed_parts_tanks_dropped()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_2"),
        };
        var resourceDef = new Periapsis.Sim.Resources.ResourceDefinition("LiquidFuel", 5.0);
        var tanks = new List<ResourceTank>
        {
            new ResourceTank(resourceDef, 100, 200, OwnerPartInstanceId: "tank_2"),
        };
        var inventory = new ResourceInventory(4500, tanks, 0);
        world.AddVessel(MakeRails(), inventory, parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        // Destroy the tank — its tank should be dropped.
        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["tank_2"] = 1200, ["eng_3"] = 500,
        };

        world.RemoveParts(0, new HashSet<string> { "tank_2" }, dryMass);

        // Primary: pod (root survived). Engine lost its parent (tank), so it's a separate debris.
        var primary = world.Vessels[0];
        Assert.Single(primary.AssemblyParts!);
        Assert.True(primary.Inventory is null || primary.Inventory.Tanks.Count == 0);

        // Debris: engine (orphan).
        if (world.Vessels.Count > 1)
        {
            var debris = world.Vessels[1];
            Assert.Single(debris.AssemblyParts!);
            Assert.True(debris.Inventory is null || debris.Inventory.Tanks.Count == 0);
        }
    }

    /// <summary>
    /// Dry mass sums to the survivors' catalogue dry mass.
    /// </summary>
    [Fact]
    public void Dry_mass_sums_to_survivors_catalogue_dry_mass()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 4, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("dec_3", "Decoupler_1", new Pose(new Vec3(0, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "tank_2"),
            new CraftAssemblyPart("eng_4", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_3"),
        };
        world.AddVessel(MakeRails(), new ResourceInventory(5000), parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["tank_2"] = 1200, ["dec_3"] = 100, ["eng_4"] = 500,
        };

        // Destroy decoupler.
        world.RemoveParts(0, new HashSet<string> { "dec_3" }, dryMass);

        // Primary: pod + tank = 800 + 1200 = 2000.
        Assert.NotNull(world.Vessels[0].Inventory);
        Assert.Equal(2000, world.Vessels[0].Inventory!.DryMassKg, precision: 1);

        // Debris: engine = 500.
        if (world.Vessels.Count > 1)
        {
            Assert.NotNull(world.Vessels[1].Inventory);
            Assert.Equal(500, world.Vessels[1].Inventory!.DryMassKg, precision: 1);
        }
    }

    /// <summary>
    /// Activated ids partitioned: destroyed part's activated id is not on any vessel.
    /// </summary>
    [Fact]
    public void Activated_ids_partitioned()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_2"),
        };
        world.AddVessel(MakeRails(), new ResourceInventory(4500),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        world.SetActivatedPartIds(0, new HashSet<string>(StringComparer.Ordinal) { "eng_3" });

        // Destroy engine.
        world.RemoveParts(0, new HashSet<string> { "eng_3" });

        // Primary should have no activated ids (engine was the only one).
        var primary = world.Vessels[0];
        Assert.True(primary.ActivatedPartIds is null || primary.ActivatedPartIds.Count == 0);
    }

    /// <summary>
    /// DecouplerSplit with dry-mass lookup: heavy upper stage gets its catalogue dry mass.
    /// </summary>
    [Fact]
    public void DecouplerSplit_dry_mass_by_catalogue()
    {
        var world = MakeWorld();
        // Heavy pod (800 kg) + light decoupler (100 kg) + light tank (200 kg).
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 0, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(), new ResourceInventory(1100),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var dryMass = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["pod_1"] = 800, ["dec_2"] = 100, ["tank_3"] = 200,
        };

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" }, dryMassByPartId: dryMass);

        // Primary: pod = 800 kg (not 1100 * 1/3 = 367).
        Assert.NotNull(world.Vessels[0].Inventory);
        Assert.Equal(800, world.Vessels[0].Inventory!.DryMassKg, precision: 1);

        // Debris: decoupler + tank = 100 + 200 = 300.
        Assert.NotNull(world.Vessels[1].Inventory);
        Assert.Equal(300, world.Vessels[1].Inventory!.DryMassKg, precision: 1);
    }
}
