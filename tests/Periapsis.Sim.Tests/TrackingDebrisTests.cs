// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>A dropped stage that stays in orbit is kept, saved, listed under the Debris filter; one in the air is destroyed when unloaded (owner report, 2026-10-31).</summary>
public sealed class TrackingDebrisTests
{
    private readonly ITestOutputHelper _out;
    public TrackingDebrisTests(ITestOutputHelper o) => _out = o;

    private const string StackCraft = """
        ship = debris-stack
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = Decoupler.1_2
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = Decoupler.1_2
        	pos = 0,-0.455,0
        	rot = 0,0,0,1
        	link = fuelTank_3
        	attN = top,mk1pod_v2_1
        	istg = 0
        	dstg = 1
        	sqor = 0
        }
        PART
        {
        	part = fuelTank_3
        	pos = 0,-1.4,0
        	rot = 0,0,0,1
        	attN = top,Decoupler.1_2
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        """;

    private static DemoFreePlaySession Session(string dir, double altitude, double speedFactor)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var craftPath = Path.Combine(dir, "t.craft");
        File.WriteAllText(craftPath, StackCraft);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), bodiesConfigText: InstallCache.StockBodiesText(dataDir), spawnOnPad: true,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var pos = up * (body.EquatorialRadius!.Value + altitude);
        var vel = Vec3.Cross(up, Vec3.UnitZ).Normalized * System.Math.Sqrt(body.Mu / pos.Magnitude) * speedFactor;
        session.SetPrimaryPhysics(phys with { Position = pos, Velocity = vel });
        session.SpawnedOnPad = false;
        return session;
    }

    private static string NewDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-trackdebris-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static int DebrisRows(DemoFreePlaySession session) =>
        TrackingStationModel.Filter(TrackingStationModel.Rows(session.VesselList()), TrackingFilter.Debris).Count;

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_stage_dropped_in_orbit_is_kept_saved_and_listed_as_debris()
    {
        var dir = NewDir();
        try
        {
            var session = Session(dir, 90_000, 0.99375); // the owner's 73 x 90 km orbit, at its apoapsis
            session.SetControls(session.CurrentControls with { StageRequested = true });
            session.Step(0.02);
            session.SetControls(session.CurrentControls with { StageRequested = false });
            for (var s = 0; s < 20; s++)
                session.Step(0.02);
            Assert.Equal(2, session.VesselCount);
            Assert.Equal(1, DebrisRows(session));
            var saved = session.World.ToFlightSaveText();
            Assert.Equal(2, Periapsis.Sim.Save.FlightSave.FindVessels(saved).Count);

            // Rails warp through several orbits: the piece stays (it is still on a path above the air or out of it).
            for (var s = 0; s < 200; s++)
                session.Step(0.1, 1000.0);
            _out.WriteLine($"after warp: {session.VesselCount} vessels, UT {session.UniversalTime:F0}, debris rows {DebrisRows(session)}");
            Assert.Equal(2, session.VesselCount);
            Assert.Equal(1, DebrisRows(session));

            // The hub: flight left, nothing in the air, so the piece stays and is listed.
            session.Frozen = true;
            Assert.Equal(0, session.DestroyDoomedUnloadedVessels(leavingFlight: true));
            Assert.Equal(2, session.VesselCount);
            Assert.Equal(1, DebrisRows(session));
            var row = TrackingStationModel.Rows(session.VesselList()).Single(r => TrackingStationModel.ClassOf(r) == TrackingClass.Debris);
            _out.WriteLine($"debris row: {row.Name} type {row.TypeName} situation {row.Situation}");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_stage_dropped_in_the_air_on_a_falling_path_is_destroyed_when_unloaded()
    {
        var dir = NewDir();
        try
        {
            var session = Session(dir, 30_000, 0.3);
            session.SetControls(session.CurrentControls with { StageRequested = true });
            session.Step(0.02);
            session.SetControls(session.CurrentControls with { StageRequested = false });
            session.Step(0.02);
            Assert.Equal(2, session.VesselCount);
            Assert.Equal(1, DebrisRows(session));
            session.Frozen = true;
            Assert.Equal(1, session.DestroyDoomedUnloadedVessels(leavingFlight: true));
            Assert.Equal(1, session.VesselCount);
            Assert.Equal(0, DebrisRows(session));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
