// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Phase B tests for plan 045: decoupler-based tree cutting.
/// </summary>
public class DecouplerSplitTests
{
    private static SimWorld MakeWorld()
    {
        var body = new BodyRecord(2, 1e14, 3.5316e12, null, 600_000);
        var positions = new Dictionary<int, Vec3> { [2] = Vec3.Zero };
        return new SimWorld(new[] { body }, positions);
    }

    private static RailsVessel MakeRails(int bodyId = 2)
    {
        var elements = new OrbitalElements(700_000, 0, 0, 0, 0, 0, 0, bodyId);
        return new RailsVessel(bodyId, elements, 0, "TestVessel");
    }

    /// <summary>
    /// Linear stack: pod → tank → decoupler → lowerTank → engine.
    /// Cutting at the decoupler produces primary {pod, tank} and debris {decoupler, lowerTank, engine}.
    /// </summary>
    [Fact]
    public void DecouplerSplit_linear_stack_cuts_at_decoupler()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 8, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 6, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("dec_3", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "tank_2"),
            new CraftAssemblyPart("tank2_4", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_3"),
            new CraftAssemblyPart("eng_5", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank2_4"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_3" });

        Assert.Equal(1, debrisCount);
        Assert.Equal(2, world.Vessels.Count);

        // Primary: pod + tank (root side)
        var primary = world.Vessels[0];
        Assert.Equal(2, primary.AssemblyParts!.Count);
        Assert.Contains(primary.AssemblyParts, p => p.PartInstanceId == "pod_1");
        Assert.Contains(primary.AssemblyParts, p => p.PartInstanceId == "tank_2");

