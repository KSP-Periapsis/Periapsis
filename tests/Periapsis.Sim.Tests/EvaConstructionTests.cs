// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1460, EVA construction: the part graph (attach and detach as pure rules and on a vessel in a session), the person's gates, placement from inventory and moving a part. Fixture parts are
/// invented (their numbers exercise the rules, not the install).
/// </summary>
public class EvaConstructionTests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    // A pod (root, one free node below), a tank with a node at each end, a small cell (the carried part: one stack node, storable) and a plain part with no nodes.
    private const string Parts = """
        PART { name = test.pod
            title = Test Pod
            mass = 0.8
            rescaleFactor = 1
            CrewCapacity = 1
            node_stack_top = 0,0.5,0,0,1,0,1
            node_stack_bottom = 0,-0.5,0,0,-1,0,1
            attachRules = 1,0,1,1,0 }
        PART { name = test.tank
            title = Test Tank
            mass = 0.5
            rescaleFactor = 1
            node_stack_top = 0,1,0,0,1,0,1
            node_stack_bottom = 0,-1,0,0,-1,0,1
            attachRules = 1,0,1,1,0
            RESOURCE { name = LiquidFuel
                amount = 40
                maxAmount = 40 } }
        PART { name = test.cell
            title = Test Cell
            mass = 0.03
            rescaleFactor = 1
            node_stack_bottom = 0,-0.1,0,0,-1,0,0
            node_stack_top = 0,0.1,0,0,1,0,0
            attachRules = 1,0,1,1,0
            MODULE { name = ModuleCargoPart
                packedVolume = 10 } }
        PART { name = test.heavy
            title = Test Heavy
            mass = 0.4
            rescaleFactor = 1
            node_stack_bottom = 0,-0.1,0,0,-1,0,0
            attachRules = 1,0,1,1,0
            MODULE { name = ModuleCargoPart
                packedVolume = 10 } }
        PART { name = kerbalEVA
            mass = 0.094
            MODULE { name = ModuleInventoryPart
                InventorySlots = 4
                packedVolumeLimit = 100 } }
        """;

    // The pod holds the tank under it; the pod's top node is free.
    private const string Craft = """
        ship = Builder
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            attN = bottom,test.tank_2
        }
        PART
        {
            part = test.tank_2
            pos = 0,-1,0
            rot = 0,0,0,1
            attN = top,test.pod_1
        }
        """;

    private static PartCatalogue Catalogue() => PartCatalogue.FromText(Parts);

    private static IReadOnlyList<CraftAssemblyPart> Built()
    {
        var pod = new CraftAssemblyPart("test.pod_1", "test.pod", Pose.Identity, 800, AttachLinks: new[] { new CraftAttachLink("node_stack_bottom", "test.tank_2", false) });
        var tank = new CraftAssemblyPart("test.tank_2", "test.tank", new Pose(new Vec3(0, -1.5, 0), Quat.Identity), 500, ParentInstanceId: "test.pod_1",
            AttachLinks: new[] { new CraftAttachLink("node_stack_top", "test.pod_1", false) });
        return new[] { pod, tank };
    }

    // ---- the pure rules ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_root_cannot_be_taken_off_and_neither_can_a_part_that_holds_another()
    {
        var parts = Built();
        Assert.Equal("the root part cannot be moved", PartAttach.DetachRefusal(parts, "test.pod_1"));
        // The tank is a leaf here; give it a child and it is refused.
        var withChild = PartAttach.Attach(parts, new CraftAssemblyPart("c", "test.cell", Pose.Identity, 30), "test.tank_2", "node_stack_bottom", "node_stack_top", false)!;
        Assert.Equal("it holds other parts", PartAttach.DetachRefusal(withChild, "test.tank_2"));
        Assert.Null(PartAttach.DetachRefusal(withChild, "c"));
        Assert.Equal("no such part", PartAttach.DetachRefusal(parts, "nothing"));
    }

    [Fact]
    public void Detach_returns_a_new_list_without_the_part_and_without_its_parents_link_and_leaves_the_input_alone()
    {
        var parts = Built();
        var fresh = PartAttach.Detach(parts, "test.tank_2", out var removed)!;
        Assert.NotSame(parts, fresh);
        Assert.Equal(2, parts.Count);
        Assert.Single(fresh);
        Assert.Equal("test.tank_2", removed.PartInstanceId);
        Assert.Null(fresh[0].AttachLinks);
        Assert.Single(parts[0].AttachLinks!);
    }

    [Fact]
    public void Attach_by_a_stack_node_puts_the_nodes_together_and_links_both_parts()
    {
        var parts = Built();
        var cat = Catalogue();
        Assert.True(cat.TryGet("test.pod", out var pod));
        Assert.True(cat.TryGet("test.cell", out var cell));
        Assert.Null(PartAttach.PlanStack(parts, "test.pod_1", pod!, "node_stack_top", cell!, Quat.Identity, out var pose, out var childNode));
        Assert.Equal("node_stack_bottom", childNode);
        // The pod's top node is at y = 0.5; the cell's bottom node is 0.1 below its origin.
        Assert.Equal(0.6, pose.Position.Y, 1e-9);
        var fresh = PartAttach.Attach(parts, new CraftAssemblyPart("cell_1", "test.cell", pose, 30), "test.pod_1", "node_stack_top", childNode, false)!;
        Assert.Equal(3, fresh.Count);
        Assert.Equal("test.pod_1", fresh[2].ParentInstanceId);
        Assert.Contains(fresh[0].AttachLinks!, l => l.NodeKey == "node_stack_top" && l.OtherInstanceId == "cell_1");
        Assert.Contains(fresh[2].AttachLinks!, l => l.OtherInstanceId == "test.pod_1");
        // The node is used now: a second part is refused there.
        Assert.Contains("occupied", PartAttach.PlanStack(fresh, "test.pod_1", pod!, "node_stack_top", cell!, Quat.Identity, out _, out _));
        // Both lists keep working: the old one is what it was.
        Assert.Equal(2, parts.Count);
    }

    [Fact]
    public void A_part_with_no_node_that_mates_is_refused()
    {
        var cat = Catalogue();
        Assert.True(cat.TryGet("test.pod", out var pod));
        Assert.True(cat.TryGet("kerbalEVA", out var eva));
        Assert.NotNull(PartAttach.PlanStack(Built(), "test.pod_1", pod!, "node_stack_top", eva!, Quat.Identity, out _, out _));
        Assert.Equal("no such node", PartAttach.PlanStack(Built(), "test.pod_1", pod!, "node_stack_nowhere", eva!, Quat.Identity, out _, out _));
    }

    [Fact]
    public void An_attached_part_added_to_a_list_in_blocks_keeps_the_order_and_the_ids_unique()
    {
        var parts = Built();
        var one = PartAttach.Attach(parts, new CraftAssemblyPart("x", "test.cell", Pose.Identity, 30), "test.pod_1", "node_stack_top", "node_stack_bottom", false)!;
        Assert.Null(PartAttach.Attach(one, new CraftAssemblyPart("x", "test.cell", Pose.Identity, 30), "test.pod_1", "node_stack_top", "node_stack_bottom", false));
        Assert.Null(PartAttach.Attach(one, new CraftAssemblyPart("y", "test.cell", Pose.Identity, 30), "missing", "node_stack_top", "node_stack_bottom", false));
        Assert.Equal(new[] { "test.pod_1", "test.tank_2", "x" }, one.Select(p => p.PartInstanceId));
    }

    // ---- on a vessel in a session -----------------------------------------------------------------------------------------------

    /// <summary>A career engineer outside beside the built craft (index returned), standing on a plane.</summary>
    internal static (DemoFreePlaySession S, int Craft) Outside(CrewRole role = CrewRole.Engineer)
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = Periapsis.Sim.Craft.CraftResourceBuilder.DensityMap(Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-eva-construction-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "builder.craft");
        File.WriteAllText(craftPath, Craft);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: PartBreakage430Tests.BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.TechParts = catalogue;
        var position = new Vec3(600_000.0 + 1.5, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        s.GameMode = "Career";
        var name = s.PrimaryCrew.Values.Single().Single();
        s.World.Roster.Update(name, m => m with { Role = role });
        Run(s, 3.0);
        Assert.Null(s.GoEva(name));
        Run(s, 1.0);
        var craft = Enumerable.Range(0, s.World.Vessels.Count).First(i => s.World.Vessels[i].Kind == VesselKind.Craft);
        s.TryPrimaryPhys(out var standing, out var body);
        var bodyFixed = BodyFixedFrame.FromInertial(standing.Position, body.RotationAngleAt(standing.UniversalTime));
        var up = bodyFixed.Normalized;
        s.SetEvaGroundProbeOverride(new PlaneGroundProbe(bodyFixed - up * EvaMotion.RadiusMetres, up));
        Run(s, 1.0);
        return (s, craft);
    }

    internal static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static Vec3 Com(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var sum = Vec3.Zero;
        var mass = 0.0;
        foreach (var p in parts)
        {
            sum += p.MassPoint * (p.MassKg ?? 0.0);
            mass += p.MassKg ?? 0.0;
        }
        return sum * (1.0 / mass);
    }

    private static double MassOf(DemoFreePlaySession s, int vessel) => s.World.Vessels[vessel].Inventory!.TotalMassKg;

    [Fact]
    public void A_part_attached_to_a_craft_adds_its_mass_and_tanks_and_taking_it_off_gives_them_back()
    {
        var (s, craft) = Outside();
        var before = MassOf(s, craft);
        var partsBefore = s.World.Vessels[craft].AssemblyParts!;
        Assert.Equal(2, partsBefore.Count);

        Assert.Null(s.AttachPart(craft, "test.tank", "test.pod_1", "node_stack_top", null, out var id));
        var after = s.World.Vessels[craft];
        Assert.Equal(3, after.AssemblyParts!.Count);
        Assert.NotSame(partsBefore, after.AssemblyParts);
        var fuel = after.Inventory!.Tanks.Where(t => t.OwnerPartInstanceId == id).Sum(t => t.ContentsMassKg);
        Assert.True(fuel > 0);
        Assert.Equal(before + 500 + fuel, after.Inventory.TotalMassKg, 1e-6);
        Assert.Contains(after.Inventory!.Tanks, t => t.OwnerPartInstanceId == id);
        Assert.Equal(3, after.PartNames!.Count);

        Assert.Null(s.DetachPart(craft, id, out var removed, out var tanks));
        Assert.Equal("test.tank", removed.PartName);
        Assert.Single(tanks);
        var back = s.World.Vessels[craft];
        Assert.Equal(2, back.AssemblyParts!.Count);
        Assert.Equal(before, back.Inventory!.TotalMassKg, 1e-6);
        Assert.DoesNotContain(back.Inventory.Tanks, t => t.OwnerPartInstanceId == id);
        Assert.Equal(1, s.ConstructionAttachCount);
        Assert.Equal(1, s.ConstructionDetachCount);
    }

    [Fact]
    public void The_root_and_a_part_that_holds_another_stay_when_asked_to_leave_and_nothing_changes()
    {
        var (s, craft) = Outside();
        var parts = s.World.Vessels[craft].AssemblyParts!;
        var mass = MassOf(s, craft);
        Assert.Equal("the root part cannot be moved", s.DetachPart(craft, "test.pod_1", out _, out _));
        // The tank is a leaf in this craft: put a part on it, then the tank holds something.
        Assert.Null(s.AttachPart(craft, "test.cell", "test.tank_2", "node_stack_bottom", null, out var cellId));
        var withCell = s.World.Vessels[craft].AssemblyParts!;
        Assert.Equal("it holds other parts", s.DetachPart(craft, "test.tank_2", out _, out _));
        Assert.Same(withCell, s.World.Vessels[craft].AssemblyParts);
        Assert.NotEqual(mass, MassOf(s, craft));
        Assert.Null(s.DetachPart(craft, cellId, out _, out _));
        Assert.Equal(mass, MassOf(s, craft), 1e-9);
        Assert.Equal(parts.Count, s.World.Vessels[craft].AssemblyParts!.Count);
    }

    [Fact]
    public void A_craft_resting_on_the_ground_does_not_slide_when_a_part_changes_its_centre_of_mass()
    {
        var (s, craft) = Outside();
        // Where the pod is in the world: the craft's reference point (its centre of mass; the held ground point when it is held, else its rails record) plus the pod's offset from that centre, turned by the attitude.
        Vec3 PodInWorld()
        {
            s.TryPrimaryPhys(out _, out var body);
            var entry = s.World.Vessels[craft];
            var com = Com(entry.AssemblyParts!);
            var pod = entry.AssemblyParts![0].LocalPose.Position;
            var origin = entry.LandedBodyFixed is { } held
                ? BodyFixedFrame.ToInertial(held, body.RotationAngleAt(s.UniversalTime))
                : entry.Vessel.RelativeState(body.Mu).Position;
            return origin + (entry.Attitude ?? Quat.Identity).Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(pod - com));
        }
        var before = PodInWorld();
        var comBefore = Com(s.World.Vessels[craft].AssemblyParts!);
        Assert.Null(s.AttachPart(craft, "test.tank", "test.pod_1", "node_stack_top", null, out _));
        var comAfter = Com(s.World.Vessels[craft].AssemblyParts!);
        Assert.True((comAfter - comBefore).Magnitude > 0.1);
        // Millimetres of slack: the rails record is re-elemented (the round trip through orbital elements at a 600 km radius is good to a fraction of a millimetre).
        Assert.True((PodInWorld() - before).Magnitude < 2e-3,$"the pod moved {(PodInWorld() - before).Magnitude} m");
    }
}
