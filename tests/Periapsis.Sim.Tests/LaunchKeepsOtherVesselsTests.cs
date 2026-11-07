// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 792: the vessels that exist (a station in orbit) survive a launch, a revert to launch (twice), a revert to the building, a warp, a save and a recovery.</summary>
public class LaunchKeepsOtherVesselsTests
{
    private const string StationName = "Test Station";
    private const double StationSemiMajorAxis = 3_000_000;

    private static (DemoFreePlaySession S, string Path, PartCatalogue Catalogue, IReadOnlyDictionary<string, double> Densities) Setup()
    {
        var s = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-792-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "launch.craft");
        File.WriteAllText(path, TestCraftHelper.TestCraftText);
        s.World.AddVessel(new RailsVessel(2, new OrbitalElements(StationSemiMajorAxis, 0, 0, 0, 0, 0, 0, 2), s.UniversalTime, StationName), partNames: new[] { "demo.probeCore" });
        return (s, path, catalogue, densities);
    }

    private static void AssertStation(DemoFreePlaySession s, int expectedCount)
    {
        Assert.Single(s.World.Vessels, v => v.Vessel.Name == StationName);
        Assert.Equal(expectedCount, s.World.Vessels.Count);
    }

    private static RevertRecord Launch(DemoFreePlaySession s, string path, PartCatalogue catalogue, IReadOnlyDictionary<string, double> densities)
    {
        Assert.True(s.TrySpawnCraftOnPad(path, catalogue, densities));
        return s.RecordLaunch("Craft", path, TestCraftHelper.TestCraftText, "VAB", SpawnSite.Pad, null);
    }

    [Fact]
    public void A_station_survives_launch_two_reverts_warp_save_and_recovery()
    {
        var (s, path, catalogue, densities) = Setup();
        var record = Launch(s, path, catalogue, densities);
        AssertStation(s, 2);
        Assert.NotEqual(StationName, s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name);

        for (var revert = 0; revert < 2; revert++)
        {
            s.Step(1.0);
            s.RestoreLaunchClock(record);
            Assert.True(s.TrySpawnCraftOnPad(path, catalogue, densities));
            AssertStation(s, 2);
        }

        for (var i = 0; i < 20; i++)
            s.Step(0.1, 1000.0);
        AssertStation(s, 2); // after the warp
        s.Frozen = true;
        s.DestroyDoomedUnloadedVessels(leavingFlight: true);
        AssertStation(s, 2);
        Assert.Equal(2, Periapsis.Sim.Save.FlightSave.FindVessels(s.World.ToFlightSaveText()).Count);

        s.Frozen = false;
        Assert.Null(s.RemoveVessel(DemoFreePlaySession.PrimaryVesselIndex, VesselRemoval.Recover));
        Assert.Single(s.World.Vessels, v => v.Vessel.Name == StationName);
    }

    [Fact]
    public void A_revert_to_launch_removes_what_the_flight_made_and_puts_back_what_the_launch_left()
    {
        var (s, path, catalogue, densities) = Setup();
        var record = Launch(s, path, catalogue, densities);
        s.World.AddVessel(new RailsVessel(2, new OrbitalElements(800_000, 0, 0, 0, 0, 0, 0, 2), s.UniversalTime, "Made in flight"), partNames: new[] { "demo.probeCore" });
        s.World.RemoveVessel(1); // the flight lost the station
        s.RestoreLaunchClock(record);
        Assert.Single(s.World.Vessels, v => v.Vessel.Name == StationName);
        Assert.DoesNotContain(s.World.Vessels, v => v.Vessel.Name == "Made in flight");
    }

    [Fact]
    public void A_revert_without_a_record_leaves_no_wreck_of_the_flown_craft_behind()
    {
        var (s, path, catalogue, densities) = Setup();
        Assert.True(s.TrySpawnCraftOnPad(path, catalogue, densities)); // no RecordLaunch: a run from the command line
        Assert.True(s.TryPrimaryPhys(out var phys, out _));
        s.SetPrimaryPhysics(phys with { Position = phys.Position + phys.Position.Normalized * 3000.0 }); // the flown craft is somewhere else than the launch point
        s.Step(0.1);
        s.DiscardFlownCraftForRevert();
        Assert.True(s.TrySpawnCraftOnPad(path, catalogue, densities));
        AssertStation(s, 2);
    }

    [Fact]
    public void A_revert_to_the_building_keeps_the_station()
    {
        var (s, path, catalogue, densities) = Setup();
        var record = Launch(s, path, catalogue, densities);
        s.Step(1.0);
        s.DiscardFlightForEditor(record);
        AssertStation(s, 1);
    }

    [Fact]
    public void A_revert_without_a_launch_snapshot_keeps_the_vessels_that_are_not_the_flown_craft()
    {
        var (s, path, catalogue, densities) = Setup();
        var record = Launch(s, path, catalogue, densities);
        typeof(DemoFreePlaySession).GetField("_launchOthers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(s, null);
        s.RestoreLaunchClock(record);
        AssertStation(s, 1);
    }
}
