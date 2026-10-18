// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 071a crew model: crew occupants are partitioned by part ownership in split operations,
/// destroyed crewed parts lose their occupants, and crew status is tracked.
/// </summary>
public class WorldCrewTests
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
    /// Linear stack with crewed parts: pod → tank → decoupler → lower tank → engine.
    /// Cutting at the decoupler partitions crew by part ownership.
    /// </summary>
    [Fact]
    public void DecouplerSplit_partitions_crew_by_part_ownership()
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

        world.SetCrew(0, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["pod_1"] = new[] { "Pilot_1", "Engineer_1" },
            ["tank2_4"] = new[] { "Scientist_1" },
        });

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_3" });

        Assert.Equal(1, debrisCount);
        var primary = world.Vessels[0];
        var debris = world.Vessels[1];

        // Primary should have crew from pod only (tank_2 has no crew)
        Assert.NotNull(primary.Crew);
        Assert.Single(primary.Crew);
        Assert.True(primary.Crew["pod_1"].SequenceEqual(new[] { "Pilot_1", "Engineer_1" }));

        // Debris should have crew from lower tank only
        Assert.NotNull(debris.Crew);
        Assert.Single(debris.Crew);
        Assert.True(debris.Crew["tank2_4"].SequenceEqual(new[] { "Scientist_1" }));
        Assert.False(debris.Crew.ContainsKey("pod_1"));
    }

    /// <summary>
    /// DecouplerSplit with no crew leaves both results at null.
    /// </summary>
    [Fact]
    public void DecouplerSplit_null_crew_stays_null()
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
        Assert.Null(world.Vessels[0].Crew);
        Assert.Null(world.Vessels[1].Crew);
    }

    /// <summary>
    /// LoseAllCrew marks all crew aboard as Lost and clears the vessel's crew.
    /// </summary>
    [Fact]
    public void LoseAllCrew_marks_occupants_as_lost()
    {
        var world = MakeWorld();
        // Plan 344: outside sandbox the people who die go missing for the respawn delay (they are no longer lost for good).
        world.CrewReturnsAtOnce = false;
        var roster = new CrewRoster();
        roster.Add(new CrewMember("Pilot_1", CrewRole.Pilot, CrewStatus.Available));
        roster.Add(new CrewMember("Engineer_1", CrewRole.Engineer, CrewStatus.Available));
        roster.Add(new CrewMember("Scientist_1", CrewRole.Scientist, CrewStatus.Available));
        world.SetRoster(roster);

        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 2, 0), Quat.Identity), 1.0, ParentInstanceId: null),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        world.SetCrew(0, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["pod_1"] = new[] { "Pilot_1", "Engineer_1" },
        });

        var lost = world.LoseAllCrew(0);

        // Lost crew should be returned
        Assert.Equal(2, lost.Count);
        Assert.Contains("Pilot_1", lost);
        Assert.Contains("Engineer_1", lost);

        // LastLostCrew should match
        Assert.Equal(2, world.LastLostCrew.Count);

        // Vessel should have no crew
        Assert.Null(world.Vessels[0].Crew);

        // Roster should show Lost status
        Assert.Equal(CrewStatus.Missing, world.Roster.Find("Pilot_1")?.Status);
        Assert.Equal(CrewStatus.Missing, world.Roster.Find("Engineer_1")?.Status);
        Assert.Equal(world.UniversalTime + CrewRoster.RespawnDelaySeconds, world.Roster.Find("Pilot_1")!.RespawnAtUt!.Value, 3);

        // Scientist should still be Available
        Assert.Equal(CrewStatus.Available, world.Roster.Find("Scientist_1")?.Status);
    }

    /// <summary>
    /// LoseAllCrew on a vessel with no crew returns empty list and sets LastLostCrew to empty.
    /// </summary>
    [Fact]
    public void LoseAllCrew_uncrewed_returns_empty()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 2, 0), Quat.Identity), 1.0, ParentInstanceId: null),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        var lost = world.LoseAllCrew(0);

        Assert.Empty(lost);
        Assert.Empty(world.LastLostCrew);
    }

    /// <summary>
    /// DecouplerSplit preserves vessel kind (Craft, Eva, Flag).
    /// </summary>
    [Fact]
    public void DecouplerSplit_preserves_vessel_kind()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
        };
        var rails = MakeRails();
        world.AddVessel(rails,
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        // Change kind to Eva (normally this would only happen when EVA is created)
        world.SetOnRails(0, false);  // just to get access to set the vessel state
        var vessel = world.Vessels[0];
        world.AddVessel(new WorldVessel(vessel.Vessel, vessel.Inventory, vessel.PartNames,
            vessel.Sit, vessel.AssemblyParts, vessel.Attitude, vessel.OnRails,
            Kind: VesselKind.Eva));

        // Now decouple the vessel with Eva kind
        var debrisCount = world.DecouplerSplit(world.Vessels.Count - 1, new HashSet<string> { "dec_2" });

        // Both primary and debris should be Eva kind
        var primary = world.Vessels[world.Vessels.Count - 2];
        var debris = world.Vessels[world.Vessels.Count - 1];
        Assert.Equal(VesselKind.Eva, primary.Kind);
        Assert.Equal(VesselKind.Eva, debris.Kind);
    }
}
