// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1431: the heat-loop modules on the Near Future modded copy (<c>KspCorpus.RealInstallRoot</c>, with SystemHeat and Near Future Electrical): the counts of the SystemHeat modules that have a
/// behaviour, and a recycler on a pod whose converter heat warms its loop, shown in the part window.
/// </summary>
[Trait("Tier", "Install")]
public class SystemHeatFlightTests
{
    private readonly ITestOutputHelper _out;

    public SystemHeatFlightTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "SystemHeat")) && Directory.Exists(Path.Combine(real, "GameData", "NearFutureElectrical")) ? real : null;
    }

    private static PartCatalogue Load(string root) => PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;

    [InstallFact]
    public void Counts_of_the_SystemHeat_family_modules_with_a_behaviour()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var byName = new SortedDictionary<string, (int Instances, int Parts)>(StringComparer.Ordinal);
        int partsWithFamily = 0, partsAllSupported = 0;
        foreach (var part in catalogue.Parts)
        {
            var names = part.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name").FirstOrDefault()?.Trim()).Where(n => n != null && n.StartsWith("ModuleSystemHeat", StringComparison.Ordinal)).ToList();
            if (names.Count == 0)
                continue;
            partsWithFamily++;
            if (names.All(n => ModuleBehaviourRegistry.TryGet(n!, out _)))
                partsAllSupported++;
            foreach (var group in names.GroupBy(n => n!))
            {
                byName.TryGetValue(group.Key, out var v);
                byName[group.Key] = (v.Instances + group.Count(), v.Parts + 1);
            }
        }
        var total = byName.Values.Sum(v => v.Instances);
        var supported = byName.Where(kv => ModuleBehaviourRegistry.TryGet(kv.Key, out _)).Sum(kv => kv.Value.Instances);
        foreach (var (name, v) in byName)
            _out.WriteLine($"{name}: {v.Instances} modules on {v.Parts} parts, {(ModuleBehaviourRegistry.TryGet(name, out _) ? "behaviour" : "inert")}");
        _out.WriteLine($"SystemHeat-family module instances with a behaviour: {supported} of {total}; parts whose family modules all have one: {partsAllSupported} of {partsWithFamily}");
        // Plan 1431 gave the loop modules and the animator a behaviour (42 of 68); plan 1440 the reactor, the fuel container and the resource animator: every family module of the modded copy has one.
        Assert.True(supported > 0 && supported <= total);
        Assert.Equal(total, supported);
        Assert.Equal(partsWithFamily, partsAllSupported);
        foreach (var name in new[] { "ModuleSystemHeat", "ModuleSystemHeatRadiator", "ModuleSystemHeatExchanger", "ModuleSystemHeatSink", "ModuleSystemHeatConverter", "ModuleSystemHeatColorAnimator" })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
    }

    private static AttachmentNode Node(PartDefinition part, string key)
    {
        foreach (var n in part.GetAttachmentNodes())
            if (n.Key == key)
                return n;
        throw new InvalidOperationException($"{part.Name} has no {key}");
    }

    [InstallFact]
    public void A_recycler_converter_heats_its_loop_and_the_part_window_shows_it()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var pod = catalogue.ByName["mk1pod_v2"];
        var rec = catalogue.ByName["nfe-nuclear-recycler-25-1"];
        var draft = new EditorAssemblyDraft();
        var parent = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        draft.Attach(parent, Node(pod, "node_stack_bottom"), rec.Name, Node(rec, "node_stack_top"), rec.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1431-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "recycler-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "recycler-test").ToConfigString());

        var session = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = true,
        }).Session;
        const double dt = 1.0 / 60.0;
        for (var i = 0; i < 30; i++)
            session.Step(dt);
        var id = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName == rec.Name).PartInstanceId;
        string Row(string module, string label) => session.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id).Where(s => s.Module == module).SelectMany(s => s.Fields).FirstOrDefault(f => f.Name == label).Value ?? "";
        var before = Row("ModuleSystemHeat", "LoopTemperature");
        _out.WriteLine($"loop before: {before}; converter statuses: {Row("ModuleSystemHeatConverter:converterReprocess", "Status")}");
        Assert.Contains("K", before, StringComparison.Ordinal);
        Assert.Equal("Stopped", Row("ModuleSystemHeatConverter:converterReprocess", "Status"));

        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "ModuleSystemHeatConverter:converterReprocess", "Start"));
        // 175 kW into 5 m3 of default coolant: 175 * 1000 / (5 * 1000 * 4) = 8.75 K per second.
        for (var i = 0; i < 60 * 10; i++)
            session.Step(dt);
        var after = Row("ModuleSystemHeat", "LoopTemperature");
        _out.WriteLine($"loop after 10 s of converter heat: {after}");
        var temperature = double.Parse(after.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(temperature, 290.0 + 8.75 * 10.0 * 0.8, 290.0 + 8.75 * 10.0 * 1.2);
        Assert.Equal("Active", Row("ModuleSystemHeatConverter:converterReprocess", "Status"));
        Assert.Contains(session.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id).SelectMany(s => s.Fields), f => f.Name == "LoopFlux");
    }
}
