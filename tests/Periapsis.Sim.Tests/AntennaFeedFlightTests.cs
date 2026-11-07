// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Mod.NearFuture;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1445: the antenna feed family and the discharge capacitor's slider on the Near Future modded copy (<c>KspCorpus.RealInstallRoot</c> with Near Future Exploration and Electrical; returns early without them):
/// the counts of modules that now have a behaviour, a feed and a reflector placed face to face giving the expected link range, and the capacitor's slider through the part window.
/// </summary>
[Trait("Tier", "Install")]
public class AntennaFeedFlightTests
{
    private const string FeederName = "nfex-antenna-feeder-relay-1", ReflectorName = "nfex-antenna-reflector-large-1", FeedModule = "ModuleAntennaFeed";
    private readonly ITestOutputHelper _out;

    public AntennaFeedFlightTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "NearFutureExploration")) && Directory.Exists(Path.Combine(real, "GameData", "NearFutureElectrical")) ? real : null;
    }

    private static PartCatalogue Load(string root) => PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;

    private static AttachmentNode Node(PartDefinition part, string key)
    {
        foreach (var n in part.GetAttachmentNodes())
            if (n.Key == key)
                return n;
        return part.GetAttachmentNodes().First();
    }

    private static DemoFreePlaySession Session(string root, string craft, bool onPad = true) => FlightSessionBootstrap.Create(new FlightSessionRequest
    {
        InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = onPad,
    }).Session;

    private static string IdOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.Where(p => p.PartName == partName).Select(p => p.PartInstanceId).FirstOrDefault()
        ?? throw new InvalidOperationException($"{partName} is not on the vessel; parts: {string.Join(", ", s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.Select(p => p.PartName))}; vessels {s.World.Vessels.Count}");

    private static string Row(DemoFreePlaySession s, string id, string module, string field) =>
        s.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id).Where(m => m.Module == module).SelectMany(m => m.Fields).FirstOrDefault(f => f.Name == field).Value ?? "";

    private static readonly string[] FeedFamily = { "ModuleAntennaFeed", "ModuleDataTransmitterFeedeable", "ModuleDeployableReflector" };

    [InstallFact]
    public void The_feed_family_modules_have_a_behaviour_and_the_parts_leave_the_unsupported_report()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var counts = FeedFamily.ToDictionary(n => n, n => catalogue.Parts.Sum(p => p.SourceNode.Nodes.Count(m => m.Name == "MODULE" && m.GetValues("name").FirstOrDefault()?.Trim() == n)));
        var instances = counts.Values.Sum();
        var feedParts = catalogue.Parts.Count(p => p.SourceNode.Nodes.Any(m => m.Name == "MODULE" && m.GetValues("name").FirstOrDefault()?.Trim() == FeedModule));
        var familyParts = catalogue.Parts.Where(p => ModuleSupport.ModuleNamesOf(p).Any(n => FeedFamily.Contains(n))).ToList();
        var regained = familyParts.Count(p => catalogue.Modules.UnsupportedOf(p).Count == 0);
        var unsupportedNow = catalogue.Modules.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        foreach (var (name, n) in counts)
            _out.WriteLine($"{name}: {n} instances, behaviour {ModuleBehaviourRegistry.TryGet(name, out _)}");
        _out.WriteLine($"feed family module instances with a behaviour: {instances} of {instances} (before: 0 of {instances}); feed parts {feedParts}; parts of the family {familyParts.Count}, left only by the family: {regained}; parts with an unsupported module: {unsupportedNow} now, {unsupportedNow + regained} before");
        Assert.All(FeedFamily, n => Assert.True(ModuleBehaviourRegistry.TryGet(n, out _), n));
        Assert.DoesNotContain(catalogue.Modules.Unsupported, u => FeedFamily.Contains(u.Name));
        Assert.Equal(23, feedParts);
    }

    private static string FeedCraft(string root, PartCatalogue catalogue, out double expectedBonus, out string reflectorTitle, double feedScaleCheck = 1.0)
    {
        var pod = catalogue.ByName["mk1pod_v2"];
        var feeder = catalogue.ByName[FeederName];
        var reflector = catalogue.ByName[ReflectorName];
        var feedModel = AntennaFeedGeometry.Resolve(feeder, root)!.Feed!.Value;
        var dish = AntennaFeedGeometry.Resolve(reflector, root)!.Dish!;
        // (in orbit: on the pad an extended dish below the pod is torn off by the ground) The reflector hangs 2 m below the pod; the feeder sits 10 m from the dish with its beam through the first dish triangle.
        var reflectorPose = new Pose(new Vec3(0, -2, 0), Quat.Identity);
        var t = dish.Triangles;
        var centre = (t[0] + t[1] + t[2]) / 3.0 + reflectorPose.Position;
        var feederPosition = centre - feedModel.Direction * 10.0 - feedModel.Position;
        expectedBonus = dish.AddedRange * feedModel.Scale * feedScaleCheck;
        reflectorTitle = reflector.Title ?? reflector.Name;
        var draft = new EditorAssemblyDraft();
        var root0 = draft.InsertRoot(pod.Name, Pose.Identity, massTonnes: pod.MassTonnes);
        draft.AttachAt(root0, Node(pod, "node_stack_bottom"), reflector.Name, Node(reflector, "node_stack_top"), reflectorPose, reflector.MassTonnes);
        draft.AttachAt(root0, Node(pod, "node_stack_top"), feeder.Name, Node(feeder, "node_stack_bottom"), new Pose(feederPosition, Quat.Identity), feeder.MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1445-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "feed-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "feed-test").ToConfigString());
        return craft;
    }

    [InstallFact]
    public void A_feed_facing_an_extended_reflector_gets_the_reflectors_added_range_in_the_link()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var craft = FeedCraft(root, catalogue, out var expectedBonus, out var title);
        var session = Session(root, craft, onPad: false);
        const double dt = 1.0 / 20.0;
        for (var i = 0; i < 20; i++)
            session.Step(dt);
        var feederId = IdOf(session, FeederName);
        var reflectorId = IdOf(session, ReflectorName);
        double Relay() => session.AntennaSummaryOf(DemoFreePlaySession.PrimaryVesselIndex).Relay.CombinedMetres;

        // Folded: the reflector adds nothing, the feeder has its own 5 km.
        Assert.Equal(5000.0, Relay(), 3);
        Assert.Equal("100 %", Row(session, feederId, FeedModule, "Effectiveness"));
        Assert.Equal("", Row(session, feederId, FeedModule, "ReflectorName"));

        // Extended: 5 km + AddedRange x FeedScale (the config's 9 000 000 000 m, scale 1).
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, reflectorId, DemoFreePlaySession.ActionDeployAntenna));
        for (var i = 0; i < 20 * 90 && session.DeployStateOf(session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex], reflectorId).Phase != DeployPhase.Extended; i++)
            session.Step(dt);
        Assert.Equal(DeployPhase.Extended, session.DeployStateOf(session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex], reflectorId).Phase);
        var linked = Relay();
        _out.WriteLine($"expected bonus {expectedBonus:E3}; relay power folded 5000, extended {linked:E6}; rows: {Row(session, feederId, FeedModule, "ReflectorBuff")} / {Row(session, feederId, FeedModule, "ReflectorName")}");
        Assert.Equal(5000.0 + expectedBonus, linked, 3);
        Assert.Equal(9e9 + 5000.0, linked, 3);
        Assert.Equal(title, Row(session, feederId, FeedModule, "ReflectorName"));
        Assert.StartsWith("9000000000", Row(session, feederId, FeedModule, "ReflectorBuff"), StringComparison.Ordinal);

        // Retracted again: back to the feeder's own range.
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, reflectorId, DemoFreePlaySession.ActionRetractAntenna));
        for (var i = 0; i < 20 * 90 && session.DeployStateOf(session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex], reflectorId).Phase != DeployPhase.Retracted; i++)
            session.Step(dt);
        Assert.Equal(5000.0, Relay(), 3);
    }

    [InstallFact]
    public void The_capacitor_discharge_slider_lowers_the_rate_through_the_part_window_actions()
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
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1445-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "slider-test.craft");
        File.WriteAllText(craft, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "slider-test").ToConfigString());
        var session = Session(root, craft);
        const double dt = 1.0 / 60.0;
        for (var i = 0; i < 30; i++)
            session.Step(dt);
        var id = IdOf(session, cap.Name);
        double Stored() => session.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "StoredCharge").Sum(t => t.Amount);
        for (var k = 0; k < 5; k++)
            Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, id, "Module:DischargeCapacitor:DischargeRateDown"));
        _out.WriteLine("rate row after five lowers: " + Row(session, id, "DischargeCapacitor", "DischargeRate"));
        Assert.StartsWith("1600/s", Row(session, id, "DischargeCapacitor", "DischargeRate"), StringComparison.Ordinal); // the minimum: half of 3200
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, id, "Module:DischargeCapacitor:Discharge"));
        var start = Stored();
        for (var i = 0; i < 60; i++)
            session.Step(dt);
        var lost = start - Stored();
        _out.WriteLine($"discharge over 1 s at the lowered slider: -{lost:F1} (slider 1600)");
        Assert.InRange(lost, 1600 * 0.97, 1600 * 1.03);
    }
}
