// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 362: a person who goes outside steps out of the part's hatch (the model's Airlock-tagged object) facing along the way out, instead of the old spot on the side of the part's
/// sphere facing the part. Hatches are set by hand here (the data layer's reading of the models is AirlockData362Tests); the expected places are computed from the geometry given.
/// </summary>
public class Airlock362Tests
{
    private const double Radius = 600_000.0;

    private const string BodyText = """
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

    private const string PodPart = """

        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
        }
        """;

    private const string CraftText = """
        ship = Test Pod
        version = periapsis-test
        type = VAB
        description = One-seat pod (not stock), for plan 362.

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        """;

    /// <summary>The pod on the ground with the given hatch (null: none), its crew member sent outside; returns the person's offset from the craft and the way they face.</summary>
    private static (Vec3 Offset, Vec3 Facing) GoOut(PartAirlock? hatch)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-airlock-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600.0),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        for (var i = 0; i < 150; i++)
            session.Step(0.02);
        session.TryPrimaryPhys(out var craft, out _);
        if (hatch is not null)
            session.AirlocksByPartName = new Dictionary<string, PartAirlock> { ["test_pod"] = hatch };
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        session.TryPrimaryPhys(out var person, out _);
        var facing = session.EffectiveAttitude.Rotate(Vec3.UnitZ);
        return (person.Position - craft.Position, facing);
    }

    /// <summary>Plan 1488: the pod lying on the ground (the fixture's) with a hatch pointing along <paramref name="outward"/> in the part's own frame: what going outside answers, and whether the crew member is still aboard.</summary>
    private static (string? Answer, bool StillAboard, bool Toasted) TryGoOut(Vec3 outward)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-airlock-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600.0),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        for (var i = 0; i < 150; i++)
            session.Step(0.02);
        session.AirlocksByPartName = new Dictionary<string, PartAirlock> { ["test_pod"] = new("test_pod", "airlock", new LadderVector(outward.X * 3.0, outward.Y * 3.0, outward.Z * 3.0), new LadderVector(outward.X, outward.Y, outward.Z)) };
        var name = session.PrimaryCrew.Values.Single().Single();
        var answer = session.GoEva(name);
        var aboard = session.PrimaryKind == VesselKind.Craft && session.PrimaryCrew.Values.Any(n => n.Contains(name));
        return (answer, aboard, session.Messages.NewestFirst().Any(m => m.Title == "Hatch obstructed"));
    }

    /// <summary>
    /// 1752: going outside makes the person the controlled vessel at index 0 and moves the craft to a later index. A part is found by its id at the index it is on
    /// now (the sweep read index 0 after a Go EVA press and reported every other part of the craft as having no part info).
    /// </summary>
    [Fact]
    public void A_part_is_found_at_its_new_vessel_index_after_a_crew_member_goes_outside()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-airlock-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600.0),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        for (var i = 0; i < 150; i++)
            session.Step(0.02);
        var podId = session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
        Assert.Equal(0, session.VesselIndexOfPart(podId));
        Assert.NotNull(session.GetPartInfo(0, podId));
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));

        var index = session.VesselIndexOfPart(podId);
        Assert.True(index > 0, $"the pod should move off index 0 when the person takes control, found {index}");
        Assert.NotNull(session.GetPartInfo(index, podId));
        Assert.Null(session.GetPartInfo(0, podId));
        Assert.Equal(-1, session.VesselIndexOfPart("no-such-part"));
    }

    [Fact]
    public void A_hatch_against_the_ground_keeps_the_person_inside_and_the_other_hatches_let_them_out()
    {
        var results = new[] { Vec3.UnitX, -Vec3.UnitX, Vec3.UnitY, -Vec3.UnitY, Vec3.UnitZ, -Vec3.UnitZ }.Select(TryGoOut).ToList();
        var refused = results.Where(r => r.Answer is not null).ToList();
        // Of the six ways a hatch can point, the one that points down into the ground is refused with the reason and a toast, and the person stays aboard; the level and upward ones let them out.
        Assert.Single(refused);
        Assert.Equal(ActionText.HatchObstructed, refused[0].Answer);
        Assert.True(refused[0].StillAboard);
        Assert.True(refused[0].Toasted);
        Assert.Equal(5, results.Count(r => r.Answer is null && !r.StillAboard));
    }

    private const string RadialPart = """

        PART
        {
            name = test.radial
            title = Test Radial Frame
            category = Structural
            mass = 0.1
        }
        """;

    private const string TwoPartCraftText = """
        ship = Test Pod With Frame
        version = periapsis-test
        type = VAB
        description = One-seat pod with a frame part (not stock), for plan 2170.

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.radial_2
            pos = 0,0,0
            rot = 0,0,0,1
        }
        """;

    /// <summary>
    /// Plan 2170: the pod on the ground with a hatch on its +X side (way out +X, in the part frame), a frame part whose 1 m box is centred <paramref name="frameX"/> metres out along the body's
    /// +X (1.0 puts it over the hatch, -1.0 on the far side), the crew member sent outside.
    /// </summary>
    private static (string? Answer, bool StillAboard, bool Toasted, string? Blocker) TryGoOutWithFrame(double frameX)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart + RadialPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-airlock-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, TwoPartCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        // The frame's box: centred along the assembly axis that is the body's +X, one metre on a side.
        var assemblyAxis = new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, -Vec3.UnitX, -Vec3.UnitY, -Vec3.UnitZ }
            .First(v => Vec3.Dot(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(v), Vec3.UnitX) > 0.99);
        var faces = Enumerable.Repeat(new DragCubeFace(1.0, 0.8, 0.5), 6).ToList();
        var frame = new DragCube("Default", faces, new Periapsis.Data.Geometry.Vec3d(assemblyAxis.X * frameX, assemblyAxis.Y * frameX, assemblyAxis.Z * frameX), new Periapsis.Data.Geometry.Vec3d(1, 1, 1));
        var extents = new Dictionary<string, DragCube> { ["test.radial"] = frame, ["test_radial"] = frame };
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600.0),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        for (var i = 0; i < 150; i++)
            session.Step(0.02);
        // The boxes are given after the craft has settled, so they do not change how it lies (a box under it would turn the hatch down into the ground).
        typeof(DemoFreePlaySession).GetField("_partExtentsByPartName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(session, extents);
        session.AirlocksByPartName = new Dictionary<string, PartAirlock> { ["test_pod"] = Hatch(1.0) };
        var podId = session.World.Vessels[0].AssemblyParts!.Single(p => p.PartName.Replace('.', '_') == "test_pod").PartInstanceId;
        var blocker = session.HatchBlocker(0, podId);
        var name = session.PrimaryCrew.Values.Single().Single();
        var answer = session.GoEva(name);
        var aboard = session.PrimaryKind == VesselKind.Craft && session.PrimaryCrew.Values.Any(n => n.Contains(name));
        return (answer, aboard, session.Messages.NewestFirst().Any(m => m.Title == "Hatch obstructed"), blocker);
    }

    [Fact]
    public void A_part_over_the_hatch_keeps_the_person_inside_and_a_part_on_the_far_side_does_not()
    {
        // Plan 2170: the exit point was slid out past any part in the way, so a frame over the hatch never read as blocking; the person walked out through it.
        var blocked = TryGoOutWithFrame(1.0);
        Assert.NotNull(blocked.Blocker);
        Assert.Equal(ActionText.HatchObstructed, blocked.Answer);
        Assert.True(blocked.StillAboard);
        Assert.True(blocked.Toasted);

        var clear = TryGoOutWithFrame(-1.0);
        Assert.Null(clear.Blocker);
        Assert.Null(clear.Answer);
        Assert.False(clear.StillAboard);
    }

    private static PartAirlock Hatch(double x) => new("test_pod", "airlock", new LadderVector(x, 0, 0.3), new LadderVector(System.Math.Sign(x), 0, 0));

    private static Vec3 Flat(Vec3 v)
    {
        // The test body is a sphere about the origin and the craft sits on +X, so up is +X.
        var up = Vec3.UnitX;
        return v - up * Vec3.Dot(v, up);
    }

    [Fact]
    public void A_person_steps_out_of_the_hatch_on_its_side_and_faces_away_from_the_craft()
    {
        var (left, leftFacing) = GoOut(Hatch(1.0));
        var (right, _) = GoOut(Hatch(-1.0));
        // The two hatches are mirror images on the craft: the person comes out on opposite sides of it.
        Assert.True(Vec3.Dot(Flat(left).Normalized, Flat(right).Normalized) < -0.5, $"offsets {left} and {right}");
        // With no part boxes in the test craft the person stands on the hatch itself, about a metre from the craft's centre.
        Assert.InRange(left.Magnitude, 0.8, 1.6);
        // Facing outward along the hatch's way out: the horizontal facing points the way the person is from the craft.
        Assert.True(Vec3.Dot(Flat(left).Normalized, Flat(leftFacing).Normalized) > 0.9, $"person at {Flat(left)}, facing {Flat(leftFacing)}");
    }

    [Fact]
    public void A_part_without_a_hatch_keeps_the_old_spot_on_the_side_of_its_sphere_facing_the_craft()
    {
        var (offset, facing) = GoOut(null);
        Assert.True(offset.Magnitude > 1.4, $"offset {offset.Magnitude}");
        Assert.True(Vec3.Dot(Flat(offset).Normalized, Flat(facing).Normalized) < -0.9);
    }
}
