// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 633 (owner decision): with Radial 2x and with Mirror the twin of a landing gear is the mirror image of the primary, position, attach normal and the rotation the player gave it, so both wheels
/// face the same way (the wheel rolls along the part's own Z, its axle is X: the twin negates the axle, whatever the player's rotation puts along the fuselage). The LY-01's default placement has its
/// wheel rolling along the parent's axis (its node direction (0.011, 1, 0) used to leave its axle along it).
/// </summary>
[Trait("Tier", "Install")]
public class EditorGearMirror633Tests
{
    private readonly ITestOutputHelper _out;

    public EditorGearMirror633Tests(ITestOutputHelper output) => _out = output;

    private static Vec3 Reflect(Vec3 v, Vec3 n) => v - n * (2.0 * Vec3.Dot(v, n));

    private static readonly string[] Gears = { "GearFixed", "GearFree", "GearSmall", "GearMedium", "GearLarge" };

    private static PartCatalogue Catalogue() => InstallCache.PartCatalogueFrom(Path.Combine(KspCorpus.InstallRoot!, "GameData")).Catalogue;

    [InstallFact]
    public void Gear_twin_rolls_the_mirror_image_of_the_primary_at_any_rotation()
    {
        if (KspCorpus.InstallRoot == null)
            return;
        var cat = Catalogue();
        var normals = new[] { new Vec3(1, 0, 0), new Vec3(1, -1, 0).Normalized, new Vec3(0.6, -0.8, 0.1).Normalized, new Vec3(0, -1, 0), new Vec3(-1, -0.3, 0.5).Normalized, new Vec3(1, 0, -1).Normalized };
        var tilts = new[] { Quat.Identity, Quat.FromAxisAngle(Vec3.UnitX, 25 * System.Math.PI / 180), Quat.FromAxisAngle(Vec3.UnitZ, 40 * System.Math.PI / 180), Quat.FromAxisAngle(new Vec3(1, 2, 3).Normalized, 70 * System.Math.PI / 180) };
        var failures = new List<string>();
        var total = 0;
        foreach (var name in Gears)
        {
            if (!cat.ByName.TryGetValue(name, out var part))
                continue;
            Assert.True(EditorPlacement.HasGearAxle(part), name + " is a gear with an axle");
            Assert.True(EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var node));
            foreach (var facility in new[] { EditorFacility.VAB, EditorFacility.SPH })
            foreach (var method in new[] { EditorSymmetryMethod.Radial, EditorSymmetryMethod.Mirror })
            foreach (var normal in normals)
            foreach (var roll in new[] { 0.0, 90.0, 180.0, 270.0, 37.0 })
            foreach (var tilt in tilts)
            {
                var draft = new EditorAssemblyDraft(facility);
                var tank = draft.PlaceRoot("fuselage");
                draft.ToolMethod = method;
                draft.RadialCount = 2;
                var up = facility == EditorFacility.VAB ? Vec3.UnitY : EditorFacilityFrame.SphRoot.Inverse.Rotate(Vec3.UnitY);
                var hit = new EditorSurfaceHit(normal * 0.625 + new Vec3(0, 0.2, 0), normal);
                var primary = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, node, null, roll, tilt);
                var copies = EditorSymmetryCopies.Collect(draft, tank, true, primary, up, null, EditorPlacement.KeepsForwardWhenMirrored(part), EditorPlacement.SurfaceNodeDirection(part), EditorPlacement.MirrorNegatedAxis(part));
                if (copies.Count == 0)
                    continue;
                total++;
                var twin = copies[0].Pose;
                var plane = (twin.Position - primary.Position).Normalized;
                var label = $"{name} {facility} {method} n=({normal.X:F1},{normal.Y:F1},{normal.Z:F1}) roll {roll}";
                // Plan 633b: in the spaceplane hangar both methods reflect across the vertical plane, so the twin hangs at the primary's height.
                if (facility == EditorFacility.SPH && System.Math.Abs(Vec3.Dot(twin.Position - primary.Position, up)) > 1e-6)
                    failures.Add(label + ": the twin is not at the primary's height");
                // The plane contains the parent's axis (the fuselage), so the twin's position is the primary's mirror image across a plane through the craft axis.
                if (System.Math.Abs(Vec3.Dot(plane, Vec3.UnitY)) > 1e-6)
                    failures.Add(label + ": the mirror plane does not contain the craft axis");
                // Plan 633b: the model's plane of symmetry is the negated axis's (Z for the LY-01, X for the rest), so a point of the part off that plane (a wheel to one side of the strut) must land
                // on the reflection of where the primary's is: a vector with no component along the negated axis is the check on the drawn wheel.
                var negated = EditorSymmetry.AxisOf(EditorPlacement.MirrorNegatedAxis(part));
                var other = new[] { 0, 2 }.First(a => a != negated);
                var wheelLocal = Vec3.UnitY * -1.0 + (other == 0 ? Vec3.UnitX : Vec3.UnitZ) * 0.5;
                wheelLocal = wheelLocal.Normalized;
                foreach (var (axis, what) in new[] { (wheelLocal, "wheel offset"), (Vec3.UnitY, "mount axis") })
                {
                    var want = Reflect(primary.Rotation.Rotate(axis), plane);
                    var got = twin.Rotation.Rotate(axis);
                    if (Vec3.Dot(want, got) < 0.999)
                        failures.Add($"{label}: {what} is not the mirror image (dot {Vec3.Dot(want, got):F3})");
                }
            }
        }
        _out.WriteLine($"{failures.Count} of {total} cases fail");
        foreach (var f in failures.Take(20))
            _out.WriteLine(f);
        Assert.True(total > 1000, "cases ran: " + total);
        Assert.Empty(failures);
    }

    [InstallFact]
    public void Gear_default_placement_rolls_along_the_parents_axis()
    {
        if (KspCorpus.InstallRoot == null)
            return;
        var cat = Catalogue();
        var failures = new List<string>();
        foreach (var name in Gears)
        {
            if (!cat.ByName.TryGetValue(name, out var part))
                continue;
            Assert.True(EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var node));
            foreach (var normal in new[] { new Vec3(1, 0, 0), new Vec3(0, 0, -1), new Vec3(1, 0, -1).Normalized, new Vec3(0.3, 0, 1).Normalized })
            {
                var hit = new EditorSurfaceHit(normal * 0.625 + new Vec3(0, 0.2, 0), normal);
                var pose = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, node, null, 0, Quat.Identity);
                var rolling = pose.Rotation.Rotate(Vec3.UnitZ);
                if (System.Math.Abs(Vec3.Dot(rolling, Vec3.UnitY)) < 0.999)
                    failures.Add($"{name} n=({normal.X:F1},{normal.Y:F1},{normal.Z:F1}): rolling axis ({rolling.X:F2},{rolling.Y:F2},{rolling.Z:F2}) is not along the parent's axis");
            }
        }
        foreach (var f in failures)
            _out.WriteLine(f);
        Assert.Empty(failures);
    }
}
