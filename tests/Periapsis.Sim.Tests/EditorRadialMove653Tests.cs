// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 653 (owner, 2026-10-26): with Radial 2x the twin of EVERY part (gear, tank, wing, control surface) is the reflection of the primary across the symmetry plane, and what the player does to one
/// afterwards (the offset gizmo's moves and the rotation rings' turns) is reflected onto the other: the component across the plane negated, the rest kept. The check is exact: after a nudge of
/// one member along or about each of its own axes, every point of the other is the reflection of the first's (1e-9 m), whichever of the two was nudged, in both buildings.
/// </summary>
public class EditorRadialMove653Tests
{
    private readonly ITestOutputHelper _out;

    public EditorRadialMove653Tests(ITestOutputHelper output) => _out = output;

    private static Vec3 Reflect(Vec3 p, Vec3 mid, Vec3 n) => p - n * (2.0 * Vec3.Dot(p - mid, n));

    private static Vec3 Negate(Vec3 p, int axis) => axis switch
    {
        0 => new Vec3(-p.X, p.Y, p.Z),
        1 => new Vec3(p.X, -p.Y, p.Z),
        2 => new Vec3(p.X, p.Y, -p.Z),
        _ => p,
    };

    private static readonly Vec3[] Probes =
    {
        new(0.3, -0.8, 0.07), new(-0.5, 0.2, 0.4), new(0.9, 0.1, -0.6), new(0.0, 0.0, 0.25), new(0.7, 0.0, 0.0), new(-0.2, -0.6, -0.35),
    };

    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    private static readonly PartDefinition Tube = Part("tubeA", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.625,0,0,1,0,0,1");

    private static Vec3 Point(EditorAssemblyDraftEntry e, Vec3 p) => e.AssemblyPose.Position + e.AssemblyPose.Rotation.Rotate(Negate(p, e.MirrorAxis));

    private static (EditorAssemblyDraft Draft, string Primary, string Twin) Place(EditorFacility facility, PartDefinition held, Vec3 normal, double roll)
    {
        var draft = new EditorAssemblyDraft(facility);
        var rootId = draft.PlaceRoot("tubeA");
        draft.ToolMethod = EditorSymmetryMethod.Radial;
        draft.RadialCount = 2;
        var up = facility == EditorFacility.VAB ? Vec3.UnitY : EditorFacilityFrame.SphRoot.Inverse.Rotate(Vec3.UnitY);
        Assert.True(EditorPlacement.TryGetSurfaceNode(held.GetAttachmentNodes(), out var childNode));
        var parentNode = Tube.GetAttachmentNodes().First(n => n.Key == "node_attach");
        var hit = new EditorSurfaceHit(normal * 0.625 + new Vec3(0, 0.2, 0), normal);
        var pose = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, childNode, null, roll, Quat.Identity);
        var result = EditorPlacement.Commit(draft, n => n == "tubeA" ? Tube : n == held.Name ? held : null, new EditorInHand(held), new EditorCandidate(rootId, parentNode, childNode, Surface: true), pose, null, up);
        // A part that lands on the plane itself (the normal along it) has no twin.
        return result.LandedRoots.Count == 2 ? (draft, result.LandedRoots[0], result.LandedRoots[1]) : (draft, result.LandedRoots[0], "");
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Nudging_one_Radial_twin_moves_and_turns_the_other_as_its_reflection_for_gear_tank_wing_and_control_surface()
    {
        // Synthetic, asymmetric stand-ins (plan 672) so the test needs no install; the install's real parts are added when present.
        var parts = new List<PartDefinition>
        {
            Tube,
            Part("synthGear", " node_stack_top = 0,0.5,0,0,1,0,1\n node_attach = 0,0.5,0.1,0,0,-1,1"),
            Part("synthTank", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.9,0.2,0,1,0,0,1"),
            Part("synthWing", " node_attach = 0.1,0,0.7,0,0,1,1", "0,1,0,0,1"),
            Part("synthCtrlSrf", " node_attach = -0.2,0.1,0,0,1,0,1", "0,1,0,0,1"),
        };
        if (KspCorpus.InstallRoot != null)
        {
            var cat = InstallCache.PartCatalogueFrom(Path.Combine(KspCorpus.InstallRoot, "GameData")).Catalogue;
            foreach (var name in new[] { "GearFixed", "GearFree", "structuralWing", "StandardCtrlSrf" })
            {
                if (cat.ByName.TryGetValue(name, out var p))
                    parts.Add(p);
            }
        }
        var normals = new[] { new Vec3(1, 0, 0), new Vec3(0.6, -0.8, 0.1).Normalized, new Vec3(-1, -0.3, 0.5).Normalized, new Vec3(0, 0, 1), new Vec3(1, 0, -1).Normalized };
        var failures = new List<string>();
        var total = 0;
        foreach (var held in parts)
        foreach (var facility in new[] { EditorFacility.VAB, EditorFacility.SPH })
        foreach (var normal in normals)
        foreach (var nudgeTwin in new[] { false, true })
        {
            for (var axis = 0; axis < 6; axis++)
            {
                var (draft, primaryId, twinId) = Place(facility, held, normal, 0.0);
                if (twinId.Length == 0)
                    continue;
                draft.TryGetEntry(primaryId, out var primary0);
                draft.TryGetEntry(twinId, out var twin0);
                if (twin0.MirrorAxis is < 0 or > 2)
                    continue;
                var across = twin0.AssemblyPose.Position - primary0.AssemblyPose.Position;
                var plane = across.Normalized;
                var mid = (twin0.AssemblyPose.Position + primary0.AssemblyPose.Position) * 0.5;
                var local = axis < 3 ? Vec3.Zero : (axis == 3 ? Vec3.UnitX : axis == 4 ? Vec3.UnitY : Vec3.UnitZ);
                var delta = axis < 3
                    ? new Pose((axis == 0 ? Vec3.UnitX : axis == 1 ? Vec3.UnitY : Vec3.UnitZ) * 0.3, Quat.Identity)
                    : new Pose(Vec3.Zero, Quat.FromAxisAngle(local, 25.0 * System.Math.PI / 180.0));
                Assert.True(draft.TryApplyLocalDelta(nudgeTwin ? twinId : primaryId, delta, clampTranslation: false));
                draft.TryGetEntry(primaryId, out var primary1);
                draft.TryGetEntry(twinId, out var twin1);
                total++;
                var label = $"{held.Name} {facility} n=({normal.X:F1},{normal.Y:F1},{normal.Z:F1}) {(axis < 3 ? "move" : "turn")} local {(axis % 3 == 0 ? "X" : axis % 3 == 1 ? "Y" : "Z")} of the {(nudgeTwin ? "twin" : "primary")}";
                foreach (var p in Probes)
                {
                    var err = (Reflect(Point(primary1, p), mid, plane) - Point(twin1, p)).Magnitude;
                    if (err > 1e-9)
                        failures.Add($"{label}: a probe point is {err:E2} m from the reflection");
                }
                // The moved part's world displacement along the craft axis is the other's too; across the plane it is the opposite.
                if (axis < 3)
                {
                    var dp = primary1.AssemblyPose.Position - primary0.AssemblyPose.Position;
                    var dt = twin1.AssemblyPose.Position - twin0.AssemblyPose.Position;
                    if (System.Math.Abs(dp.Y - dt.Y) > 1e-9 || System.Math.Abs(Vec3.Dot(dp, plane) + Vec3.Dot(dt, plane)) > 1e-9)
                        failures.Add($"{label}: the displacements are not mirror images (craft axis {dp.Y:F3} / {dt.Y:F3})");
                }
            }
        }
        _out.WriteLine($"{failures.Count} of {total} cases fail");
        foreach (var f in failures.Take(20))
            _out.WriteLine(f);
        Assert.True(total >= 120, "cases ran: " + total);
        Assert.Empty(failures);
    }

    /// <summary>
    /// Plan 1733 (owner, 2026-11-16): a wheel placed on one member of a Radial 2x girder pair, the pair itself on a Radial 2x tube, is mirrored onto the other girder. Turning one wheel
    /// so it faces down turned its twin the wrong way (up). The twin of a part whose parent is itself a flipped twin must still be the exact reflection of the primary.
    /// </summary>
    [Fact]
    public void Nudging_a_wheel_on_a_Radial_girder_pair_turns_its_twin_as_the_reflection_of_it_whichever_one_is_nudged()
    {
        var girder = Part("synthGirder", " node_attach = 0,0,0,0,0,1,1\n node_stack_top = 0,0,0.8,0,0,1,1\n node_stack_bottom = 0,0,-0.8,0,0,-1,1", "1,1,1,1,0");
        var wheel = Part("synthWheel", " node_attach = 0,0,0,0,1,0,1", "0,1,0,0,1");
        var lookup = new Dictionary<string, PartDefinition> { ["tubeA"] = Tube, ["synthGirder"] = girder, ["synthWheel"] = wheel };
        var failures = new List<string>();
        var total = 0;
        for (var axis = 0; axis < 6; axis++)
        foreach (var nudgeTwin in new[] { false, true })
        {
            var draft = new EditorAssemblyDraft(EditorFacility.VAB);
            var rootId = draft.PlaceRoot("tubeA");
            draft.ToolMethod = EditorSymmetryMethod.Radial;
            draft.RadialCount = 2;
            var girders = PlaceOn(draft, lookup, rootId, Tube, Pose.Identity, girder, new Vec3(0.625, 0.2, 0), Vec3.UnitX);
            Assert.Equal(2, girders.Count);
            draft.TryGetEntry(girders[0], out var g0);
            var wheels = PlaceOn(draft, lookup, girders[0], girder, g0.AssemblyPose, wheel, g0.AssemblyPose.Position + new Vec3(0, -0.5, 0), new Vec3(0, -1, 0));
            Assert.Equal(2, wheels.Count);
            draft.TryGetEntry(wheels[0], out var w0);
            draft.TryGetEntry(wheels[1], out var w1);
            Assert.True(w1.MirrorAxis is >= 0 and <= 2, "the wheel's twin is a flipped copy");
            var across = w1.AssemblyPose.Position - w0.AssemblyPose.Position;
            var plane = across.Normalized;
            var mid = (w1.AssemblyPose.Position + w0.AssemblyPose.Position) * 0.5;
            var delta = axis < 3
                ? new Pose((axis == 0 ? Vec3.UnitX : axis == 1 ? Vec3.UnitY : Vec3.UnitZ) * 0.3, Quat.Identity)
                : new Pose(Vec3.Zero, Quat.FromAxisAngle(axis == 3 ? Vec3.UnitX : axis == 4 ? Vec3.UnitY : Vec3.UnitZ, 90.0 * System.Math.PI / 180.0));
            Assert.True(draft.TryApplyLocalDelta(nudgeTwin ? wheels[1] : wheels[0], delta, clampTranslation: false));
            draft.TryGetEntry(wheels[0], out var w0b);
            draft.TryGetEntry(wheels[1], out var w1b);
            total++;
            foreach (var p in Probes)
            {
                var err = (Reflect(Point(w0b, p), mid, plane) - Point(w1b, p)).Magnitude;
                if (err > 1e-9)
                    failures.Add($"axis {axis} nudge {(nudgeTwin ? "twin" : "primary")}: a probe point is {err:E2} m from the reflection");
            }
        }
        Assert.Equal(12, total);
        Assert.Empty(failures);
    }

    private static List<string> PlaceOn(EditorAssemblyDraft draft, Dictionary<string, PartDefinition> lookup, string parentId, PartDefinition parentPart, Pose parentPose, PartDefinition held, Vec3 point, Vec3 normal)
    {
        Assert.True(EditorPlacement.TryGetSurfaceNode(held.GetAttachmentNodes(), out var childNode));
        var parentNode = parentPart.GetAttachmentNodes().First();
        var pose = EditorSurfaceAttach.GhostPose(parentPose, new EditorSurfaceHit(point, normal), childNode, null, 0.0, Quat.Identity);
        var result = EditorPlacement.Commit(draft, n => lookup.TryGetValue(n, out var p) ? p : null, new EditorInHand(held), new EditorCandidate(parentId, parentNode, childNode, Surface: true), pose, null, Vec3.UnitY);
        return result.LandedRoots.ToList();
    }

    [Fact]
    public void Twin_local_delta_keeps_the_pose_unchanged_for_parts_flipped_alike_or_not_at_all()
    {
        var delta = new Pose(new Vec3(0.1, 0.2, 0.3), Quat.FromAxisAngle(new Vec3(1, 2, 3).Normalized, 0.4));
        Assert.Equal(delta, EditorAssemblyDraft.TwinLocalDelta(delta, -1, -1));
        Assert.Equal(delta, EditorAssemblyDraft.TwinLocalDelta(delta, 2, 2));
        var z = EditorAssemblyDraft.TwinLocalDelta(delta, -1, 2);
        Assert.Equal(0.1, z.Position.X, 12);
        Assert.Equal(-0.3, z.Position.Z, 12);
        // Turning about the flip axis stays that turn; about any other axis it reverses.
        var about = EditorAssemblyDraft.TwinLocalDelta(new Pose(Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitZ, 0.5)), -1, 2);
        Assert.True((about.Rotation.Rotate(Vec3.UnitX) -Quat.FromAxisAngle(Vec3.UnitZ, 0.5).Rotate(Vec3.UnitX)).Magnitude < 1e-12);
        var other = EditorAssemblyDraft.TwinLocalDelta(new Pose(Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitX, 0.5)), -1, 2);
        Assert.True((other.Rotation.Rotate(Vec3.UnitY) - Quat.FromAxisAngle(Vec3.UnitX, -0.5).Rotate(Vec3.UnitY)).Magnitude < 1e-12);
    }
}
