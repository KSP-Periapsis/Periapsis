// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

public class WorldAssemblyPartsTests
{
    const string TestBodies = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private static SimWorld MakeWorld()
    {
        var body = new BodyRecord(2, 1e14, 1e12, null, 600_000);
        var positions = new Dictionary<int, Vec3> { [2] = Vec3.Zero };
        return new SimWorld(new[] { body }, positions);
    }

    private static RailsVessel MakeRails(int bodyId = 2)
    {
        var elements = new Periapsis.Sim.Orbit.OrbitalElements(700_000, 0, 0, 0, 0, 0, 0, bodyId);
        return new RailsVessel(bodyId, elements, 0, "TestVessel");
    }

    [Fact]
    public void AddVessel_with_assembly_parts_carries_them()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "demo.probeCore", new Pose(Vec3.Zero, Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "demo.fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
        };
        world.AddVessel(MakeRails(), partNames: new[] { "demo.probeCore", "demo.fuelTank" }, assemblyParts: parts);

        Assert.Single(world.Vessels);
        Assert.NotNull(world.Vessels[0].AssemblyParts);
        Assert.Equal(2, world.Vessels[0].AssemblyParts!.Count);
        Assert.Equal("demo.probeCore", world.Vessels[0].AssemblyParts[0].PartName);
        Assert.Equal("demo.fuelTank", world.Vessels[0].AssemblyParts[1].PartName);
    }

    [Fact]
    public void AddVessel_without_assembly_parts_has_null_assembly()
    {
        var world = MakeWorld();
        world.AddVessel(MakeRails(), partNames: new[] { "demo.probeCore" });

        Assert.Null(world.Vessels[0].AssemblyParts);
    }

    [Fact]
    public void CaptureFrame_populates_render_parts_from_assembly()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "demo.probeCore", new Pose(Vec3.Zero, Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "demo.fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
        };
        world.AddVessel(MakeRails(), partNames: new[] { "demo.probeCore", "demo.fuelTank" }, assemblyParts: parts);

        var frame = SimPresentationAdapter.Capture(world);
        Assert.Single(frame.Vessels);
        Assert.NotNull(frame.Vessels[0].Parts);
        Assert.Equal(2, frame.Vessels[0].Parts!.Count);

        // CoM-relative rendering (Block 1, docs/plans/020-vessel-attitude-dynamics.md): parts are
        // rebased to the assembly's mass-weighted centre of mass before the assembly→body change
        // of basis, so neither part sits at the origin any more. CoM.Y = (0*1 + 2*2)/3 = 4/3;
        // core rebases to assembly Y = -4/3, tank to assembly Y = 2/3. Assembly +Y → body +Z.
        const double comY = 4.0 / 3.0;

        Assert.Equal("demo.probeCore", frame.Vessels[0].Parts[0].PartName);
        Assert.Equal(0, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.X, precision: 9);
        Assert.Equal(0, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.Y, precision: 9);
        Assert.Equal(-comY, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.Z, precision: 9);

        Assert.Equal("demo.fuelTank", frame.Vessels[0].Parts[1].PartName);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.X, precision: 9);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Y, precision: 9);
        Assert.Equal(2 - comY, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Z, precision: 9);
    }

    [Fact]
    public void CaptureFrame_null_assembly_gives_null_render_parts()
    {
        var world = MakeWorld();
        world.AddVessel(MakeRails());

        var frame = SimPresentationAdapter.Capture(world);
        Assert.Null(frame.Vessels[0].Parts);
    }

    [Fact]
    public void Decouple_splits_assembly_parts_preserving_poses()
    {
        var world = MakeWorld();
        var parts = new[]
        {
            new CraftAssemblyPart("core_1", "demo.probeCore", new Pose(Vec3.Zero, Quat.Identity), 1.0),
            new CraftAssemblyPart("tank_2", "demo.fuelTank", new Pose(new Vec3(0, 2, 0), Quat.Identity), 2.0),
        };
        world.AddVessel(MakeRails(), partNames: new[] { "demo.probeCore", "demo.fuelTank" }, assemblyParts: parts);

        var result = world.Decouple(0, fractionMass: 0.5, separationDistance: 10);
        Assert.True(result.Success);
        Assert.Equal(2, world.Vessels.Count);

        // Primary (A) keeps first part, pose preserved
        Assert.NotNull(world.Vessels[0].AssemblyParts);
        Assert.Single(world.Vessels[0].AssemblyParts!);
        Assert.Equal("demo.probeCore", world.Vessels[0].AssemblyParts[0].PartName);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.X, precision: 6);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.Y, precision: 6);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.Z, precision: 6);

        // Debris (B) gets second part, pose preserved (not rebased)
        Assert.NotNull(world.Vessels[1].AssemblyParts);
        Assert.Single(world.Vessels[1].AssemblyParts!);
        Assert.Equal("demo.fuelTank", world.Vessels[1].AssemblyParts[0].PartName);
        Assert.Equal(0, world.Vessels[1].AssemblyParts[0].LocalPose.Position.X, precision: 6);
        Assert.Equal(2, world.Vessels[1].AssemblyParts[0].LocalPose.Position.Y, precision: 6);
        Assert.Equal(0, world.Vessels[1].AssemblyParts[0].LocalPose.Position.Z, precision: 6);
    }

    [Fact]
    public void TryDock_keeps_target_parts_visible_on_survivor()
    {
        var world = MakeWorld();
        const int bodyId = 2;
        const double mu = 1e14;
        var posA = new Vec3(700_000, 0, 0);
        var vel = new Vec3(0, System.Math.Sqrt(mu / 700_000.0), 0);
        var posB = posA + new Vec3(0, 0, 2);
        var elA = TwoBody.ElementsFromState(mu, new StateVector(posA, vel), 0, bodyId);
        var elB = TwoBody.ElementsFromState(mu, new StateVector(posB, vel), 0, bodyId);

        CraftAssemblyPart[] Stack(string prefix) =>
        [
            new CraftAssemblyPart(prefix + ".core", "mk1pod", new Pose(Vec3.Zero, Quat.Identity), 1.0),
            new CraftAssemblyPart(prefix + ".port", "dockingPort3", new Pose(new Vec3(0, 2, 0), Quat.Identity), 1.0),
        ];

        var attA = Quat.Identity;
        var attB = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI);
        world.AddVessel(
            new RailsVessel(bodyId, elA, 0, "A"),
            partNames: new[] { "mk1pod", "dockingPort3" },
            assemblyParts: Stack("host"),
            attitude: attA);
        world.AddVessel(
            new RailsVessel(bodyId, elB, 0, "B"),
            partNames: new[] { "mk1pod", "dockingPort3" },
            assemblyParts: Stack("target"),
            attitude: attB);

        var result = world.TryDock(0, 1, maxDistance: 20, maxRelSpeed: 100);
        Assert.True(result.Success, result.Reason);
        Assert.Single(world.Vessels);
        Assert.Equal(4, world.Vessels[0].AssemblyParts!.Count);

        var frame = SimPresentationAdapter.Capture(world, primaryAttitude: attA);
        Assert.Single(frame.Vessels);
        Assert.NotNull(frame.Vessels[0].Parts);
        Assert.Equal(4, frame.Vessels[0].Parts!.Count);
        var zs = frame.Vessels[0].Parts.Select(p => p.VesselBodyLocalPosition.Z).ToArray();
        Assert.True(
            zs.Max() - zs.Min() > 2.0,
            $"merged stack should span both crafts (span {zs.Max() - zs.Min():F2} m)");
    }

    [Fact]
    public void DemoFreePlaySession_Create_carries_assembly_parts()
    {
        var session = TestCraftHelper.CreateSession();
        var frame = session.CaptureFrame();

        // Demo craft has two parts
        Assert.True(frame.Vessels.Count >= 1);
        Assert.NotNull(frame.Vessels[0].Parts);
        Assert.Equal(2, frame.Vessels[0].Parts!.Count);

        // CoM-relative rendering (Block 1): parts are rebased to the mass-weighted centre of
        // mass, so the second part is no longer ~2m along +Z from the first — it's offset from
        // CoM. Since Block 7 (docs/plans/020-vessel-attitude-dynamics-task.md), CraftAssembly.Build
        // is called with resourceDensities here (DemoFreePlaySession.Create already had `densities`
        // in scope), so the fuel tank's wet mass — not just its dry mass — is weighted:
        // probeCore: dry 1.5 kg, no resources.
        // fuelTank: dry 4.0 kg + 80 units LiquidFuel (30 + 50, both RESOURCE blocks on the
        //   catalogue definition, since the craft instance has none of its own) x density 0.005
        //   = 0.4 kg -> wet mass 4.4 kg.
        // CoM.Y = (0*1.5 + 2*4.4) / (1.5+4.4) = 8.8/5.9, so the second part (originally at
        // assembly Y=2) rebases to Y = 2 - 8.8/5.9, which maps to body +Z (not +Y).
        const double comY = 8.8 / 5.9;
        var expectedZ = 2.0 - comY;
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.X, precision: 3);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Y, precision: 3);
        Assert.Equal(expectedZ, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Z, precision: 6);
    }
}
