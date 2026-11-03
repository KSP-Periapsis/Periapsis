// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1395: the module-behaviour layer on the Near Future modded copy (<c>KspCorpus.RealInstallRoot</c>; returns early without the Near Future Solar and Electrical folders). Counts the plugin modules
/// that leave the unsupported report, reads the curved panels' rates through the part switch, steps a curved panel in sunlight against its config, and charges and discharges a capacitor on a flown craft.
/// </summary>
[Trait("Tier", "Install")]
public class ModuleBehaviourFlightTests
{
    private readonly ITestOutputHelper _out;

    public ModuleBehaviourFlightTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "NearFutureSolar")) && Directory.Exists(Path.Combine(real, "GameData", "NearFutureElectrical")) ? real : null;
    }

    private static PartCatalogue Load(string root) => PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;

    private static readonly string[] CurvedParts =
    {
        "nfs-panel-deploying-curved-25-1", "nfs-panel-deploying-curved-375-1", "nfs-panel-static-curved-25-1", "nfs-panel-static-curved-375-1",
    };

    [InstallFact]
    public void The_curved_panels_and_capacitors_leave_the_unsupported_report()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var support = catalogue.Modules;
        var names = support.Unsupported.Select(u => u.Name).ToHashSet();
        Assert.DoesNotContain("ModuleCurvedSolarPanel", names);
        Assert.DoesNotContain("DischargeCapacitor", names);
        var partsNow = support.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        var regained = catalogue.Parts.Count(p => ModuleSupport.ModuleNamesOf(p).Any(n => n is "ModuleCurvedSolarPanel" or "DischargeCapacitor")
            && support.UnsupportedOf(p).Count == 0);
        _out.WriteLine($"parts with an unsupported module: {partsNow} now, {partsNow + regained} before ({regained} parts left only because of the curved panel or the capacitor); unsupported modules {support.Unsupported.Count} now, {support.Unsupported.Count + 2} before");
        Assert.Equal(9, regained);
    }

    [InstallFact]
    public void A_curved_panel_reads_the_rate_of_its_part_switch_subtype()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        foreach (var name in CurvedParts)
        {
            var def = catalogue.ByName[name];
            Assert.True(SolarPanelData.TryRead(def, out var entry), name);
            var deploys = name.Contains("deploying", StringComparison.Ordinal);
            Assert.Equal(deploys, entry.IsDeployable);
            _out.WriteLine($"{name}: default subtype {entry.GenerationRate} EC/s, deployable {entry.IsDeployable}");
        }
        // The 2.5 m deploying panel's three subtypes from its config (7.5, 10, 13 by IDENTIFIER/DATA).
        var panel = catalogue.ByName["nfs-panel-deploying-curved-25-1"];
        foreach (var (subtype, rate) in new[] { ("Basic", 7.5), ("Advanced", 10.0), ("Concentrating", 13.0) })
        {
            var bound = panel.WithB9Choices(new Dictionary<string, string> { ["cellSwitch"] = subtype });
            Assert.True(SolarPanelData.TryRead(bound, out var e));
            Assert.Equal(rate, e.GenerationRate, 6);
        }
    }

    [InstallFact]
    public void A_curved_panel_in_full_sun_gives_its_config_rate_when_extended_and_nothing_when_retracted()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var def = catalogue.ByName["nfs-panel-deploying-curved-25-1"];
        Assert.True(SolarPanelData.TryRead(def, out var entry));
        var part = new CraftAssemblyPart("panel_1", def.Name, new Pose(Vec3.Zero, Quat.Identity), MassKg: 178.0);
        var inventory = new ResourceInventory(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 1000) });
        var solar = new Dictionary<string, SolarPanelEntry> { [def.Name] = entry };
        var snapshot = ElectricalSystem.BuildSnapshot(new List<CraftAssemblyPart> { part }, inventory, solar, new Dictionary<string, GeneratorEntry>(),
            new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
        var bodies = new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } };
        var world = new World.World(bodies, new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });
        // Plan 1448: the drawn face of an unturned fixed panel (plan 1438 routes facing through PartAxisToBody), not body +Z.
        var sunOnFace = CraftAssembly.PartAxisToBody(Quat.Identity, ElectricalSystem.DefaultPanelFacingLocal).Normalized;
        double Made(DeployPhase phase)
        {
            var states = new Dictionary<string, DeployState> { ["panel_1"] = new DeployState(phase, phase == DeployPhase.Extended ? 1.0 : 0.0) };
            return ElectricalSystem.StepPool(snapshot, inventory, sunOnFace, new PanelTrackingState(), 1.0, world, Vec3.Zero, 0, states,
                shadowFactorOverride: 1.0, distanceScaleOverride: 1.0).TotalGeneration;
        }
        var extended = Made(DeployPhase.Extended);
        var retracted = Made(DeployPhase.Retracted);
        _out.WriteLine($"{def.Name}: config rate {entry.GenerationRate} EC/s, made in 1 s extended {extended:F3}, retracted {retracted:F3}");
        Assert.Equal(entry.GenerationRate, extended, 6);
        Assert.Equal(0.0, retracted, 9);
    }

    /// <summary>Plan 1397: a curved panel gives the mean of the clamped sun cosines over the forwards of its model's panel transforms: less seen edge-on than face-on, never more than its config rate.</summary>
    [InstallFact]
    public void A_curved_panel_averages_the_sun_cosine_over_its_model_transforms()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        foreach (var name in CurvedParts)
        {
            var def = catalogue.ByName[name];
            Assert.True(SolarPanelData.TryRead(def, out var plain));
            var fan = CurvedSolarPanelFan.Resolve(def, root);
            Assert.NotNull(fan);
            var entry = plain with { PanelForwards = fan };
            var part = new CraftAssemblyPart("panel_1", def.Name, new Pose(Vec3.Zero, Quat.Identity), MassKg: 178.0);
            var inventory = new ResourceInventory(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 1000) });
            var snapshot = ElectricalSystem.BuildSnapshot(new List<CraftAssemblyPart> { part }, inventory, new Dictionary<string, SolarPanelEntry> { [def.Name] = entry },
                new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
            var bodies = new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } };
            var world = new World.World(bodies, new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });
            double Made(Vec3 sun) => ElectricalSystem.StepPool(snapshot, inventory, sun, new PanelTrackingState(), 1.0, world, Vec3.Zero, 0,
                new Dictionary<string, DeployState> { ["panel_1"] = new DeployState(DeployPhase.Extended, 1.0) }, shadowFactorOverride: 1.0, distanceScaleOverride: 1.0).TotalGeneration;
            var dirs = new[] { Vec3.UnitX, new Vec3(-1, 0, 0), Vec3.UnitY, new Vec3(0, -1, 0), Vec3.UnitZ, new Vec3(0, 0, -1) };
            var made = dirs.Select(Made).ToArray();
            _out.WriteLine($"{name}: {fan!.Count} transforms, rate {entry.GenerationRate}, fan forwards {string.Join(" ", fan.Select(f => $"({f.X:F2},{f.Y:F2},{f.Z:F2})"))}; made along +X -X +Y -Y +Z -Z: {string.Join(" ", made.Select(m => m.ToString("F3")))}");
            Assert.All(made, m => Assert.InRange(m, 0.0, entry.GenerationRate + 1e-9));
            // A curved array is never fully lit from every side: the best side gives less than the rate or equals it only for a single transform; the worst gives less than the best.
            Assert.True(made.Max() > made.Min());
            if (fan.Count > 1)
                Assert.True(made.Max() < entry.GenerationRate - 1e-6, "a fan of several transforms never faces the sun with all of them");
        }
    }

    private static AttachmentNode Node(PartDefinition part, string key)
    {
        foreach (var n in part.GetAttachmentNodes())
            if (n.Key == key)
                return n;
        throw new InvalidOperationException($"{part.Name} has no {key}");
    }

    /// <summary>A pod with a 2.5 m capacitor under it, on the pad: recharge is off at the start, Discharge pours the charge into the pool one to one, Enable recharge takes the configured rate from the pool.</summary>
    [InstallFact]
    public void A_capacitor_discharges_and_recharges_at_the_rates_of_its_config()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var pod = catalogue.ByName["mk1pod_v2"];
        var cap = catalogue.ByName["capacitor-25"];
        var draft = new EditorAssemblyDraft();
        var parent = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        draft.Attach(parent, Node(pod, "node_stack_bottom"), cap.Name, Node(cap, "node_stack_top"), cap.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1395-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "capacitor-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "capacitor-test").ToConfigString());

        var session = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = true,
        }).Session;
        const double dt = 1.0 / 60.0;
        for (var i = 0; i < 30; i++)
            session.Step(dt);
        var id = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName == cap.Name).PartInstanceId;
        double Stored() => session.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "StoredCharge").Sum(t => t.Amount);
        double Ec() => session.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "ElectricCharge").Sum(t => t.Amount);
        var full = Stored();
        _out.WriteLine($"capacitor starts with {full} StoredCharge, pool {Ec():F1} EC, statuses: {string.Join("; ", session.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id).SelectMany(s => s.Fields).Select(f => f.Label + " " + f.Value))}");
        Assert.Equal(32000.0, full, 3);

        // Recharge is off: nothing happens by itself.
        for (var i = 0; i < 30; i++)
            session.Step(dt);
        Assert.Equal(full, Stored(), 3);

        // Plan 1397: the part window shows the capacitor's fields and actions, and the action runs by its part-window id; it is also an assignable catalogue action.
        var window = PartWindowModel.Build(session, session.GetPartInfo(DemoFreePlaySession.PrimaryVesselIndex, id)!.Value);
        _out.WriteLine("window info: " + string.Join(" | ", window.Info.Select(r => r.Text)) + "; actions: " + string.Join(" | ", window.Actions.Select(a => a.Label)));
        Assert.Contains(window.Info, r => r.Text.StartsWith("Stored charge: 32000", StringComparison.Ordinal));
        Assert.Contains(window.Actions, a => a.Id == "Module:DischargeCapacitor:Discharge" && a.Enabled);
        var catalogued = ActionCatalogue.For(cap).Where(a => a.Kind == PartActionKind.ModuleBehaviour).Select(a => a.Key.Action).ToList();
        Assert.Equal(new[] { "Discharge", "EnableCharging", "DisableCharging", "ToggleCharging", "DischargeRateUp", "DischargeRateDown" }, catalogued); // plan 1445: the slider's two actions

        // Discharge for one second: 3200 per second of StoredCharge leave the store.
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, id, "Module:DischargeCapacitor:Discharge"));
        var start = Stored();
        for (var i = 0; i < 60; i++)
            session.Step(dt);
        var lost = start - Stored();
        _out.WriteLine($"discharge over 1 s: StoredCharge -{lost:F1} (config DischargeRate 3200)");
        Assert.InRange(lost, 3200 * 0.97, 3200 * 1.03);

        // The discharge runs until the store is empty (the mod has no stop): 32000 / 3200 = 10 s in all, then the switch clears.
        for (var i = 0; i < 600; i++)
            session.Step(dt);
        _out.WriteLine($"after the discharge ran dry: stored {Stored():F2}, pool {Ec():F1} EC");
        Assert.InRange(Stored(), 0.0, 1.0);

        // Recharge: 32 EC/s from the pool into the store at ratio 1.
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "DischargeCapacitor", "EnableCharging"));
        var ecBefore = Ec();
        var storedBefore = Stored();
        for (var i = 0; i < 60; i++)
            session.Step(dt);
        var gained = Stored() - storedBefore;
        _out.WriteLine($"recharge over 1 s: StoredCharge +{gained:F2} (config ChargeRate 32, ratio 1), pool {ecBefore:F1} -> {Ec():F1} EC");
        Assert.InRange(gained, 32 * 0.9, 32 * 1.05);
    }
}
