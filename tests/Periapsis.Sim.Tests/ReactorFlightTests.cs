// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1440 (F9 of plan 1387): the fission reactor on the Near Future modded copy (<c>KspCorpus.RealInstallRoot</c>, with SystemHeat and Near Future Electrical): a reactor and a radiator on a pod reach a
/// steady state, the part window shows it, the saved vessel carries the heat state and a resumed session starts from it, and the family counts.
/// </summary>
[Trait("Tier", "Install")]
public class ReactorFlightTests
{
    private const string Module = "ModuleSystemHeatFissionReactor";
    private readonly ITestOutputHelper _out;

    public ReactorFlightTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "SystemHeat")) && Directory.Exists(Path.Combine(real, "GameData", "NearFutureElectrical")) ? real : null;
    }

    private static PartCatalogue Load(string root) => PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;

    private static AttachmentNode AnyNode(PartDefinition part, params string[] prefer)
    {
        var nodes = part.GetAttachmentNodes().ToList();
        foreach (var key in prefer)
            if (nodes.FirstOrDefault(n => n.Key == key) is { } found)
                return found;
        return nodes.First();
    }

    private static PartDefinition FindRadiator(PartCatalogue catalogue)
    {
        var radiators = catalogue.Parts.Where(p => p.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name").FirstOrDefault()?.Trim() == "ModuleSystemHeatRadiator")).ToList();
        return radiators.FirstOrDefault(p => p.Name == "foldingRadLarge") ?? radiators.First();
    }

    /// <summary>A pod, the 0.625 m reactor under it and a radiator under that.</summary>
    private static string ReactorCraft(string root, PartCatalogue catalogue, out string reactorPartName, out string radiatorPartName)
    {
        var pod = catalogue.ByName["mk1pod_v2"];
        var reactor = catalogue.ByName["nfe-reactor-0625-1"];
        var radiator = FindRadiator(catalogue);
        reactorPartName = reactor.Name;
        radiatorPartName = radiator.Name;
        var draft = new EditorAssemblyDraft();
        var parent = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        var reactorId = draft.Attach(parent, AnyNode(pod, "node_stack_bottom"), reactor.Name, AnyNode(reactor, "node_stack_top"), reactor.MassTonnes);
        draft.Attach(reactorId, AnyNode(reactor, "node_stack_bottom"), radiator.Name, AnyNode(radiator, "node_stack_top", "node_attach"), radiator.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1440-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "reactor-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "reactor-test").ToConfigString());
        return craft;
    }

    private static DemoFreePlaySession Session(string root, string craft) => FlightSessionBootstrap.Create(new FlightSessionRequest
    {
        InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = true,
    }).Session;

    private static string IdOf(DemoFreePlaySession session, string partName) =>
        session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    private static string Row(DemoFreePlaySession session, string id, string module, string field) =>
        session.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id).Where(s => s.Module == module).SelectMany(s => s.Fields).FirstOrDefault(f => f.Name == field).Value ?? "";

    private static double Number(string row) => double.Parse(row.Split(' ', '/')[0], System.Globalization.CultureInfo.InvariantCulture);

    [InstallFact]
    public void Counts_of_the_SystemHeat_family_modules_with_a_behaviour_after_the_fission_modules()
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
        foreach (var name in new[] { Module, "ModuleSystemHeatFissionFuelContainer", "ModuleSystemHeatResourceAnimator" })
        {
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
            Assert.Contains(name, byName.Keys);
        }
        Assert.True(supported > 42, "the reactor, the fuel container and the resource animator add to the 42 plan 1431 had");
    }

    [InstallFact]
    public void A_reactor_and_a_radiator_reach_a_steady_state_and_the_part_window_shows_it()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var craft = ReactorCraft(root, catalogue, out var reactorName, out var radiatorName);
        var session = Session(root, craft);
        const double dt = 1.0 / 20.0;
        for (var i = 0; i < 20; i++)
            session.Step(dt);
        var reactor = IdOf(session, reactorName);
        var radiator = IdOf(session, radiatorName);
        Assert.Equal("Offline", Row(session, reactor, Module, "Status"));
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, reactor, Module, "EnableManual")); // automatic control would idle on a full pool
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, reactor, Module, "Enable"));
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, radiator, "ModuleSystemHeatRadiator", "Activate"));
        var fuel0 = Number(Row(session, reactor, "ModuleSystemHeatFissionFuelContainer", "Stored:EnrichedUranium"));
        for (var i = 0; i < 20 * 120; i++) // two minutes: the throttle ramps in 20 s, the loop settles at the nominal temperature
            session.Step(dt);
        _out.WriteLine($"status {Row(session, reactor, Module, "Status")}; throttle {Row(session, reactor, Module, "Throttle")}; heat {Row(session, reactor, Module, "Output")}; electric {Row(session, reactor, Module, "Power")}; core {Row(session, reactor, Module, "CoreTemperature")}; loop {Row(session, reactor, "ModuleSystemHeat", "LoopTemperature")}; flux {Row(session, reactor, "ModuleSystemHeat", "LoopFlux")}; radiator {Row(session, radiator, "ModuleSystemHeatRadiator", "Rejection")}; fuel {Row(session, reactor, Module, "Fuel")}");
        Assert.Equal("Online", Row(session, reactor, Module, "Status"));
        Assert.True(Number(Row(session, reactor, Module, "Throttle")) > 99.0);
        // the shipped reactor: nominal 750 K, the loop stays there while the radiator can reject what the reactor makes
        var loopT = Number(Row(session, reactor, "ModuleSystemHeat", "LoopTemperature"));
        Assert.InRange(loopT, 749.0, 760.0);
        Assert.InRange(Number(Row(session, reactor, Module, "CoreTemperature")), 700.0, 760.0);
        Assert.Equal("100.00 %", Row(session, reactor, Module, "CoreIntegrity"));
        Assert.True(Number(Row(session, reactor, Module, "Power")) > 0.0);
        Assert.True(Number(Row(session, radiator, "ModuleSystemHeatRadiator", "Rejection")) > 0.0);
        // fuel went into depleted fuel
        Assert.True(Number(Row(session, reactor, "ModuleSystemHeatFissionFuelContainer", "Stored:EnrichedUranium")) < fuel0);
        Assert.True(Number(Row(session, reactor, "ModuleSystemHeatFissionFuelContainer", "Stored:DepletedFuel")) > 0.0);
    }

    [InstallFact]
    public void A_reactor_with_no_radiator_loses_its_part_to_the_overheat_rule_once_the_loop_stays_above_the_parts_limit()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var pod = catalogue.ByName["mk1pod_v2"];
        var reactor = catalogue.ByName["nfe-reactor-0625-1"];
        var draft = new EditorAssemblyDraft();
        var parent = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        draft.Attach(parent, AnyNode(pod, "node_stack_bottom"), reactor.Name, AnyNode(reactor, "node_stack_top"), reactor.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1440-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "hot-reactor.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "hot-reactor").ToConfigString());
        var session = Session(root, craft);
        const double dt = 1.0 / 20.0;
        for (var i = 0; i < 20; i++)
            session.Step(dt);
        var id = IdOf(session, reactor.Name);
        session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, Module, "EnableManual");
        session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, Module, "Enable");
        double peak = 0;
        for (var i = 0; i < 20 * 400 && session.LastOverheat is null; i++)
        {
            session.Step(dt);
            if (i % 20 == 0 && Row(session, id, "ModuleSystemHeat", "LoopTemperature") is { Length: > 1 } row && char.IsDigit(row[0]))
                peak = System.Math.Max(peak, Number(row));
        }
        _out.WriteLine($"loop peak {peak:F0} K; part limit {reactor.SourceNode.GetValues("maxTemp").FirstOrDefault()}; overheat {session.LastOverheat?.Message}");
        Assert.NotNull(session.LastOverheat);
        Assert.Contains(id, session.LastOverheat!.Value.PartIds);
        Assert.DoesNotContain(session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!, p => p.PartInstanceId == id);
    }

    [InstallFact]
    public void A_fuel_container_drives_its_colour_animators_from_the_tank_fill()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var pod = catalogue.ByName["mk1pod_v2"];
        var fuel = catalogue.ByName["nfe-nuclearfuel-0625-1"];
        var draft = new EditorAssemblyDraft();
        var parent = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        draft.Attach(parent, AnyNode(pod, "node_stack_bottom"), fuel.Name, AnyNode(fuel, "node_stack_top"), fuel.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1440-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "fuel-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "fuel-test").ToConfigString());
        var session = Session(root, craft);
        for (var i = 0; i < 20; i++)
            session.Step(1.0 / 20.0);
        var id = IdOf(session, fuel.Name);
        var scalars = session.ModuleScalars[id];
        _out.WriteLine($"fuelColor {scalars["fuelColor"]}, wasteColor {scalars["wasteColor"]}; stored {Row(session, id, "ModuleSystemHeatFissionFuelContainer", "Stored:EnrichedUranium")} / {Row(session, id, "ModuleSystemHeatFissionFuelContainer", "Stored:DepletedFuel")}");
        Assert.Equal(1.0, scalars["fuelColor"], 6); // the launch fill is full
        Assert.Equal(0.0, scalars["wasteColor"], 6); // and no depleted fuel yet
        var drivers = ModuleBehaviourRegistry.GlowDriversOf(fuel);
        Assert.Contains(drivers, d => d.Kind == GlowDriverKind.Scalar && d.ScalarId == "fuelColor");
        Assert.Contains(drivers, d => d.Kind == GlowDriverKind.Scalar && d.ScalarId == "wasteColor");
    }

    [InstallFact]
    public void The_saved_vessel_carries_the_heat_state_and_a_resumed_session_starts_from_it()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var craft = ReactorCraft(root, catalogue, out var reactorName, out var radiatorName);
        var session = Session(root, craft);
        const double dt = 1.0 / 20.0;
        for (var i = 0; i < 20; i++)
            session.Step(dt);
        var reactor = IdOf(session, reactorName);
        var radiator = IdOf(session, radiatorName);
        session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, reactor, Module, "EnableManual");
        session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, reactor, Module, "Enable");
        session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, radiator, "ModuleSystemHeatRadiator", "Activate");
        for (var i = 0; i < 20 * 60; i++)
            session.Step(dt);
        var coreBefore = Number(Row(session, reactor, Module, "CoreTemperature"));
        var loopBefore = Number(Row(session, reactor, "ModuleSystemHeat", "LoopTemperature"));
        Assert.True(coreBefore > 400.0 && loopBefore > 400.0, $"core {coreBefore}, loop {loopBefore}");

        var saved = session.World.ToFlightSaveText();
        var part = FlightSave.FindVessels(saved).Single().AssemblyParts.Single(p => p.PartInstanceId == reactor);
        var stateNode = Assert.Single(part.KeptModules!, n => n.GetValues("name").FirstOrDefault()?.Trim() == Periapsis.Sim.World.World.PartStateModuleName);
        Assert.NotEmpty(stateNode.GetValues("reactor.core"));
        Assert.Contains(stateNode.Children.OfType<Periapsis.Data.Config.ConfigPair>(), p => p.Key.StartsWith("member@", StringComparison.Ordinal));
        _out.WriteLine($"saved core {stateNode.GetValues("reactor.core")[0]}, loop {coreBefore}/{loopBefore}");

        // a fresh session of the same craft, resumed from the save: it starts at the saved temperatures, not at the pad's 290 K
        var fresh = Session(root, craft);
        FlightResume.Apply(fresh, saved);
        Assert.Equal(reactor, IdOf(fresh, reactorName));
        var coreAfter = Number(Row(fresh, reactor, Module, "CoreTemperature"));
        _out.WriteLine($"resumed core {coreAfter}");
        Assert.InRange(coreAfter, coreBefore - 1.0, coreBefore + 1.0);
        fresh.Step(dt);
        var loopAfter = Number(Row(fresh, reactor, "ModuleSystemHeat", "LoopTemperature"));
        _out.WriteLine($"resumed loop {loopAfter}");
        Assert.InRange(loopAfter, loopBefore - 15.0, loopBefore + 15.0);
    }
}
