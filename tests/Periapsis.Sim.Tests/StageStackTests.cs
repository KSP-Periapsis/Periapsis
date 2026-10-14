// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// 051 Block 4: the flight HUD's stage stack lists every stageable part per stage, not just
/// engines, and marks the stage the next Space press fires. The marker is checked against what
/// staging actually does (activated ids and the vessel split), never against the snapshot itself.
/// </summary>
public class StageStackTests
{
    private readonly ITestOutputHelper _out;
    public StageStackTests(ITestOutputHelper o) => _out = o;

    // Recovery stack, top to bottom: chute, pod, decoupler, tank, engine. Fires engine (2), then
    // decoupler (1), then chute (0).
    private const string RecoveryCraftText = """
        ship = stage stack test
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = parachuteLarge_2
        	link = Decoupler_1_3
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = parachuteLarge_2
        	pos = 0,0.6630246,0
        	rot = 0,0,0,1
        	attN = node_stack_top,mk1pod_v2_1
        	istg = 0
        	dstg = 0
        	sqor = 0
        }
        PART
        {
        	part = Decoupler_1_3
        	pos = 0,-0.55,0
        	rot = 0,0,0,1
        	link = fuelTankSmallFlat_4
        	attN = node_stack_bottom,mk1pod_v2_1
        	istg = 1
        	dstg = 1
        	sqor = 1
        }
        PART
        {
        	part = fuelTankSmallFlat_4
        	pos = 0,-1.0,0
        	rot = 0,0,0,1
        	link = liquidEngine_5
        	attN = node_stack_bottom,Decoupler_1_3
        	istg = -1
        	dstg = 2
        	sqor = -1
        }
        PART
        {
        	part = liquidEngine_5
        	pos = 0,-2.0,0
        	rot = 0,0,0,1
        	attN = node_stack_bottom,fuelTankSmallFlat_4
        	istg = 2
        	dstg = 2
        	sqor = 2
        }
        """;

    [Fact]
    public void Recovery_stack_lists_every_stage_and_the_marker_is_what_fires()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);

        var dir = Path.Combine(Path.GetTempPath(), "periapsis-stagestack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "recovery.craft");
        File.WriteAllText(craftPath, RecoveryCraftText);
        try
        {
            var session = DemoFreePlaySession.Create(
                bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
                bodiesConfigText: bodiesText,
                spawnOnPad: true,
                externalCraftPath: craftPath,
                externalPartCatalogue: catalogue,
                externalResourceDensities: densities,
                physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
                dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
            session.SetControls(session.CurrentControls with { Throttle = 0 });
            session.Step(0.02);

            var rows = session.BuildFlightHudSnapshot()!.Value.StageStack!;
            _out.WriteLine(string.Join(" | ", rows.Select(r =>
                $"S{r.Stage} e{r.EngineCount} d{r.DecouplerCount} c{r.ParachuteCount}{(r.IsNextStageToFire ? " <" : "")}")));

            // One row per stage in firing order, each with the kind the craft file put there.
            Assert.Equal(new[] { 2, 1, 0 }, rows.Select(r => r.Stage));
            Assert.Equal((1, 0, 0), (rows[0].EngineCount, rows[0].DecouplerCount, rows[0].ParachuteCount));
            Assert.Equal((0, 1, 0), (rows[1].EngineCount, rows[1].DecouplerCount, rows[1].ParachuteCount));
            Assert.Equal((0, 0, 1), (rows[2].EngineCount, rows[2].DecouplerCount, rows[2].ParachuteCount));

            // Press 1: exactly the marked row's parts light.
            var marked = Assert.Single(rows, r => r.IsNextStageToFire);
            Assert.Equal(2, marked.Stage);
            Assert.Equal(session.CurrentStage, marked.Stage);
            Stage(session);
            var activated = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].ActivatedPartIds!;
            Assert.Equal(new[] { "liquidEngine_5" }, activated.OrderBy(s => s, StringComparer.Ordinal));

            // Press 2: the marker has moved to the decoupler, and firing it splits the vessel.
            rows = session.BuildFlightHudSnapshot()!.Value.StageStack!;
            marked = Assert.Single(rows, r => r.IsNextStageToFire);
            Assert.Equal(1, marked.Stage);
            Assert.Equal(1, marked.DecouplerCount);
            var vesselsBefore = session.World.Vessels.Count;
            Stage(session);
            Assert.Equal(vesselsBefore + 1, session.World.Vessels.Count);
            var primaryParts = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            Assert.DoesNotContain(primaryParts, p => p.PartInstanceId == "liquidEngine_5");

            // Press 3: the chute, the only part left in the marked row, is staged.
            rows = session.BuildFlightHudSnapshot()!.Value.StageStack!;
            marked = Assert.Single(rows, r => r.IsNextStageToFire);
            Assert.Equal(0, marked.Stage);
            Assert.Equal(1, marked.ParachuteCount);
            Stage(session);
            Assert.Contains("parachuteLarge_2",
                session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].ActivatedPartIds!);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void Stage(DemoFreePlaySession session)
    {
        session.SetControls(session.CurrentControls with { StageRequested = true });
        session.Step(0.02);
        session.SetControls(session.CurrentControls with { StageRequested = false });
        session.Step(0.02);
    }
}
