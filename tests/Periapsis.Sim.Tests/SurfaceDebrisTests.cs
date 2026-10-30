// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 067: debris comes to rest on the ground or is destroyed by it — never orbits underground.
/// </summary>
public class SurfaceDebrisTests
{
    private readonly ITestOutputHelper _out;
    public SurfaceDebrisTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Underground_rails_orbit_is_removed_when_it_crosses_the_surface()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var body = session.World.Bodies.First(b => b.Id == DemoFreePlaySession.DefaultBodyId);
        var R = body.EquatorialRadius!.Value;
        var rAp = R + 200_000;
        var rPe = R - 40_000;
        var a = 0.5 * (rAp + rPe);
        var e = (rAp - rPe) / (rAp + rPe);
        // Far from the pad (other side of the planet), so it stays on rails.
        var el = new Periapsis.Sim.Orbit.OrbitalElements(a, e, 0, 0, 0, System.Math.PI, session.UniversalTime, body.Id);
        session.World.AddVessel(new RailsVessel(body.Id, el, session.UniversalTime, "Spent stage"));
        Assert.Equal(2, session.VesselCount);

        for (var i = 0; i < 400 && session.VesselCount > 1; i++)
        {
            session.Step(10.0, warpRate: 100);
            if (session.VesselCount > 1)
            {
                var r = session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude;
                Assert.True(r > R, $"debris seen {R - r:F0} m underground at step {i}");
            }
        }

