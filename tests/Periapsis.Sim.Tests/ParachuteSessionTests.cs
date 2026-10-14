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
/// Plan 050 through the session, on real data: a stage press must reach the chute's state machine.
/// </summary>
/// <remarks>
/// This seam was broken in the first cut and every unit test passed: staging added only engine ids
/// to <c>ActivatedPartIds</c>, so a staged chute stayed <see cref="ParachutePhase.Stowed"/> and a
/// recovery flight hit the ground at 188 m/s. On the pad the chute's whole cycle runs in one
/// place: staged → opens (1 atm is above every chute's threshold) → cut (landed, not moving).
/// </remarks>
public class ParachuteSessionTests
{
    private readonly ITestOutputHelper _out;
    public ParachuteSessionTests(ITestOutputHelper o) => _out = o;

    private const string CraftText = """
        ship = chute pad test
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = parachuteLarge_2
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
        """;

    [Fact]
    public void Staged_chute_on_the_pad_arms_opens_and_is_cut()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);

        var dir = Path.Combine(Path.GetTempPath(), "periapsis-chute-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "chute.craft");
        File.WriteAllText(craftPath, CraftText);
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

            for (var i = 0; i < 25; i++)
                session.Step(0.02);
            Assert.Equal(ParachutePhase.Stowed, session.ParachuteStates!["parachuteLarge_2"].Phase);

            session.SetControls(session.CurrentControls with { StageRequested = true });
            session.Step(0.02);
            Assert.Contains("parachuteLarge_2", session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].ActivatedPartIds!);

            var seen = new List<ParachutePhase>();
            for (var i = 0; i < 50 && session.ParachuteStates!["parachuteLarge_2"].Phase != ParachutePhase.Cut; i++)
            {
                seen.Add(session.ParachuteStates!["parachuteLarge_2"].Phase);
                session.Step(0.02);
            }
            _out.WriteLine("phases after staging: " + string.Join(",", seen.Distinct()));
            Assert.Equal(ParachutePhase.Cut, session.ParachuteStates!["parachuteLarge_2"].Phase);
            Assert.True(session.IsLanded);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
