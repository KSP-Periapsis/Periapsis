// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2066: under a hosted aerodynamics mod, a part whose drag cube the sim overrides is either packed (the mod's load alone, none of ours) or open
/// (ours, and the mod's share of that part taken out), so its drag is counted once. Without a mod nothing here applies.
/// </summary>
public sealed class ExternalAeroPartShareTests
{
    private const string Cfg = """
        dragMultiplier = 1
        dragCubeMultiplier = 1
        angularDragMultiplier = 1
        liftMultiplier = 1
        liftDragMultiplier = 1
        bodyLiftMultiplier = 1
        partRBMassMin = 1
        DRAG_TIP { key = 0 1 0 0 }
        DRAG_SURFACE { key = 0 1 0 0 }
        DRAG_TAIL { key = 0 1 0 0 }
        DRAG_MULTIPLIER { key = 0 1 0 0 }
        DRAG_CD { key = 0 1 0 0 }
        DRAG_CD_POWER { key = 0 1 0 0 }
        DRAG_PSEUDOREYNOLDS { key = 0 1 0 0 }
        LIFTING_SURFACE_CURVES
        {
            LIFTING_SURFACE
            {
                name = Default
                lift { key = 0 0 1 1
                       key = 1 1 1 1 }
                liftMach { key = 0 1 0 0 }
                drag { key = 0 0.1 0 0 }
                dragMach { key = 0 1 0 0 }
            }
        }
        """;

    private const double Density = 1.225;
    private const double Mach = 0.2;
    private const double Tolerance = 1e-6;

    private static readonly Vec3 Flow = new(0, 0, -100.0); // the air's velocity relative to the craft, along body -Z
    private static readonly double Q = 0.5 * Density * Flow.SqrMagnitude;

    private static readonly PhysicsConfig Physics = PhysicsConfig.Parse(Cfg);

    private static DragCube Cube(string label, double area)
    {
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
            faces[i] = new DragCubeFace(area, 0.5, 1.0);
        return new DragCube(label, faces, new Periapsis.Data.Geometry.Vec3d(0, 0, 0), new Periapsis.Data.Geometry.Vec3d(1, 1, 1));
    }

    private static readonly IReadOnlyDictionary<string, PartDragCubes> Cubes = new Dictionary<string, PartDragCubes>(StringComparer.Ordinal)
    {
        ["canopy"] = new PartDragCubes("x/y", new[] { Cube("Default", 1.0) }),
        ["pod"] = new PartDragCubes("x/y", new[] { Cube("Default", 2.0) }),
    };

    private static readonly CraftAssemblyPart Canopy = new("chute_1", "canopy", new Pose(Vec3.Zero, Quat.Identity), 10.0);
    private static readonly CraftAssemblyPart Pod = new("pod_1", "pod", new Pose(new Vec3(0, 0, 1), Quat.Identity), 1000.0);
    private static readonly IReadOnlyList<CraftAssemblyPart> Parts = new[] { Canopy, Pod };

    private static readonly Vec3 CanopyLoad = new(0, 0, -500.0);
    private static readonly Vec3 PodLoad = new(0, 0, -200.0);

    private static VesselAeroResult Run(VesselDragOcclusion? occlusion, IReadOnlyList<CraftAssemblyPart> parts) =>
        VesselAeroSampler.Sample(Quat.Identity, Flow, Mach, Density, parts, Cubes, Physics, dragOcclusion: occlusion);

    private static void AssertNear(Vec3 expected, Vec3 actual, string what)
    {
        Assert.True((expected - actual).Magnitude <= Tolerance, $"{what}: expected {expected}, got {actual}");
    }

    /// <summary>A packed canopy (its override is the closed cube, listed as packed): the mod's load is the answer, and our canopy adds nothing to it.</summary>
    [Fact]
    public void Packed_override_part_adds_nothing_to_the_mods_load()
    {
        var external = new ExternalAeroLoad(CanopyLoad + PodLoad, Vec3.Zero, Q);
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            CubeOverrides: new Dictionary<string, DragCube> { ["chute_1"] = Cube("Packed", 5.0) },
            PackedOverrideParts: new[] { "chute_1" },
            ExternalAero: external);

        var result = Run(occlusion, Parts);

        AssertNear(CanopyLoad + PodLoad, result.NetForce, "net force with a packed canopy");
    }

    /// <summary>
    /// An open canopy: the mod's share of it (here the whole of its load on the canopy) is taken out and our sample of the canopy put in, so the answer is the pod's
    /// share of the mod plus our canopy alone. Counted once, not twice.
    /// </summary>
    [Fact]
    public void Open_override_part_replaces_the_mods_share_with_ours()
    {
        var external = new ExternalAeroLoad(CanopyLoad + PodLoad, Vec3.Zero, Q)
        {
            PartLoads = new Dictionary<string, ExternalPartAeroLoad>(StringComparer.Ordinal)
            {
                ["chute_1"] = new ExternalPartAeroLoad(CanopyLoad, Vec3.Zero),
            },
        };
        var deployed = Cube("Deployed", 5.0);
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            CubeOverrides: new Dictionary<string, DragCube> { ["chute_1"] = deployed },
            ExternalAero: external);
        var ownCanopy = Run(new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            CubeOverrides: new Dictionary<string, DragCube> { ["chute_1"] = deployed }), new[] { Canopy });

        var result = Run(occlusion, Parts);

        AssertNear(PodLoad + ownCanopy.NetForce, result.NetForce, "net force with an open canopy");
    }

    /// <summary>With no mod's load on the canopy (the provider reports none for it), an open canopy keeps the mod's load and adds ours on top, as before plan 2066.</summary>
    [Fact]
    public void Open_override_part_without_a_share_adds_ours_to_the_mods_load()
    {
        var external = new ExternalAeroLoad(CanopyLoad + PodLoad, Vec3.Zero, Q);
        var deployed = Cube("Deployed", 5.0);
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            CubeOverrides: new Dictionary<string, DragCube> { ["chute_1"] = deployed },
            ExternalAero: external);
        var ownCanopy = Run(new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            CubeOverrides: new Dictionary<string, DragCube> { ["chute_1"] = deployed }), new[] { Canopy });

        var result = Run(occlusion, Parts);

        AssertNear(CanopyLoad + PodLoad + ownCanopy.NetForce, result.NetForce, "net force with an open canopy and no share");
    }
}
