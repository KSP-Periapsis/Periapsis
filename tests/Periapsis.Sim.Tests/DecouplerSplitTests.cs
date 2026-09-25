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
}
