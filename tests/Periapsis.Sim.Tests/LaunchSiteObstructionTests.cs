// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 796: a launch onto a pad where a vessel stands is refused (nothing changed) until the player has it recovered; a station in orbit is not in the way.</summary>
public class LaunchSiteObstructionTests
{
    private static (DemoFreePlaySession S, string Path, PartCatalogue Catalogue, IReadOnlyDictionary<string, double> Densities) Setup()
    {
        var s = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-795-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "launch.craft");
        File.WriteAllText(path, TestCraftHelper.TestCraftText);
        s.World.AddVessel(new RailsVessel(2, new OrbitalElements(3_000_000, 0, 0, 0, 0, 0, 0, 2), s.UniversalTime, "Test Station"), partNames: new[] { "demo.probeCore" });
        return (s, path, catalogue, densities);
    }

    [Fact]
    public void A_craft_on_the_pad_refuses_the_launch_and_nothing_is_removed()
    {
        var (s, path, catalogue, densities) = Setup();
        var before = s.World.Vessels.ToList();
        var standing = s.LaunchObstructionsAtSite(SpawnSite.Pad);
        Assert.Single(standing);

        var result = s.TrySpawnCraftAtSite(path, catalogue, densities, SpawnSite.Pad);

        Assert.False(result.Spawned);
        Assert.Single(result.Obstructed!);
        Assert.Equal(2, s.World.Vessels.Count);
        Assert.Equal(before, s.World.Vessels.ToList()); // the same entries, in the same order
    }

    [Fact]
    public void Clearing_the_site_recovers_the_craft_and_the_launch_then_goes_ahead_and_the_station_stays()
    {
        var (s, path, catalogue, densities) = Setup();
        Assert.Null(s.ClearLaunchSite(SpawnSite.Pad));
        Assert.Equal(1, s.RemovalCount);
        Assert.Equal(VesselRemoval.Recover, s.LastRemoval!.How);
        Assert.Empty(s.LaunchObstructionsAtSite(SpawnSite.Pad));
        Assert.Single(s.World.Vessels, v => v.Vessel.Name == "Test Station");

        var result = s.TrySpawnCraftAtSite(path, catalogue, densities, SpawnSite.Pad);

        Assert.True(result.Spawned);
        Assert.Null(result.Obstructed);
        Assert.Equal(2, s.World.Vessels.Count);
        Assert.Single(s.World.Vessels, v => v.Vessel.Name == "Test Station");
    }

    [Fact]
    public void A_station_in_orbit_is_not_in_the_way()
    {
        var (s, _, _, _) = Setup();
        var standing = s.LaunchObstructionsAtSite(SpawnSite.Pad);
        Assert.DoesNotContain(standing, v => v.VesselName == "Test Station");
    }

    [Fact]
    public void The_question_reads_as_the_installs_texts_do()
    {
        var standing = new[] { new LaunchObstruction("Kerbal X"), new LaunchObstruction("Probe") };
        Assert.Equal("LaunchPad not clear", LaunchObstructionTexts.Title("LaunchPad"));
        Assert.Equal("Kerbal X is already on the LaunchPad\nProbe is already on the LaunchPad", LaunchObstructionTexts.Message("LaunchPad", standing));
        Assert.Equal("Clear the LaunchPad and proceed\n(Recover Kerbal X, Probe)", LaunchObstructionTexts.ConfirmText("LaunchPad", standing));
        Assert.Equal("Abort the launch", LaunchObstructionTexts.CancelText());
    }
}