        // Debris: decoupler + lowerTank + engine (child side, decoupler travels with debris)
        var debris = world.Vessels[1];
        Assert.Equal(3, debris.AssemblyParts!.Count);
        Assert.Contains(debris.AssemblyParts, p => p.PartInstanceId == "dec_3");
        Assert.Contains(debris.AssemblyParts, p => p.PartInstanceId == "tank2_4");
        Assert.Contains(debris.AssemblyParts, p => p.PartInstanceId == "eng_5");
    }

    /// <summary>
    /// No decoupler → no split.
    /// </summary>
    [Fact]
    public void DecouplerSplit_no_decoupler_no_split()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 2, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 0, 0), Quat.Identity), 2.0, ParentInstanceId: "pod_1"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        // Empty decoupler set → no split
        var debrisCount = world.DecouplerSplit(0, new HashSet<string>());
        Assert.Equal(0, debrisCount);
        Assert.Single(world.Vessels);
    }

    /// <summary>
    /// Assembly poses are preserved exactly after the split (not rebased).
    /// </summary>
    [Fact]
    public void DecouplerSplit_preserves_assembly_poses()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 6, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 4, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_2"),
            new CraftAssemblyPart("eng_4", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "tank_3"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" });

        // Every part keeps its original assembly pose
        foreach (var vessel in world.Vessels)
        {
            foreach (var part in vessel.AssemblyParts!)
            {
                var original = parts.First(p => p.PartInstanceId == part.PartInstanceId);
                Assert.Equal(original.LocalPose, part.LocalPose);
            }
        }
    }

    /// <summary>
    /// Two decouplers in one stage → two debris vessels.
    /// </summary>
    [Fact]
    public void DecouplerSplit_two_decouplers_two_debris()
    {
        var world = MakeWorld();
        // Core with two radial boosters, each attached via a decoupler
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_l", "Decoupler_1", new Pose(new Vec3(-2, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "core_1"),
            new CraftAssemblyPart("dec_r", "Decoupler_1", new Pose(new Vec3(2, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "core_1"),
            new CraftAssemblyPart("booster_l", "fuelTank", new Pose(new Vec3(-2, 0, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_l"),
            new CraftAssemblyPart("booster_r", "fuelTank", new Pose(new Vec3(2, 0, 0), Quat.Identity), 2.0, ParentInstanceId: "dec_r"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        var debrisCount = world.DecouplerSplit(0, new HashSet<string> { "dec_l", "dec_r" });

        Assert.Equal(2, debrisCount);
        Assert.Equal(3, world.Vessels.Count);

        // Primary: just the core
        Assert.Single(world.Vessels[0].AssemblyParts!);
        Assert.Equal("core_1", world.Vessels[0].AssemblyParts![0].PartInstanceId);

        // Two debris vessels, each with a decoupler + booster
        var debris1 = world.Vessels[1].AssemblyParts!;
        var debris2 = world.Vessels[2].AssemblyParts!;
        Assert.Equal(2, debris1.Count);
        Assert.Equal(2, debris2.Count);
    }

    /// <summary>
    /// Save round-trip preserves parent instance ids.
    /// </summary>
    [Fact]
    public void DecouplerSplit_save_roundtrip_preserves_parent_ids()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0, ParentInstanceId: null),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(),
            partNames: parts.Select(p => p.PartName).ToList(),
            assemblyParts: parts);

        // Save and reload
        var saveText = world.ToFlightSaveText();
        Assert.Contains("parentInstanceId", saveText);

        // Parse the save back
        var loaded = SimWorld.FromFlightSave(saveText,
            new[] { new BodyRecord(2, 1e14, 3.5316e12, null, 600_000) },
            new Dictionary<int, Vec3> { [2] = Vec3.Zero });

        var loadedParts = loaded.Vessels[0].AssemblyParts!;
        Assert.Null(loadedParts[0].ParentInstanceId);
        Assert.Equal("pod_1", loadedParts[1].ParentInstanceId);
        Assert.Equal("dec_2", loadedParts[2].ParentInstanceId);
    }

    /// <summary>
    /// Plan 048: attachment links drive drag occlusion, so a resumed flight must keep them.
    /// </summary>
    [Fact]
    public void Save_roundtrip_preserves_attach_links()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("tank_1", "tank", new Pose(Vec3.Zero, Quat.Identity), 1.0,
                AttachLinks: new[] { new CraftAttachLink("node_stack_bottom", "eng_2", false) }),
            new CraftAssemblyPart("eng_2", "engine", new Pose(new Vec3(0, -2, 0), Quat.Identity), 1.0,
                ParentInstanceId: "tank_1",
                AttachLinks: new[] { new CraftAttachLink("node_stack_top", "tank_1", false) }),
            new CraftAssemblyPart("fin_3", "fin", new Pose(new Vec3(1, 0, 0), Quat.Identity), 0.1,
                ParentInstanceId: "tank_1",
                AttachLinks: new[] { new CraftAttachLink("node_attach", "tank_1", true) }),
        };
        world.AddVessel(MakeRails(), partNames: parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var loaded = SimWorld.FromFlightSave(world.ToFlightSaveText(),
            new[] { new BodyRecord(2, 1e14, 3.5316e12, null, 600_000) },
            new Dictionary<int, Vec3> { [2] = Vec3.Zero });

        var loadedParts = loaded.Vessels[0].AssemblyParts!;
        for (var i = 0; i < parts.Length; i++)
            Assert.Equal(parts[i].AttachLinks!, loadedParts[i].AttachLinks!);
    }

    /// <summary>
    /// Regression: surface-attached parts name their parent in <c>srfN</c>, not <c>attN</c>. Only
    /// attN was read, so a radial decoupler (and the booster on it) had no parent, there was no
    /// edge to cut, and staging it separated nothing. Parsed from .craft text, not hand-set ids,
    /// because the hand-set radial test above could never catch this.
    /// </summary>
    [Fact]
    public void Surface_attached_parts_take_their_parent_from_srfN()
    {
        const string craft = """
            ship = t
            PART
            {
                part = core_1
                pos = 0,0,0
                rot = 0,0,0,1
            }
            PART
            {
                part = radialDecoupler_2
                pos = 0.6,0,0
                rot = 0,0,0,1
                srfN = srfAttach,core_1
            }
            PART
            {
                part = booster_3
                pos = 1.3,0,0
                rot = 0,0,0,1
                srfN = srfAttach,radialDecoupler_2
            }
            """;
        var parts = CraftAssembly.Build(CraftDocument.Parse(craft)).Parts;

        Assert.Null(parts[0].ParentInstanceId);
        Assert.Equal("core_1", parts[1].ParentInstanceId);
        Assert.Equal("radialDecoupler_2", parts[2].ParentInstanceId);
    }

    /// <summary>
    /// Ejection impulse: the booster is pushed away from the core (outward, +X here) and the
    /// core gets the opposite push, so total momentum is unchanged.
    /// </summary>
    [Fact]
    public void Ejection_impulse_pushes_the_pieces_apart_and_conserves_momentum()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "core", new Pose(Vec3.Zero, Quat.Identity), 3.0),
            new CraftAssemblyPart("dec_2", "radialDecoupler", new Pose(new Vec3(0.6, 0, 0), Quat.Identity), 0.5, ParentInstanceId: "core_1"),
            new CraftAssemblyPart("boost_3", "booster", new Pose(new Vec3(1.3, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_2"),
        };
        var inventory = new Periapsis.Sim.Resources.ResourceInventory(5000); // 5 t, split 3 : 2 by part mass
        world.AddVessel(MakeRails(), inventory, parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        var v0 = world.Vessels[0].Vessel.RelativeState(1e14).Velocity;

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" },
            ejectionImpulseByDecouplerId: new Dictionary<string, double> { ["dec_2"] = 1000 });

        var vCore = world.Vessels[0].Vessel.RelativeState(1e14).Velocity - v0;
        var vBoost = world.Vessels[1].Vessel.RelativeState(1e14).Velocity - v0;
        // 1000 N·s on 2000 kg booster = 0.5 m/s; on 3000 kg core = 1/3 m/s the other way.
        Assert.True(System.Math.Abs(vBoost.Magnitude - 0.5) < 1e-6, $"booster dv {vBoost.Magnitude}");
        Assert.True(System.Math.Abs(vCore.Magnitude - 1.0 / 3.0) < 1e-6, $"core dv {vCore.Magnitude}");
        var momentum = vCore * 3000 + vBoost * 2000;
        Assert.True(momentum.Magnitude < 1e-6, $"net momentum {momentum.Magnitude}");
        Assert.True(Vec3.Dot(vBoost, vCore) < 0, "pieces must move apart");
    }

    /// <summary>
    /// Stack decouplers get the same ejection treatment: the lower stage is pushed straight
    /// aft along the stack (assembly -Y, which is vessel-body -Z), not sideways.
    /// </summary>
    [Fact]
    public void Ejection_impulse_on_a_stack_decoupler_pushes_along_the_stack_axis()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("dec_2", "Decoupler_1", new Pose(new Vec3(0, 2, 0), Quat.Identity), 0.5, ParentInstanceId: "pod_1"),
            new CraftAssemblyPart("tank_3", "tank", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(), new Periapsis.Sim.Resources.ResourceInventory(4000),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        var v0 = world.Vessels[0].Vessel.RelativeState(1e14).Velocity;

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" },
            ejectionImpulseByDecouplerId: new Dictionary<string, double> { ["dec_2"] = 100 * 9.80665 });

        var dvStage = world.Vessels[1].Vessel.RelativeState(1e14).Velocity - v0;
        // Identity attitude: the stack axis in inertial space is body Z; the lower stage goes -Z.
        Assert.True(dvStage.Z < 0, $"lower stage dv {dvStage}");
        Assert.True(System.Math.Abs(dvStage.X) < 1e-6 && System.Math.Abs(dvStage.Y) < 1e-6,
            $"push must be along the stack only, got {dvStage}");
        // (1e-6: orbital-element round trip at ~7.5 km/s leaves ~1e-8 m/s noise.)
        // 980.665 N·s on 2000 kg (half of 4 t by part mass) = 0.49 m/s.
        Assert.True(System.Math.Abs(dvStage.Magnitude - 980.665 / 2000) < 1e-6, $"|dv| {dvStage.Magnitude}");
    }

    // Plan 080: split pieces are placed where the parts were drawn. The vessel root on screen is the body
    // frame with X negated (docs/23 �1.2), so a piece at assembly +x lands at inertial body -x.
    [Fact]
    public void DecouplerSplit_places_the_piece_on_the_drawn_side_x_mirrored()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "core", new Pose(Vec3.Zero, Quat.Identity), 3.0),
            new CraftAssemblyPart("dec_2", "radialDecoupler", new Pose(new Vec3(0.6, 0, 0), Quat.Identity), 0.5, ParentInstanceId: "core_1"),
            new CraftAssemblyPart("boost_3", "booster", new Pose(new Vec3(1.3, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(), new Periapsis.Sim.Resources.ResourceInventory(5000),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" });

        var delta = world.Vessels[1].Vessel.RelativeState(1e14).Position
                  - world.Vessels[0].Vessel.RelativeState(1e14).Position;
        // Debris CoM (decoupler + booster, mass-weighted) sits 1.125 m from the core at assembly +x.
        Assert.True(System.Math.Abs(delta.X + 1.125) < 1e-3, $"expected x = -1.125, got {delta}");
        Assert.True(System.Math.Abs(delta.Y) < 1e-3 && System.Math.Abs(delta.Z) < 1e-3, $"only X flips, got {delta}");
    }

    [Fact]
    public void DecouplerSplit_ejection_pushes_along_the_drawn_offset()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "core", new Pose(Vec3.Zero, Quat.Identity), 3.0),
            new CraftAssemblyPart("dec_2", "radialDecoupler", new Pose(new Vec3(0.6, 0, 0), Quat.Identity), 0.5, ParentInstanceId: "core_1"),
            new CraftAssemblyPart("boost_3", "booster", new Pose(new Vec3(1.3, 0, 0), Quat.Identity), 1.5, ParentInstanceId: "dec_2"),
        };
        world.AddVessel(MakeRails(), new Periapsis.Sim.Resources.ResourceInventory(5000),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        var v0 = world.Vessels[0].Vessel.RelativeState(1e14).Velocity;

        world.DecouplerSplit(0, new HashSet<string> { "dec_2" },
            ejectionImpulseByDecouplerId: new Dictionary<string, double> { ["dec_2"] = 1000 });

        var dvBoost = world.Vessels[1].Vessel.RelativeState(1e14).Velocity - v0;
        Assert.True(dvBoost.X < -0.4, $"booster must be pushed to drawn -x (away from the core), got {dvBoost}");
    }

    [Fact]
    public void RemoveParts_places_the_broken_off_piece_on_the_drawn_side()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("root_1", "core", new Pose(Vec3.Zero, Quat.Identity), 3.0),
            new CraftAssemblyPart("mid_2", "strut", new Pose(new Vec3(1, 0, 0), Quat.Identity), 0.5, ParentInstanceId: "root_1"),
            new CraftAssemblyPart("tip_3", "tip", new Pose(new Vec3(2, 0, 0), Quat.Identity), 1.0, ParentInstanceId: "mid_2"),
        };
        world.AddVessel(MakeRails(), new Periapsis.Sim.Resources.ResourceInventory(4500),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);
        var dry = new Dictionary<string, double>(StringComparer.Ordinal) { ["root_1"] = 3000, ["mid_2"] = 500, ["tip_3"] = 1000 };

        var debris = world.RemoveParts(0, new HashSet<string> { "mid_2" }, dry);

        Assert.Equal(1, debris);
        var delta = world.Vessels[1].Vessel.RelativeState(1e14).Position
                  - world.Vessels[0].Vessel.RelativeState(1e14).Position;
        Assert.True(System.Math.Abs(delta.X + 2.0) < 1e-3, $"expected x = -2, got {delta}");
    }

    [Fact]
    public void TailSplit_places_both_halves_on_their_drawn_sides()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("a_1", "core", new Pose(Vec3.Zero, Quat.Identity), 1.0),
            new CraftAssemblyPart("b_2", "tail", new Pose(new Vec3(2, 0, 0), Quat.Identity), 1.0, ParentInstanceId: "a_1"),
        };
        world.AddVessel(MakeRails(), new Periapsis.Sim.Resources.ResourceInventory(2000),
            parts.Select(p => p.PartName).ToList(), assemblyParts: parts);

        var result = world.TailSplit(0, 1, 0.0);

        Assert.True(result.Success);
        var delta = world.Vessels[result.NewVesselIndex].Vessel.RelativeState(1e14).Position
                  - world.Vessels[0].Vessel.RelativeState(1e14).Position;
        Assert.True(System.Math.Abs(delta.X + 2.0) < 1e-3, $"expected x = -2, got {delta}");
    }
}
