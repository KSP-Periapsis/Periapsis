// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 474: the hull's support points kept between steps (<see cref="SupportPointCache"/>). A cache brought along by pose updates must give exactly the points of one built from scratch (a resumed flight builds from scratch), and
/// the points must be the farthest box corner per direction by an independent brute-force scan.
/// </summary>
public sealed class SupportPointCache474Tests
{
    private static DragCube Cube(double x, double y, double z, double cx, double cy, double cz)
    {
        var faces = new DragCubeFace[6];
        for (var i = 0; i < faces.Length; i++)
            faces[i] = new DragCubeFace(1, 1, 1);
        return new DragCube("Default", faces, new Vec3d(cx, cy, cz), new Vec3d(x, y, z));
    }

    private static readonly Dictionary<string, DragCube> Cubes = new()
    {
        ["tank"] = Cube(1.25, 1.8, 1.25, 0, 0.1, 0),
        ["wing"] = Cube(0.3, 0.2, 2.0, 0.4, 0, 0),
        ["pod"] = Cube(1.2, 1.1, 1.2, 0, 0.05, 0),
    };

    private static Vec3 Com(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var sum = Vec3.Zero;
        var mass = 0.0;
        foreach (var p in parts)
        {
            sum += p.LocalPose.Position * p.MassKg!.Value;
            mass += p.MassKg!.Value;
        }
        return sum / mass;
    }

    private static Quat RandomRotation(Random random) =>
        Quat.FromAxisAngle(new Vec3(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5), random.NextDouble() * 6.0);

    private static List<CraftAssemblyPart> RandomCraft(Random random, int count)
    {
        var names = new[] { "tank", "wing", "pod", "bare" };
        var list = new List<CraftAssemblyPart>();
        for (var i = 0; i < count; i++)
        {
            var name = names[random.Next(names.Length)];
            var pose = new Pose(new Vec3(random.NextDouble() * 10 - 5, random.NextDouble() * 20 - 10, random.NextDouble() * 10 - 5), RandomRotation(random));
            list.Add(new CraftAssemblyPart("p" + i, name, pose, 100.0 + i));
        }
        return list;
    }

