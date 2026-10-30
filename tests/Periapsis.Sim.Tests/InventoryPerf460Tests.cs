// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.IO;
using System.Text;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Inventory roadmap step 10 (plan 460): what the inventory costs per physics step and per UI refresh. The zero-work and cache checks are exact and always run (install-backed);
/// the timings print numbers and assert only a loose ceiling, because a wall-clock budget is not a unit test. The 600-part reading needs the benchmark craft's path in
/// <c>PERIAPSIS_BENCH_CRAFT</c> (the file is never in the repository).
/// </summary>
[Trait("Tier", "Install")]
public class InventoryPerf460Tests
{
    private readonly ITestOutputHelper _out;
    public InventoryPerf460Tests(ITestOutputHelper o) => _out = o;

    private static readonly int BodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    /// <summary>A pod with <paramref name="containers"/> cargo containers stacked below it (each holds one repair kit when it launches).</summary>
    private static string ManyContainersCraft(int containers)
    {
        var sb = new StringBuilder("ship = many containers\nversion = Periapsis 0.1\ntype = VAB\nrot = 0,0,0,1\n");
        for (var i = 0; i <= containers; i++)
        {
            var name = i == 0 ? "mk1pod_v2_0" : "cargoContainer_" + i;
            sb.Append("PART\n{\n\tpart = ").Append(name).Append("\n\tpos = 0,").Append((-i * 0.5).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(",0\n\trot = 0,0,0,1\n\tistg = -1\n\tdstg = 0\n\tsqor = -1\n");
            if (i < containers)
            {
                var next = "cargoContainer_" + (i + 1);
                sb.Append("\tlink = ").Append(next).Append("\n\tattN = bottom,").Append(next).Append('\n');
            }
            if (i > 0)
                sb.Append("\tattN = top,").Append(i == 1 ? "mk1pod_v2_0" : "cargoContainer_" + (i - 1)).Append('\n');
            if (i > 0)
                sb.Append("\tMODULE\n\t{\n\t\tname = ModuleInventoryPart\n\t\tSTOREDPARTS\n\t\t{\n\t\t\tSTOREDPART\n\t\t\t{\n\t\t\t\tslotIndex = 0\n\t\t\t\tpartName = evaRepairKit\n\t\t\t\tquantity = 2\n\t\t\t\tstackCapacity = 4\n\t\t\t}\n\t\t}\n\t}\n");
            sb.Append("}\n");
        }
        return sb.ToString();
    }

    private sealed class Rig : IDisposable
    {
        public DemoFreePlaySession Session = null!;
        public string Name = "";
        public string Dir = "";
        public void Dispose() { if (Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true); }
    }

    private static Rig Launch(string root, string craftText = "", string? craftPath = null)
    {
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var rig = new Rig { Dir = Path.Combine(Path.GetTempPath(), "periapsis-460-" + Guid.NewGuid().ToString("N")) };
        Directory.CreateDirectory(rig.Dir);
        if (craftPath is null)
        {
            craftPath = Path.Combine(rig.Dir, "many.craft");
            File.WriteAllText(craftPath, craftText);
        }
        var s = DemoFreePlaySession.Create(
            bodyId: BodyId, bodiesConfigText: bodiesText, spawnOnPad: false, externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")), dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        s.TechParts = catalogue;
        rig.Session = s;
        var body = s.World.Bodies.First(b => b.Id == BodyId);
        var position = new Vec3(body.EquatorialRadius!.Value + 5000.0, 0, 0); // high enough that nothing lands during a reading
        s.SetPrimaryPhysics(new PhysicsState(BodyId, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        rig.Name = s.PrimaryCrew.Values.SelectMany(c => c).First();
        s.EvaStartsOnLadder = false;
        return rig;
    }

    private static double MsPerStep(DemoFreePlaySession s, int steps)
    {
        for (var i = 0; i < 30; i++)
            s.Step(0.02);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < steps; i++)
            s.Step(0.02);
        return sw.Elapsed.TotalMilliseconds / steps;
    }

    private static double MicrosPerCall(int calls, Action once)
    {
        for (var i = 0; i < 50; i++)
            once();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < calls; i++)
            once();
        return sw.Elapsed.TotalMilliseconds * 1000.0 / calls;
    }

    [InstallFact]
    public void A_craft_without_inventory_content_adds_no_state_and_a_step_leaves_the_inventory_states_untouched()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var plain = Launch(root, ManyContainersCraft(0));
        Assert.Null(plain.Session.World.Vessels[P].InventoryStates);
        for (var i = 0; i < 100; i++)
            plain.Session.Step(0.02);
        Assert.Null(plain.Session.World.Vessels[P].InventoryStates);

        using var full = Launch(root, ManyContainersCraft(40));
        var before = full.Session.World.Vessels[P].InventoryStates;
        Assert.NotNull(before);
        Assert.Equal(40, before!.Count);
        for (var i = 0; i < 100; i++)
            full.Session.Step(0.02);
        Assert.Same(before, full.Session.World.Vessels[P].InventoryStates); // 100 steps rewrote nothing
    }

    [InstallFact]
    public void Stored_items_do_not_change_the_flight_of_a_craft_and_a_save_mid_outing_returns_every_container_and_the_persons_slots()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var full = Launch(root, ManyContainersCraft(12));
        using var bare = Launch(root, ManyContainersCraft(12));
        bare.Session.World.SetInventoryStates(P, null);
        for (var i = 0; i < 150; i++) { full.Session.Step(0.02); bare.Session.Step(0.02); }
        // The stored mass is not counted (owner observation 3 is still [H]), so the two flights are the same one.
        Assert.True(full.Session.TryPrimaryPhys(out var a, out _));
        Assert.True(bare.Session.TryPrimaryPhys(out var b, out _));
        Assert.True((a.Position - b.Position).Magnitude < 1e-9 && (a.Velocity - b.Velocity).Magnitude < 1e-9, $"{a.Position} vs {b.Position}");

        // Resume mid-outing: the person is outside with the pod and its 12 containers beside them; a save and a load return all of it.
        var s = full.Session;
        Assert.Null(s.GoEva(full.Name));
        for (var i = 0; i < 10; i++)
            s.Step(0.02);
        var loaded = Periapsis.Sim.World.World.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies);
        Assert.Equal(s.World.Vessels.Count, loaded.Vessels.Count);
        for (var v = 0; v < s.World.Vessels.Count; v++)
        {
            var was = s.World.Vessels[v].InventoryStates;
            var now = loaded.Vessels[v].InventoryStates;
            Assert.Equal(was?.Count ?? 0, now?.Count ?? 0);
            if (was is null)
                continue;
            foreach (var (part, text) in was)
                Assert.Equal(Periapsis.Sim.Inventory.InventoryStateCodec.ReadModule(text)!.Stored.Select(i => (i.PartName, i.Quantity)),
                    Periapsis.Sim.Inventory.InventoryStateCodec.ReadModule(now![part])!.Stored.Select(i => (i.PartName, i.Quantity)));
        }
        Assert.Contains(s.World.Vessels, v => v.Kind == VesselKind.Eva && v.InventoryStates is { Count: 1 });
        Assert.Equal(12, s.World.Vessels.Where(v => v.Kind == VesselKind.Craft).Sum(v => v.InventoryStates?.Count ?? 0));
    }

    [InstallFact]
    public void The_persons_item_answers_follow_a_change_through_the_cache()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var rig = Launch(root, ManyContainersCraft(1));
        var s = rig.Session;
        Assert.Null(s.GoEva(rig.Name));
        var person = s.World.Vessels[P].AssemblyParts![0].PartInstanceId;
        Assert.True(s.EvaHasItem(DemoFreePlaySession.EvaJetpackItem));
        Assert.Equal(1, s.CarriedCount(DemoFreePlaySession.EvaJetpackItem)); // answered and cached
        Assert.Equal(0, s.CarriedCount(DemoFreePlaySession.EvaRepairKitItem));
        var holder = EditorInventory.Open(s.PartDefinitionByName(DemoFreePlaySession.EvaPartName)!, s.World.Vessels[P].InventoryStates![person], s.ItemCatalogue!)!;
        for (var i = 0; i < holder.Items.SlotCount; i++)
            holder.Items.TryRemove(i, holder.Items[i]?.Quantity ?? 0, out _);
        s.World.SetInventoryStates(P, new Dictionary<string, string> { [person] = holder.ToText() }); // the slots emptied: a new text
        Assert.False(s.EvaHasItem(DemoFreePlaySession.EvaJetpackItem));
        Assert.Equal(0, s.CarriedCount(DemoFreePlaySession.EvaJetpackItem));
    }

    [InstallFact]
    public void Inventory_cost_per_step_and_per_refresh_on_a_craft_with_many_containers()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        Measure(root, ManyContainersCraft(120), null, "120 containers");
    }

    [InstallFact]
    public void Inventory_cost_per_step_and_per_refresh_on_the_600_part_benchmark_craft()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        var path = Environment.GetEnvironmentVariable("PERIAPSIS_BENCH_CRAFT");
        if (root == null || string.IsNullOrEmpty(path) || !File.Exists(path)) { _out.WriteLine("no install or no PERIAPSIS_BENCH_CRAFT"); return; }
        Measure(root, "", path, "600 parts");
    }

    private void Measure(string root, string craftText, string? craftPath, string label)
    {
        using var rig = Launch(root, craftText, craftPath);
        using var bare = Launch(root, craftText, craftPath); // the same craft with the inventory content stripped: the A/B baseline
        var s = rig.Session;
        var withStates = s.World.Vessels[P].InventoryStates;
        bare.Session.World.SetInventoryStates(P, null);
        _out.WriteLine($"{label}: {s.World.Vessels[P].AssemblyParts!.Count} parts, {withStates?.Count ?? 0} with inventory content");

        // Interleaved blocks so a warm-up or a landing hits both alike.
        for (var i = 0; i < 40; i++) { s.Step(0.02); bare.Session.Step(0.02); }
        double msWith = 0, msWithout = 0;
        const int blocks = 8, perBlock = 25;
        for (var b = 0; b < blocks; b++)
        {
            var sw = Stopwatch.StartNew();
            for (var i = 0; i < perBlock; i++) s.Step(0.02);
            msWith += sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            for (var i = 0; i < perBlock; i++) bare.Session.Step(0.02);
            msWithout += sw.Elapsed.TotalMilliseconds;
        }
        var stepWith = msWith / (blocks * perBlock);
        var stepWithout = msWithout / (blocks * perBlock);
        _out.WriteLine($"step ms with content {stepWith:0.000}, without {stepWithout:0.000}");

        // Refresh costs: one container's slots row (a window refresh) and every container's (the worst case, a head that asked for all).
        var ids = s.World.Vessels[P].AssemblyParts!.Select(p => p.PartInstanceId).Where(id => s.HasInventory(P, id)).ToList();
        _out.WriteLine($"{ids.Count} containers");
        if (ids.Count > 0)
        {
            var one = ids[0];
            _out.WriteLine($"one row: {MicrosPerCall(2000, () => s.InventoryRowOf(P, one)):0.0} us");
            _out.WriteLine($"all rows: {MicrosPerCall(50, () => { foreach (var id in ids) s.InventoryRowOf(P, id); }):0.0} us");
        }

        Assert.Null(s.GoEva(rig.Name));
        for (var i = 0; i < 10; i++)
            s.Step(0.02);
        var person = s.World.Vessels[P].AssemblyParts![0].PartInstanceId;
        _out.WriteLine($"person: EvaHasItem {MicrosPerCall(5000, () => s.EvaHasItem(DemoFreePlaySession.EvaJetpackItem)):0.00} us, CarriedCount {MicrosPerCall(5000, () => s.CarriedCount(DemoFreePlaySession.EvaRepairKitItem)):0.00} us, CarriedRow {MicrosPerCall(2000, () => s.CarriedRow()):0.00} us");
        _out.WriteLine($"person: GetAvailableActions {MicrosPerCall(500, () => s.GetAvailableActions(P, person)):0.0} us");
        _out.WriteLine($"step ms outside {MsPerStep(s, 200):0.000}");
        Assert.True(stepWith < stepWithout * 1.5 + 0.5, $"content must not slow a step: {stepWith} vs {stepWithout}");
    }
}
