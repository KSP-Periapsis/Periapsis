// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 464: the person outside asking for their own action rows (the Board row scans the craft nearby) cost O(parts squared) with a big craft in the world.
/// The cached scan must answer exactly as the reference scan does; the timing is printed, not asserted tightly. Needs PERIAPSIS_KSP_INSTALL and
/// PERIAPSIS_BENCH_CRAFT (a 600-part craft, never in the repository).
/// </summary>
public class EvaActionsPerf464Tests
{
    private readonly ITestOutputHelper _out;
    public EvaActionsPerf464Tests(ITestOutputHelper o) => _out = o;

    private static readonly int BodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private static DemoFreePlaySession Launch(string root, string craftPath, out string name)
    {
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var s = DemoFreePlaySession.Create(
            bodyId: BodyId, bodiesConfigText: bodiesText, spawnOnPad: false, externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")), dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        s.TechParts = catalogue;
        var body = s.World.Bodies.First(b => b.Id == BodyId);
        var position = new Vec3(body.EquatorialRadius!.Value + 5000.0, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(BodyId, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        name = s.PrimaryCrew.Values.SelectMany(c => c).First();
        s.EvaStartsOnLadder = false;
        return s;
    }

    private static double MicrosPerCall(int calls, Action once)
    {
        for (var i = 0; i < 20; i++)
            once();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < calls; i++)
            once();
        return sw.Elapsed.TotalMilliseconds * 1000.0 / calls;
    }

    private void RunOn(string craftPath)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var s = Launch(root, craftPath, out var name);
        Assert.Null(s.GoEva(name));
        for (var i = 0; i < 10; i++)
            s.Step(0.02);
        var person = s.World.Vessels[P].AssemblyParts![0].PartInstanceId;
        var craft = Enumerable.Range(0, s.World.Vessels.Count).First(i => i != P && s.World.Vessels[i].Kind == VesselKind.Craft);
        var parts = s.World.Vessels[craft].AssemblyParts!;
        _out.WriteLine($"{parts.Count} parts in the craft");

        // The cached answer equals the reference answer for the nearest-seat question and for every part's Board button.
        Assert.Equal(s.WhyCannotBoardReference(), s.WhyCannotBoard());
        var seats = 0;
        foreach (var part in parts)
        {
            Assert.Equal(s.WhyCannotBoardPartReference(craft, part.PartInstanceId), s.WhyCannotBoardPart(craft, part.PartInstanceId));
            if (s.CrewCapacityOf(part.PartName) > 0) seats++;
        }
        _out.WriteLine($"{seats} parts with seats");
        Assert.Equal(s.WhyCannotBoardReference(), s.WhyCannotBoard()); // again, from the cache

        var before = MicrosPerCall(100, () => s.WhyCannotBoardReference());
        var after = MicrosPerCall(2000, () => s.WhyCannotBoard());
        var actions = MicrosPerCall(2000, () => s.GetAvailableActions(P, person));
        _out.WriteLine($"Board scan: reference {before:0.0} us, cached {after:0.0} us; person GetAvailableActions {actions:0.0} us");
        Assert.Contains(s.GetAvailableActions(P, person), a => a.ActionId == DemoFreePlaySession.ActionBoard);
    }

    [Fact]
    public void The_cached_boarding_scan_answers_as_the_reference_on_the_600_part_craft()
    {
        var path = Environment.GetEnvironmentVariable("PERIAPSIS_BENCH_CRAFT");
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { _out.WriteLine("no PERIAPSIS_BENCH_CRAFT"); return; }
        RunOn(path);
    }
}
