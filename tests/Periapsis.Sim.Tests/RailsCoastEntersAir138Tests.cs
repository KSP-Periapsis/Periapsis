// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 138: a craft coasting on rails at 1x inside an atmosphere leaves the rails and meets the air. Before the fix a
/// coasting capsule (throttle 0) stayed on the rails path through the atmosphere after any time warp: no drag, no
/// heating. Corpus-guarded (real bodies, parts, cubes and Physics.cfg).
/// </summary>
public class RailsCoastEntersAir138Tests
{
    private readonly ITestOutputHelper _out;
    public RailsCoastEntersAir138Tests(ITestOutputHelper output) => _out = output;

    private const string CraftText = """
        ship = canopy heat test
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = parachuteSingle_2
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = parachuteSingle_2
        	pos = 0,0.6630246,0
        	rot = 0,0,0,1
        	attN = node_stack_top,mk1pod_v2_1
        	istg = 0
        	dstg = 0
        	sqor = 0
        }
        """;

    private DemoFreePlaySession? OrbitSession(double altitude)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-138-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "capsule.craft");
        File.WriteAllText(craftPath, CraftText);
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: altitude,
            bodiesConfigText: bodiesText,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
    }

    [Fact]
    public void A_coasting_craft_on_rails_inside_the_air_leaves_the_rails_and_slows()
    {
        var session = OrbitSession(50_000);
        if (session == null) return;
        Assert.Equal(FlightMode.Rails, session.FlightMode);
        Assert.True(session.TryPrimaryPhys(out var before, out var body));
        var speed0 = before.Velocity.Magnitude;

        for (var i = 0; i < 100; i++)
            session.Step(0.02); // 1x, throttle 0: the coasting path

        Assert.Equal(FlightMode.Physics, session.FlightMode);
        Assert.True(session.TryPrimaryPhys(out var after, out _));
        _out.WriteLine($"speed {speed0:F3} -> {after.Velocity.Magnitude:F3} m/s over 2 s at 50 km");
        Assert.True(after.Velocity.Magnitude < speed0 - 0.01, "drag must slow a craft in the air");
    }

    [Fact]
    public void A_coasting_craft_above_the_air_stays_on_rails()
    {
        var session = OrbitSession(100_000);
        if (session == null) return;
        Assert.Equal(FlightMode.Rails, session.FlightMode);
        for (var i = 0; i < 100; i++)
            session.Step(0.02);
        Assert.Equal(FlightMode.Rails, session.FlightMode);
    }
}
