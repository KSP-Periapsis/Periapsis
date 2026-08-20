using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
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

        // First part at origin
        Assert.Equal("demo.probeCore", frame.Vessels[0].Parts[0].PartName);
        Assert.Equal(0, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.X, precision: 9);
        Assert.Equal(0, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.Y, precision: 9);
        Assert.Equal(0, frame.Vessels[0].Parts[0].VesselBodyLocalPosition.Z, precision: 9);

        // Second part: assembly (0,2,0) → body (0,0,2) — 2m along +Z
        Assert.Equal("demo.fuelTank", frame.Vessels[0].Parts[1].PartName);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.X, precision: 9);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Y, precision: 9);
        Assert.Equal(2, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Z, precision: 9);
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
    public void Decouple_splits_assembly_parts_and_rebases()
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

        // Primary (A) keeps first part, rebased to origin
        Assert.NotNull(world.Vessels[0].AssemblyParts);
        Assert.Single(world.Vessels[0].AssemblyParts!);
        Assert.Equal("demo.probeCore", world.Vessels[0].AssemblyParts[0].PartName);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.X, precision: 6);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.Y, precision: 6);
        Assert.Equal(0, world.Vessels[0].AssemblyParts[0].LocalPose.Position.Z, precision: 6);

        // Debris (B) gets second part, rebased to origin
        Assert.NotNull(world.Vessels[1].AssemblyParts);
        Assert.Single(world.Vessels[1].AssemblyParts!);
        Assert.Equal("demo.fuelTank", world.Vessels[1].AssemblyParts[0].PartName);
        Assert.Equal(0, world.Vessels[1].AssemblyParts[0].LocalPose.Position.X, precision: 6);
        Assert.Equal(0, world.Vessels[1].AssemblyParts[0].LocalPose.Position.Y, precision: 6);
        Assert.Equal(0, world.Vessels[1].AssemblyParts[0].LocalPose.Position.Z, precision: 6);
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

        // Second part ≈ 2m along +Z (not +Y)
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.X, precision: 3);
        Assert.Equal(0, frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Y, precision: 3);
        Assert.True(frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Z > 1.0,
            $"Expected ~2m along +Z, got Z={frame.Vessels[0].Parts[1].VesselBodyLocalPosition.Z}");
    }
}
