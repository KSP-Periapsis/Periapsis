// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 095: everything rests on its part boxes. The box function against hand values, a toy craft on the pad whose
/// rest radius is worked out by hand from its fixture, and stock <c>Kerbal X</c> on the pad against the corpus.
/// </summary>
[Trait("Tier", "Install")]
public sealed class RestRule095Tests
{
    private const double Eps = 1e-9;
    private const double StepSeconds = 1.0 / 30.0;

    private readonly ITestOutputHelper _out;

    public RestRule095Tests(ITestOutputHelper output) => _out = output;

    // The stack axis (assembly +Y) is body +Z, so "up" for an identity attitude is body +Z.
    private static readonly Vec3 Up = Vec3.UnitZ;

    private static DragCube Cube(double x, double y, double z, double centreX = 0, double centreY = 0, double centreZ = 0)
    {
        var faces = new DragCubeFace[6];
        for (var i = 0; i < faces.Length; i++)
            faces[i] = new DragCubeFace(1, 1, 1);
        return new DragCube("Default", faces, new Vec3d(centreX, centreY, centreZ), new Vec3d(x, y, z));
    }

    private static CraftAssemblyPart Part(string name, Vec3 position, Quat? rotation = null, double massKg = 1.0) =>
        new(name + "_id", name, new Pose(position, rotation ?? Quat.Identity), massKg);

    // ── the box function ───────────────────────────────────────────────────────────────────

    [InstallFact]
    public void Unrotated_1x2x1_box_at_the_centre_reaches_its_half_height()
    {
        var parts = new[] { Part("box", Vec3.Zero) };
        var cubes = new Dictionary<string, DragCube> { ["box"] = Cube(1, 2, 1) };

        var reach = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);