        Assert.Equal(1, session.VesselCount);
        Assert.Equal(1, session.DebrisDestroyedCount);
        Assert.NotNull(session.LastDebrisLoss);
    }

    [Fact]
    public void Debris_destroyed_by_the_ground_queues_one_destruction_at_the_surface_for_the_head()
    {
        // Plan 480: a destroyed piece shows as a fireball and a boom; the session hands the head where (body-fixed) and how big.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var body = session.World.Bodies.First(b => b.Id == DemoFreePlaySession.DefaultBodyId);
        var R = body.EquatorialRadius!.Value;
        var rAp = R + 200_000;
        var rPe = R - 40_000;
        var el = new Periapsis.Sim.Orbit.OrbitalElements(0.5 * (rAp + rPe), (rAp - rPe) / (rAp + rPe), 0, 0, 0, System.Math.PI, session.UniversalTime, body.Id);
        session.World.AddVessel(new RailsVessel(body.Id, el, session.UniversalTime, "Spent stage"));
        session.DrainDestructions();
        for (var i = 0; i < 400 && session.VesselCount > 1; i++)
            session.Step(10.0, warpRate: 100);

        var events = session.DrainDestructions();
        Assert.Single(events);
        Assert.Equal(body.Id, events[0].BodyId);
        // A rails piece is caught on the step that takes it under the ground (a 10 s step at orbital speed: up to a few km under).
        Assert.InRange(events[0].BodyFixedPosition.Magnitude, R - 40_000.0, R + 1_000.0);
        Assert.False(events[0].Primary);
        Assert.Empty(session.DrainDestructions()); // drained
    }

    // Pod + decoupler + small tank. Optionally a radial chute on the tank and a Mk16 on the pod, both
    // staged with the decoupler, so the two halves descend together and stay inside the bubble.
    private static string Craft(bool chutes) => $$"""
        ship = debris test
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = Decoupler.1_2
        	{{(chutes ? "link = parachuteSingle_5" : "")}}
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = Decoupler.1_2
        	pos = 0,-0.455,0
        	rot = 0,0,0,1
        	link = fuelTankSmall_3
        	attN = top,mk1pod_v2_1
        	istg = 0
        	dstg = 1
        	sqor = 0
        }
        PART
        {
        	part = fuelTankSmall_3
        	pos = 0,-1.06,0
        	rot = 0,0,0,1
        	{{(chutes ? "link = parachuteRadial_4" : "")}}
        	attN = top,Decoupler.1_2
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        {{(chutes ? """
        PART
        {
        	part = parachuteRadial_4
        	pos = 0.65,-1.06,0
        	rot = 0,0,0,1
        	srfN = srfAttach,fuelTankSmall_3
        	istg = 0
        	dstg = 1
        	sqor = 0
        }
        PART
        {
        	part = parachuteSingle_5
        	pos = 0,0.2,0
        	rot = 0,0,0,1
        	attN = bottom,mk1pod_v2_1
        	istg = 0
        	dstg = 0
        	sqor = 0
        }
        """ : "")}}
        """;

    private DemoFreePlaySession? CreateOnInstall(string craftText, out string dir)
    {
        dir = "";
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }

        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);

        dir = Path.Combine(Path.GetTempPath(), "periapsis-debris-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "debris.craft");
        File.WriteAllText(craftPath, craftText);
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            bodiesConfigText: bodiesText,
            spawnOnPad: true,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
    }

    /// <summary>Lift the primary to <paramref name="heightMetres"/> above the pad at rest, then stage.</summary>
    private static void SplitAt(DemoFreePlaySession session, double heightMetres)
    {
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var pos = up * (phys.Position.Magnitude + heightMetres);
        session.SetPrimaryPhysics(phys with { Position = pos, Velocity = BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod) });
        session.SpawnedOnPad = false;
        session.SetControls(session.CurrentControls with { StageRequested = true });
        session.Step(0.02);
        Assert.Equal(2, session.VesselCount);
    }

    private string Describe(DemoFreePlaySession session)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < session.VesselCount; i++)
        {
            var v = session.World.Vessels[i];
            sb.Append($"[{i}] held={v.LandedBodyFixed.HasValue} sit={v.Sit} parts={v.AssemblyParts?.Count} ");
        }
        sb.Append($"destroyed={session.DebrisDestroyedCount} {session.LastDebrisLoss?.Message}");
        _out.WriteLine(sb.ToString());
        return sb.ToString();
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Booster_split_at_300_m_ends_landed_or_destroyed_and_stays_through_warp()
    {
        var session = CreateOnInstall(Craft(chutes: false), out var dir);
        Assert.NotNull(session);
        try
        {
            SplitAt(session, 300);
            // Free fall from 300 m takes ~8 s; give it 30.
            for (var i = 0; i < 1500; i++)
                session.Step(0.02);
            var state = Describe(session);

            var resolved = session.DebrisDestroyedCount > 0
                || (session.VesselCount > 1 && session.World.Vessels[1].LandedBodyFixed is not null);
            Assert.True(resolved, "booster must be held on the surface or destroyed: " + state);

            if (session.VesselCount > 1)
            {
                var body = session.World.Bodies.First(b => b.Id == session.World.Vessels[1].Vessel.DominantBodyId);
                var before = session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude;
                for (var i = 0; i < 60; i++)
                    session.Step(60.0, warpRate: 1000);
                var after = session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude;
                Assert.NotNull(session.World.Vessels[1].LandedBodyFixed);
                Assert.True(System.Math.Abs(after - before) < 0.5, $"held booster drifted {after - before:F2} m in 1 h");
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Booster_with_a_chute_from_1_km_lands_below_its_tolerance()
    {
        var session = CreateOnInstall(Craft(chutes: true), out var dir);
        Assert.NotNull(session);
        try
        {
            SplitAt(session, 1000);
            Assert.Contains(session.World.Vessels[1].AssemblyParts!, p => p.PartName == "parachuteRadial");
            for (var i = 0; i < 15000 && session.World.Vessels.Count > 1 && session.World.Vessels[1].LandedBodyFixed is null; i++)
                session.Step(0.02);
            var state = Describe(session);
            Assert.Equal(0, session.DebrisDestroyedCount);
            Assert.True(session.VesselCount > 1 && session.World.Vessels[1].LandedBodyFixed is not null,
                "chuted booster must land and be held: " + state);
            // Decoupler, tank and chute: nothing broke.
            Assert.Equal(3, session.World.Vessels[1].AssemblyParts!.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
