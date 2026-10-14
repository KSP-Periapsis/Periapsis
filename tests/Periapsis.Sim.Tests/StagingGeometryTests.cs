// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Phase A regression tests for plan 045: split must preserve assembly-frame poses exactly
/// and re-anchor both vessels so world positions are unchanged.
/// </summary>
public class StagingGeometryTests
{
    private static SimWorld MakeWorld()
    {
        var body = new BodyRecord(2, 1e14, 3.5316e12, null, 600_000);
        var positions = new Dictionary<int, Vec3> { [2] = Vec3.Zero };
        return new SimWorld(new[] { body }, positions);
    }

    private static RailsVessel MakeRails(int bodyId = 2, double altitude = 700_000)
    {
        var elements = new OrbitalElements(altitude, 0, 0, 0, 0, 0, 0, bodyId);
        return new RailsVessel(bodyId, elements, 0, "TestVessel");
    }

    /// <summary>Mass-weighted CoM in assembly frame (mirrors CraftAssembly.ComputeCom, which is internal).</summary>
    private static Vec3 ComputeCom(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (parts.Count == 0) return Vec3.Zero;
        double massSum = 0;
        var weighted = Vec3.Zero;
        foreach (var p in parts)
        {
            if (p.MassKg is double m && m > 0)
            {
                massSum += m;
                weighted += p.LocalPose.Position * m;
            }
        }
        if (massSum > 0) return weighted / massSum;
        var sum = Vec3.Zero;
        foreach (var p in parts) sum += p.LocalPose.Position;
        return sum / parts.Count;
    }

    /// <summary>
    /// After TailSplit, every part's assembly LocalPose must be byte-identical to the original.
    /// Currently fails: RebaseParts converts to body frame and re-pivots on part 0.
    /// </summary>
    [Fact]
    public void TailSplit_preserves_assembly_poses_exactly()
    {
        var world = MakeWorld();
        var originalParts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5),
        };
        world.AddVessel(MakeRails(),
            partNames: new[] { "mk1pod", "fuelTank", "engine" },
            assemblyParts: originalParts);

        world.TailSplit(0, tailCount: 1);

        // Primary: parts 0 and 1 must keep their original assembly poses
        var primary = world.Vessels[0];
        Assert.NotNull(primary.AssemblyParts);
        Assert.Equal(2, primary.AssemblyParts!.Count);
        Assert.Equal(originalParts[0].LocalPose, primary.AssemblyParts[0].LocalPose);
        Assert.Equal(originalParts[1].LocalPose, primary.AssemblyParts[1].LocalPose);

        // Debris: part 2 must keep its original assembly pose
        var debris = world.Vessels[1];
        Assert.NotNull(debris.AssemblyParts);
        Assert.Single(debris.AssemblyParts!);
        Assert.Equal(originalParts[2].LocalPose, debris.AssemblyParts[0].LocalPose);
    }

    /// <summary>
    /// After TailSplit with a non-identity attitude, each part's world position must be
    /// unchanged within 1 mm. Currently fails: no re-anchoring to new CoM.
    /// </summary>
    [Fact]
    public void TailSplit_world_positions_unchanged_with_attitude()
    {
        var world = MakeWorld();
        var originalParts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5),
        };

        // Non-identity attitude: 37° pitch + 20° roll
        var attitude = Quat.FromAxisAngle(Vec3.UnitX, 20.0 * System.Math.PI / 180.0)
            * Quat.FromAxisAngle(Vec3.UnitZ, 37.0 * System.Math.PI / 180.0);

        world.AddVessel(MakeRails(),
            partNames: new[] { "mk1pod", "fuelTank", "engine" },
            assemblyParts: originalParts,
            attitude: attitude);

        // Compute world positions before split
        var parentCom = ComputeCom(originalParts);
        var vesselPos = SimPresentationAdapter.VesselInertialPosition(world, world.Vessels[0].Vessel);

        var worldPosBefore = new Dictionary<string, Vec3>();
        foreach (var p in originalParts)
        {
            var offsetAssembly = p.LocalPose.Position - parentCom;
            var offsetBody = CraftAssembly.AssemblyToBodyPosition(offsetAssembly);
            var offsetInertial = attitude.Rotate(offsetBody);
            worldPosBefore[p.PartInstanceId] = vesselPos + offsetInertial;
        }

        world.TailSplit(0, tailCount: 1, separationDistance: 0);

        // Check primary parts (pod, tank)
        Assert.Equal(2, world.Vessels.Count);
        var primaryVesselPos = SimPresentationAdapter.VesselInertialPosition(world, world.Vessels[0].Vessel);
        var primaryCom = ComputeCom(world.Vessels[0].AssemblyParts!);
        foreach (var p in world.Vessels[0].AssemblyParts!)
        {
            var offsetAssembly = p.LocalPose.Position - primaryCom;
            var offsetBody = CraftAssembly.AssemblyToBodyPosition(offsetAssembly);
            var offsetInertial = world.Vessels[0].Attitude?.Rotate(offsetBody) ?? offsetBody;
            var worldPosAfter = primaryVesselPos + offsetInertial;

            var expected = worldPosBefore[p.PartInstanceId];
            Assert.True((worldPosAfter - expected).Magnitude < 1e-3,
                $"Part {p.PartInstanceId} moved by {(worldPosAfter - expected).Magnitude} m (expected < 1mm)");
        }
    }

    /// <summary>
    /// A craft whose first part has a non-identity rotation must keep its geometry after split.
    /// Currently fails: RebaseParts pre-multiplies by inverse of part 0's full pose including rotation.
    /// </summary>
    [Fact]
    public void TailSplit_preserves_geometry_when_first_part_rotated()
    {
        var world = MakeWorld();
        var rotatedFirst = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 4.0);
        var originalParts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), rotatedFirst), 1.0),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5),
        };
        world.AddVessel(MakeRails(),
            partNames: new[] { "mk1pod", "fuelTank", "engine" },
            assemblyParts: originalParts);

        world.TailSplit(0, tailCount: 1);

        // Primary parts must keep their exact original poses (including the rotated first part)
        var primary = world.Vessels[0];
        Assert.Equal(originalParts[0].LocalPose, primary.AssemblyParts![0].LocalPose);
        Assert.Equal(originalParts[1].LocalPose, primary.AssemblyParts[1].LocalPose);
    }

    /// <summary>
    /// SplitVessel (undock path) must also preserve assembly poses exactly.
    /// </summary>
    [Fact]
    public void SplitVessel_preserves_assembly_poses_exactly()
    {
        var world = MakeWorld();
        var originalParts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("eng_3", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5),
            new CraftAssemblyPart("dec_4", "decoupler", new Pose(new Vec3(0, -1, 0), Quat.Identity), 0.5),
        };
        world.AddVessel(MakeRails(),
            partNames: new[] { "mk1pod", "fuelTank", "engine", "decoupler" },
            assemblyParts: originalParts);

        world.Undock(0, fractionMass: 0.3, separationDistance: 0);

        // Both sides must keep their original assembly poses
        foreach (var vessel in world.Vessels)
        {
            if (vessel.AssemblyParts is null) continue;
            foreach (var part in vessel.AssemblyParts)
            {
                var original = originalParts.First(p => p.PartInstanceId == part.PartInstanceId);
                Assert.Equal(original.LocalPose, part.LocalPose);
            }
        }
    }
}