        Assert.NotNull(reach);
        Assert.Equal(1.0, reach!.Value, 9);
    }

    [InstallFact]
    public void Box_turned_90_degrees_about_x_reaches_half_its_depth()
    {
        // Turned about assembly X, the part's long Y side lies along assembly Z, which is sideways: only the
        // 1 m Z side now stands on the stack axis, so the reach is 0.5.
        var parts = new[] { Part("box", Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0)) };
        var cubes = new Dictionary<string, DragCube> { ["box"] = Cube(1, 2, 1) };

        var reach = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);

        Assert.Equal(0.5, reach!.Value, 9);
    }

    [InstallFact]
    public void Box_turned_30_degrees_about_z_reaches_the_sum_of_its_projected_half_sides()
    {
        var angle = 30.0 * System.Math.PI / 180.0;
        var parts = new[] { Part("box", Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitZ, angle)) };
        var cubes = new Dictionary<string, DragCube> { ["box"] = Cube(1, 2, 1) };

        var reach = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);

        // Half of the 2 m Y side (1.0) projects by cos30, half of the 1 m X side (0.5) by sin30.
        var expected = System.Math.Cos(angle) * 1.0 + System.Math.Sin(angle) * 0.5;
        Assert.Equal(expected, reach!.Value, 9);
    }

    [InstallFact]
    public void An_excluded_part_name_contributes_nothing()
    {
        // Equal masses at y = 0 and y = 10 put the centre of mass at y = 5. The low box (1 m cube) reaches
        // 5 + 0.5 = 5.5 below it. The high part is a 40 m tall column: it reaches 20 - 5 = 15 below the centre
        // of mass, so it is the lowest point unless it is excluded, and it still counts towards the centre.
        var parts = new[] { Part("low", Vec3.Zero), Part("column", new Vec3(0, 10, 0)) };
        var cubes = new Dictionary<string, DragCube>
        {
            ["low"] = Cube(1, 1, 1),
            ["column"] = Cube(1, 40, 1),
        };

        var all = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);
        var without = VesselCollisionShape.BoxClearanceBelowCentre(
            parts, cubes, Quat.Identity, Up, new HashSet<string> { "column" });

        Assert.Equal(15.0, all!.Value, 9);
        Assert.Equal(5.5, without!.Value, 9);
    }

    [InstallFact]
    public void A_part_with_no_cube_counts_as_its_origin()
    {
        // Equal masses at y = 0 and y = -2: the centre of mass is at y = -1. The cube part is above it (its
        // box reaches 0.5 - 1 < 0 below), so only the bare part's origin, 1 m below the centre, counts.
        var parts = new[] { Part("box", Vec3.Zero), Part("bare", new Vec3(0, -2, 0)) };
        var cubes = new Dictionary<string, DragCube> { ["box"] = Cube(1, 1, 1) };

        var reach = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);

        Assert.Equal(1.0, reach!.Value, 9);
    }

    [InstallFact]
    public void No_cube_at_all_gives_null_so_the_caller_can_fall_back()
    {
        var parts = new[] { Part("bare", Vec3.Zero) };
        var cubes = new Dictionary<string, DragCube> { ["other"] = Cube(1, 1, 1) };

        Assert.Null(VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up));
        Assert.Null(VesselCollisionShape.BoxClearanceBelowCentre(parts, null, Quat.Identity, Up));
        Assert.Null(VesselCollisionShape.BoxClearanceBelowCentre(null, cubes, Quat.Identity, Up));
    }

    [InstallFact]
    public void The_reach_is_never_negative()
    {
        // One part whose box sits 10 m above its origin, and so above the centre of mass (the origin): the box
        // bottom is 9.5 m above the centre of mass, so the reach is floored at 0.
        var parts = new[] { Part("box", Vec3.Zero) };
        var cubes = new Dictionary<string, DragCube> { ["box"] = Cube(1, 1, 1, centreY: 10) };

        var reach = VesselCollisionShape.BoxClearanceBelowCentre(parts, cubes, Quat.Identity, Up);

        Assert.NotNull(reach);
        Assert.True(reach!.Value >= 0.0);
        Assert.True(reach.Value < Eps, $"expected 0, got {reach.Value}");
    }

    // ── a toy craft on the pad ─────────────────────────────────────────────────────────────

    // Two parts of 1 kg each, no resources, no attach nodes. toyLow's box is a 1 m cube centred on its origin;
    // toyHigh's is 1 x 2 x 1 centred on its origin.
    private const string ToyParts = """
        PART
        {
            name = toyLow
            title = Toy Low
            category = Pods
            mass = 0.001
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 1,1,1
            }
        }

        PART
        {
            name = toyHigh
            title = Toy High
            category = Pods
            mass = 0.001
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 1,2,1
            }
        }
        """;

    private const string ToyCraft = """
        ship = Rest Toy
        version = periapsis-demo
        type = VAB
        description = Synthetic two-part craft for plan 095 (not stock).

        PART
        {
            part = toyLow_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = toyHigh_2
        }

        PART
        {
            part = toyHigh_2
            pos = 0,2,0
            rot = 0,0,0,1
            link = toyLow_1
        }
        """;

    [InstallFact]
    public void A_craft_spawned_on_the_pad_stands_on_its_lowest_box()
    {
        var catalogue = PartCatalogue.FromText(ToyParts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-rest095-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "toy.craft");
        File.WriteAllText(craftPath, ToyCraft);

        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            dragCubes: null);

        // The toy part cfg carries its cubes inline, so the session has extents. By hand: equal masses at
        // y = 0 and y = 2 put the centre of mass at y = 1. toyLow's box bottom is at -0.5, toyHigh's at +1,
        // so the lowest box is 1 - (-0.5) = 1.5 m below the centre of mass. AftClearance (the lowest origin)
        // is 1.0 m, which is what the pad used before this plan.
        const double expectedClearance = 1.5;
        Assert.True(System.Math.Abs(session.AftClearance - 1.0) < 1e-6, $"aft clearance {session.AftClearance}");

        Assert.Equal(expectedClearance, session.PadRestClearanceMetres, 6);
        AssertRestsOnBox(session, expectedClearance);

        // A respawn goes to the same radius.
        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        Assert.Equal(expectedClearance, session.PadRestClearanceMetres, 6);
        AssertRestsOnBox(session, expectedClearance);
    }

    private static void AssertRestsOnBox(DemoFreePlaySession session, double clearance)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));
        var expectedRadius = session.PadBodyFixedPosition.Magnitude + clearance;
        Assert.True(System.Math.Abs(rel.Position.Magnitude - expectedRadius) < 1e-6,
            $"centre of mass at {rel.Position.Magnitude:F6}, expected {expectedRadius:F6}");
    }

    // ── stock Kerbal X ─────────────────────────────────────────────────────────────────────

    [InstallFact]
    public void Corpus_stock_rocket_rests_where_it_always_did_and_release_moves_nothing()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase)) { _out.WriteLine("no Kerbal X or PartDatabase"); return; }

        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics(),
            dragCubes: DragCubeSet.ParseFile(partDatabase));

        Assert.True(session.IsClampAttached, "Kerbal X should carry launch clamps");
        _out.WriteLine($"pad rest clearance {session.PadRestClearanceMetres:F3} m, aft clearance {session.AftClearance:F3} m");

        // Plan 095 table: the clamps are left out, so the pad rest is the centre engine's box, which is
        // within 3 cm of the lowest part origin plus its bottom node that AftClearance measures.
        Assert.True(System.Math.Abs(session.PadRestClearanceMetres - session.AftClearance) < 0.05,
            $"pad rest {session.PadRestClearanceMetres:F3} m vs aft {session.AftClearance:F3} m");

        Assert.True(session.TryGetPrimaryRelativeState(out var before, out _));
        AssertRestsOnBox(session, session.PadRestClearanceMetres);

        // Fire stages at zero throttle until the clamps let go.
        for (var i = 0; i < 8 && session.IsClampAttached; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
            session.Step(StepSeconds);
        }
        Assert.False(session.IsClampAttached, "no stage released the clamps");

        session.SetControls(session.CurrentControls with { Throttle = 0 });
        for (var i = 0; i < 90; i++)
            session.Step(StepSeconds);

        Assert.True(session.TryGetPrimaryRelativeState(out var after, out _));
        var move = System.Math.Abs(after.Position.Magnitude - before.Position.Magnitude);
        _out.WriteLine($"radius move over release and 3 s: {move:F4} m");
        Assert.True(move < 0.05, $"the craft moved {move:F3} m after the clamps were released");
    }
}
