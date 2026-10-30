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
/// Plan 561: a Radial 2x or Mirror twin of a surface part is the exact mirror image of the primary: every feature that points along the fuselage in the primary points the same way along it in
/// the twin (the owner's landing legs and arm part pointed opposite ways), and the mount axis goes to the reflected outward direction. Swept over every surface-mountable part of the catalogue.
/// </summary>
[Trait("Tier", "Install")]
public class EditorMirrorImage561Tests
{
    private readonly ITestOutputHelper _out;

    public EditorMirrorImage561Tests(ITestOutputHelper output) => _out = output;

    private static Vec3 Reflect(Vec3 v, Vec3 n) => v - n * (2.0 * Vec3.Dot(v, n));

    private static string? Check(EditorFacility facility, EditorSymmetryMethod method, PartDefinition part, Vec3 normal, double roll, Quat tilt, bool exactOnly = false)
    {
        if (!EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var node))
            return null;
        var draft = new EditorAssemblyDraft(facility);
        var tank = draft.PlaceRoot("fuselage");
        draft.ToolMethod = method;
        draft.RadialCount = 2;
        var up = facility == EditorFacility.VAB ? Vec3.UnitY : EditorFacilityFrame.SphRoot.Inverse.Rotate(Vec3.UnitY);
        var hit = new EditorSurfaceHit(normal * 0.625 + new Vec3(0, 0.2, 0), normal);
        var primary = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, node, null, roll, tilt);
        var nodeDir = EditorPlacement.SurfaceNodeDirection(part);
        var copies = EditorSymmetryCopies.Collect(draft, tank, true, primary, up, null, EditorPlacement.KeepsForwardWhenMirrored(part), nodeDir, EditorPlacement.MirrorNegatedAxis(part));
        if (copies.Count == 0)
            return null;
        var twin = copies[0].Pose;
        var cyl = Vec3.UnitY;
        var axes = new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ };
        // Plan 585: a mount direction tilted off its dominant axis (the landing leg's) is reflected exactly by negating the axis it has no component along; that axis may lie along the fuselage then.
        var exactMount = false;
        if (EditorPlacement.SurfaceNodeDirection(part) is { } ndir && ndir.SqrMagnitude > 1e-12)
        {
            var nn = ndir.Normalized;
            var comps = new[] { System.Math.Abs(nn.X), System.Math.Abs(nn.Y), System.Math.Abs(nn.Z) };
            var dom = comps[0] >= comps[1] && comps[0] >= comps[2] ? 0 : comps[1] >= comps[2] ? 1 : 2;
            var sec = 0.0;
            for (var k = 0; k < 3; k++)
                if (k != dom)
                    sec = System.Math.Max(sec, comps[k]);
            exactMount = sec > 0.005;
        }
        if (exactMount && nodeDir is { } exact)
        {
            var plane = (twin.Position - primary.Position).Normalized;
            var want = Reflect(primary.Rotation.Rotate(exact.Normalized), plane);
            var got = twin.Rotation.Rotate(exact.Normalized);
            // A stock node's tiny off-axis component (0.01) is a rounding of its authoring; only a real tilt is held to the exact reflection.
            var tol = System.Math.Abs(exact.Normalized.X) + System.Math.Abs(exact.Normalized.Y) + System.Math.Abs(exact.Normalized.Z) < 1.2 ? 0.03 : 1e-6;
            if ((want - got).Magnitude > tol)
                return $"exact mount direction not reflected ({(want - got).Magnitude:F2} off)";
        }
        if (exactOnly)
            return null;
        for (var i = 0; i < 3 && !exactMount; i++)
        {
            // Plan 633: a landing gear's axle is its negated axis (the wheel is the same turned about its axle); the rolling axis is what must point the same way (EditorGearMirror633Tests).
            if (i == 0 && EditorPlacement.HasGearAxle(part))
                continue;
            var c = Vec3.Dot(primary.Rotation.Rotate(axes[i]), cyl);
            var t = Vec3.Dot(twin.Rotation.Rotate(axes[i]), cyl);
            if (System.Math.Abs(c) > 0.5 && System.Math.Abs(c - t) > 1e-6)
                return $"axis {"XYZ"[i]} along the fuselage {c:F2} -> {t:F2}";
        }
        if (nodeDir is { } nd && nd.SqrMagnitude > 1e-12)
        {
            var plane = (twin.Position - primary.Position).Normalized;
            // The mount axis is the node direction's dominant local axis (stock nodes carry small off-axis components, e.g. the fixed gear's (0.01, 1, 0)).
            var ax = System.Math.Abs(nd.X) >= System.Math.Abs(nd.Y) && System.Math.Abs(nd.X) >= System.Math.Abs(nd.Z) ? new Vec3(System.Math.Sign(nd.X), 0, 0)
                : System.Math.Abs(nd.Y) >= System.Math.Abs(nd.Z) ? new Vec3(0, System.Math.Sign(nd.Y), 0) : new Vec3(0, 0, System.Math.Sign(nd.Z));
            var want = Reflect(primary.Rotation.Rotate(ax), plane);
            var got = twin.Rotation.Rotate(ax);
            if ((want - got).Magnitude > 1e-6)
                return "mount axis not the reflected outward direction";
        }
        return null;
    }

    [InstallFact]
    public void Every_surface_part_twin_is_the_mirror_image_along_the_fuselage()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData")).Catalogue;
        var normals = new[] { new Vec3(1, 0, 0), new Vec3(0, 0, -1), new Vec3(1, 0, -1).Normalized, new Vec3(0, 0, 1) };
        // Plan 585: off-cardinal mounts (belly, diagonals) and the player's own tilt, swept for the exact-mount check only (parts whose mount direction is tilted off its axis, the landing legs).
        var wideNormals = new[] { new Vec3(1, 0, 0), new Vec3(1, -1, 0).Normalized, new Vec3(1, -0.5, -0.7).Normalized, new Vec3(0, -1, 0), new Vec3(1, 0.5, 0.3).Normalized, new Vec3(-1, -0.3, 0.5).Normalized };
        var tilts = new[] { Quat.Identity, Quat.FromAxisAngle(Vec3.UnitX, 25 * System.Math.PI / 180), Quat.FromAxisAngle(Vec3.UnitZ, 40 * System.Math.PI / 180) };
        var failures = new SortedSet<string>();
        var total = 0;
        foreach (var part in cat.ByName.Values)
        foreach (var facility in new[] { EditorFacility.VAB, EditorFacility.SPH })
        foreach (var method in new[] { EditorSymmetryMethod.Radial, EditorSymmetryMethod.Mirror })
        foreach (var normal in wideNormals.Concat(normals))
        foreach (var roll in new[] { 0.0, 90.0, 180.0, 270.0 })
        foreach (var tiltIndex in Enumerable.Range(0, tilts.Length))
        {
            var tilt = tilts[tiltIndex];
            var wide = !normals.Contains(normal) || tiltIndex != 0;
            total++;
            var why = Check(facility, method, part, normal, roll, tilt, wide);
            if (why != null)
                failures.Add($"{part.Name} | {facility} {method} | n={normal.X:F1},{normal.Y:F1},{normal.Z:F1} roll {roll} | {why}");
        }
        _out.WriteLine($"{failures.Count} of {total} cases fail; parts: {failures.Select(f => f.Split(' ')[0]).Distinct().Count()}");
        foreach (var g in failures.GroupBy(f => f.Split('|')[0] + "|" + f.Split('|')[3]))
            _out.WriteLine($"{g.Key} x{g.Count()} e.g. {g.First()}");
        Assert.Empty(failures);
    }
}