    /// <summary>The rule, written out again: per direction the first corner in part order with the largest body-frame dot product, centre of mass off, merged within the merge distance.</summary>
    private static List<Vec3> BruteForce(IReadOnlyList<CraftAssemblyPart> parts, ISet<string>? excluded)
    {
        var corners = new List<Vec3>();
        foreach (var p in parts)
        {
            if (excluded is not null && excluded.Contains(p.PartName))
                continue;
            if (Cubes.TryGetValue(p.PartName, out var cube))
            {
                for (var sx = -1; sx <= 1; sx += 2)
                    for (var sy = -1; sy <= 1; sy += 2)
                        for (var sz = -1; sz <= 1; sz += 2)
                        {
                            var local = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z) + new Vec3(sx * cube.Extent.X * 0.5, sy * cube.Extent.Y * 0.5, sz * cube.Extent.Z * 0.5);
                            corners.Add(p.LocalPose.Position + p.LocalPose.Rotation.Rotate(local));
                        }
            }
            else
            {
                corners.Add(p.LocalPose.Position);
            }
        }
        var com = Com(parts);
        var result = new List<Vec3>();
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                for (var dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0)
                        continue;
                    var dir = new Vec3(dx, dy, dz);
                    var best = corners[0];
                    var bestDot = Vec3.Dot(CraftAssembly.AssemblyToBodyPosition(best), dir);
                    foreach (var c in corners)
                    {
                        var d = Vec3.Dot(CraftAssembly.AssemblyToBodyPosition(c), dir);
                        if (d > bestDot)
                        {
                            best = c;
                            bestDot = d;
                        }
                    }
                    var point = CraftAssembly.AssemblyToBodyPosition(best - com);
                    if (!result.Any(e => (e - point).Magnitude < VesselCollisionShape.SupportPointMergeMetres))
                        result.Add(point);
                }
        return result;
    }

    [Fact]
    public void A_cache_built_from_scratch_gives_the_brute_force_points()
    {
        var random = new Random(473);
        foreach (var count in new[] { 1, 7, 31, 32, 33, 100, 321 })
        {
            var parts = RandomCraft(random, count);
            var cache = new SupportPointCache(parts, Cubes, null);
            Assert.Equal(BruteForce(parts, null), cache.Points(Com(parts)));
        }
    }

    [Fact]
    public void Excluded_parts_leave_the_corners_but_stay_in_the_centre_of_mass()
    {
        var random = new Random(11);
        var parts = RandomCraft(random, 90);
        var excluded = new HashSet<string> { "wing" };
        var cache = new SupportPointCache(parts, Cubes, excluded);
        Assert.Equal(BruteForce(parts, excluded), cache.Points(Com(parts)));
    }

    [Fact]
    public void A_cache_brought_along_by_pose_updates_equals_one_built_from_scratch_to_the_bit()
    {
        var random = new Random(4730);
        var parts = RandomCraft(random, 200);
        var cache = new SupportPointCache(parts, Cubes, null);
        for (var round = 0; round < 60; round++)
        {
            // A few parts move (the moving side of a joint: a run of the list), sometimes a lone part, sometimes none.
            var next = new List<CraftAssemblyPart>(parts);
            var changed = new List<int>();
            var start = random.Next(parts.Count);
            var length = round % 7 == 0 ? 0 : round % 3 == 0 ? 1 : 1 + random.Next(25);
            for (var k = 0; k < length && start + k < parts.Count; k++)
            {
                var i = start + k;
                next[i] = next[i] with { LocalPose = new Pose(next[i].LocalPose.Position + new Vec3(random.NextDouble(), random.NextDouble(), random.NextDouble()) * 3.0, RandomRotation(random)) };
                changed.Add(i);
            }
            // A burn also changes the masses between two pose changes: the centre of mass moves, the corners do not.
            if (round % 4 == 0)
                for (var i = 0; i < next.Count; i++)
                    next[i] = next[i] with { MassKg = next[i].MassKg!.Value * 0.99 };
            cache.Update(next, changed);
            parts = next;
            var scratch = new SupportPointCache(parts, Cubes, null);
            var com = Com(parts);
            Assert.Equal(scratch.Points(com), cache.Points(com));
            Assert.Equal(BruteForce(parts, null), cache.Points(com));
        }
    }

    /// <summary>Plan 618: mesh points for two of the parts (the box path stays for the others), so both direction sets and both corner sources are exercised.</summary>
    private static Dictionary<string, Vec3d[]> MeshPoints(Random random)
    {
        Vec3d[] Cloud(int n, double radius)
        {
            var points = new Vec3d[n];
            for (var i = 0; i < n; i++)
                points[i] = new Vec3d((random.NextDouble() - 0.5) * 2 * radius, (random.NextDouble() - 0.5) * 3 * radius, (random.NextDouble() - 0.5) * 2 * radius);
            return points;
        }
        return new Dictionary<string, Vec3d[]> { ["tank"] = Cloud(120, 0.6), ["pod"] = Cloud(60, 0.5) };
    }

    [Fact]
    public void A_cache_built_from_the_one_before_it_after_parts_left_equals_one_built_from_scratch_to_the_bit()
    {
        var random = new Random(618);
        foreach (var withMesh in new[] { false, true })
        {
            var hulls = withMesh ? MeshPoints(random) : null;
            var parts = RandomCraft(random, 300);
            var excluded = new HashSet<string> { "wing" };
            var cache = new SupportPointCache(parts, Cubes, excluded, hulls);
            for (var round = 0; round < 12; round++)
            {
                // A stage press: a run of parts leaves (the order of the rest is kept), and now and then a surviving part has another pose (a rebase) or another variant.
                var next = new List<CraftAssemblyPart>(parts);
                var at = random.Next(System.Math.Max(1, next.Count - 20));
                next.RemoveRange(at, System.Math.Min(next.Count - at, 1 + random.Next(20)));
                if (round % 3 == 2 && next.Count > 5)
                {
                    var i = random.Next(next.Count);
                    next[i] = next[i] with { LocalPose = new Pose(next[i].LocalPose.Position + new Vec3(0.5, 0, 0), next[i].LocalPose.Rotation) };
                }
                var fromBefore = new SupportPointCache(next, Cubes, excluded, hulls, cache);
                var scratch = new SupportPointCache(next, Cubes, excluded, hulls);
                var com = Com(next);
                Assert.Equal(scratch.Points(com), fromBefore.Points(com));
                if (!withMesh)
                    Assert.Equal(BruteForce(next, excluded), fromBefore.Points(com));
                parts = next;
                cache = fromBefore;
            }
        }
    }

    [Fact]
    public void A_cache_built_for_other_extents_takes_nothing_from_the_one_before_it()
    {
        var random = new Random(61);
        var parts = RandomCraft(random, 80);
        var before = new SupportPointCache(parts, Cubes, null);
        var other = new Dictionary<string, DragCube>(Cubes) { ["tank"] = Cube(3, 3, 3, 0, 0, 0) };
        var com = Com(parts);
        Assert.Equal(new SupportPointCache(parts, other, null).Points(com), new SupportPointCache(parts, other, null, null, before).Points(com));
    }

    [Fact]
    public void Identical_boxes_tie_on_every_face_and_the_first_in_part_order_wins_either_way()
    {
        // A grid of equal boxes: many corners share the largest dot product in the face directions.
        var parts = new List<CraftAssemblyPart>();
        for (var i = 0; i < 70; i++)
            parts.Add(new CraftAssemblyPart("g" + i, "tank", new Pose(new Vec3(i % 7, 0, i / 7), Quat.Identity), 10.0));
        var cache = new SupportPointCache(parts, Cubes, null);
        var moved = new List<CraftAssemblyPart>(parts);
        moved[40] = moved[40] with { LocalPose = new Pose(new Vec3(3, 0, 5), Quat.Identity) };
        cache.Update(moved, new[] { 40 });
        var com = Com(moved);
        Assert.Equal(new SupportPointCache(moved, Cubes, null).Points(com), cache.Points(com));
        Assert.Equal(BruteForce(moved, null), cache.Points(com));
    }

    [Fact]
    public void The_points_stay_within_a_nanometre_of_the_rule_that_took_the_centre_of_mass_off_first()
    {
        // Plan 474 chose the farthest corner before the centre of mass is taken off (it cannot change which corner is farthest); a tie that rounding broke the other way moves a point by an ulp.
        var random = new Random(1);
        var parts = RandomCraft(random, 150);
        var com = Com(parts);
        var cache = new SupportPointCache(parts, Cubes, null);
        var points = cache.Points(com);
        var oldRule = new List<Vec3>();
        var corners = new List<Vec3>();
        foreach (var p in parts)
        {
            if (Cubes.TryGetValue(p.PartName, out var cube))
                for (var sx = -1; sx <= 1; sx += 2)
                    for (var sy = -1; sy <= 1; sy += 2)
                        for (var sz = -1; sz <= 1; sz += 2)
                            corners.Add(CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position + p.LocalPose.Rotation.Rotate(new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z) + new Vec3(sx * cube.Extent.X * 0.5, sy * cube.Extent.Y * 0.5, sz * cube.Extent.Z * 0.5)) - com));
            else
                corners.Add(CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position - com));
        }
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                for (var dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0)
                        continue;
                    var dir = new Vec3(dx, dy, dz);
                    var best = corners[0];
                    foreach (var c in corners)
                        if (Vec3.Dot(c, dir) > Vec3.Dot(best, dir))
                            best = c;
                    if (!oldRule.Any(e => (e - best).Magnitude < VesselCollisionShape.SupportPointMergeMetres))
                        oldRule.Add(best);
                }
        Assert.Equal(oldRule.Count, points.Count);
        for (var i = 0; i < points.Count; i++)
            Assert.True((points[i] - oldRule[i]).Magnitude < 1e-9, $"point {i} moved by {(points[i] - oldRule[i]).Magnitude}");
    }

    [Fact]
    public void An_empty_craft_and_a_craft_of_only_excluded_parts_have_no_points()
    {
        Assert.Empty(VesselCollisionShape.SupportPoints(Array.Empty<CraftAssemblyPart>(), Cubes));
        var parts = new List<CraftAssemblyPart> { new("w", "wing", new Pose(Vec3.Zero, Quat.Identity), 1.0) };
        Assert.Empty(VesselCollisionShape.SupportPoints(parts, Cubes, new HashSet<string> { "wing" }));
    }
}
