// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Math;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 260: launch-crew rules moved out of the Unity host.</summary>
public class LaunchCrew260Tests
{
    private static readonly BodyRecord Body = new(2, 1e14, 3.5316e12, null, 600_000);

    private static CraftAssemblyPart[] Parts() => new[]
    {
        new CraftAssemblyPart("pod_1", "pod", new Pose(Vec3.Zero, Quat.Identity), 1.0, ParentInstanceId: null),
        new CraftAssemblyPart("tank_2", "tank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 1.0, ParentInstanceId: "pod_1"),
        new CraftAssemblyPart("lab_3", "lab", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: "tank_2"),
    };

    [Fact]
    public void Manifest_maps_part_indices_to_instance_ids_and_drops_out_of_range()
    {
        var byIndex = new Dictionary<int, IReadOnlyList<string>>
        {
            [0] = new[] { "A", "B" },
            [2] = new[] { "C" },
            [3] = new[] { "Dropped" },
            [-1] = new[] { "AlsoDropped" },
        };

        var manifest = LaunchCrew.ManifestByPartId(byIndex, Parts());

        Assert.NotNull(manifest);
        Assert.Equal(2, manifest!.Count);
        Assert.Equal(new[] { "A", "B" }, manifest["pod_1"]);
        Assert.Equal(new[] { "C" }, manifest["lab_3"]);
    }

    [Fact]
    public void Manifest_is_null_without_a_manifest_or_without_parts()
    {
        var byIndex = new Dictionary<int, IReadOnlyList<string>> { [0] = new[] { "A" } };
        Assert.Null(LaunchCrew.ManifestByPartId(null, Parts()));
        Assert.Null(LaunchCrew.ManifestByPartId(byIndex, null));
    }

    [Fact]
    public void Empty_manifest_is_not_null()
    {
        var manifest = LaunchCrew.ManifestByPartId(new Dictionary<int, IReadOnlyList<string>>(), Parts());
        Assert.NotNull(manifest);
        Assert.Empty(manifest!);
    }

    [Fact]
    public void Apply_rule_needs_a_manifest_or_a_game()
    {
        var some = new Dictionary<string, IReadOnlyList<string>>();
        Assert.False(LaunchCrew.ShouldApply(null, null));
        Assert.False(LaunchCrew.ShouldApply(null, ""));
        Assert.True(LaunchCrew.ShouldApply(some, null));
        Assert.True(LaunchCrew.ShouldApply(null, "sandbox"));
    }

    private static string SaveWithRoster(params string[] names)
    {
        var world = new SimWorld(new[] { Body }, new Dictionary<int, Vec3> { [2] = Vec3.Zero });
        var roster = new CrewRoster();
        foreach (var n in names)
            roster.Add(new CrewMember(n, CrewRole.Pilot, CrewStatus.Available));
        world.SetRoster(roster);
        return world.ToFlightSaveText();
    }

    private static LaunchRosterChoice Choose(CrewRoster def, string? text) =>
        LaunchCrew.ChooseRoster(def, text, new[] { Body }, new Dictionary<int, Vec3> { [2] = Vec3.Zero }, null);

    private static CrewRoster DefaultRoster() =>
        new(new[] { new CrewMember("Default One", CrewRole.Pilot, CrewStatus.Available) });

    [Fact]
    public void Roster_comes_from_the_game_save_when_there_is_one()
    {
        var choice = Choose(DefaultRoster(), SaveWithRoster("Saved Alpha", "Saved Beta"));

        Assert.Null(choice.Warning);
        Assert.Equal(new[] { "Saved Alpha", "Saved Beta" }, choice.Roster.Members.Select(m => m.Name));
    }

    [Fact]
    public void Roster_falls_back_to_a_copy_of_the_default_without_a_save()
    {
        var def = DefaultRoster();

        foreach (var text in new string?[] { null, "" })
        {
            var choice = Choose(def, text);
            Assert.Null(choice.Warning);
            Assert.Equal(new[] { "Default One" }, choice.Roster.Members.Select(m => m.Name));
            Assert.NotSame(def, choice.Roster);
        }
    }

    [Fact]
    public void Unreadable_save_gives_the_default_and_a_warning()
    {
        // A null body list makes the parse throw, which is the one failure the rule must absorb.
        var choice = LaunchCrew.ChooseRoster(DefaultRoster(), SaveWithRoster("Saved Alpha"), null!, null, null);

        Assert.StartsWith("[Periapsis] Launch crew: could not read the game", choice.Warning);
        Assert.Equal(new[] { "Default One" }, choice.Roster.Members.Select(m => m.Name));
    }
}
