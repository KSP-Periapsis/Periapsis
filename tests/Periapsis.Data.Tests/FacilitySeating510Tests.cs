// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 510: where the base of each building's model stands against the space centre's ground plane (site-local y = 24.8, docs/17 section 5.3), for every upgradable building at every level.
/// Corpus test (returns early when no install is present). The numbers are the gap in metres: positive = the lowest vertex is above the ground (floats), negative = below it (buried foundation).
/// </summary>
public class FacilitySeating510Tests
{
    private const double GroundY = 24.8;
    private readonly ITestOutputHelper _out;

    public FacilitySeating510Tests(ITestOutputHelper o) => _out = o;

    /// <summary>Lowest vertex of a prefab in the parent frame of its facility node, scaled and rotated by the node (y is up; the nodes only yaw).</summary>
    private static (double MinY, string Where) LowestVertex(ObjectNode root)
    {
        double min = double.MaxValue;
        string where = "";
        void Visit(ObjectNode node, double[] parent)
        {
            if (!node.IsActive)
                return;
            var world = ReferenceEquals(node, root) || node.StaticBatchWindow is not null ? Identity() : Mul(parent, Trs(node.Position, node.Rotation, node.Scale));
            foreach (var mesh in node.Meshes)
            {
                var p = mesh.Positions;
                for (int i = 0; i + 2 < p.Length; i += 3)
                {
                    var y = world[1] * p[i] + world[5] * p[i + 1] + world[9] * p[i + 2] + world[13];
                    if (y < min)
                    {
                        min = y;
                        where = node.Name;
                    }
                }
            }
            foreach (var child in node.Children)
                Visit(child, world);
        }
        Visit(root, Identity());
        return (min, where);
    }

    /// <summary>The y (rounded to 1 cm) most ground-mesh vertices stand at, and the lowest of the non-ground vertices: the surface that meets the terrain, and the lowest thing that does not.</summary>
    private static (double GroundMode, int GroundCount, double LowestOther, string OtherWhere) Surface(ObjectNode root)
    {
        var histogram = new Dictionary<long, int>();
        double lowestOther = double.MaxValue;
        string otherWhere = "";
        void Visit(ObjectNode node, double[] parent, bool underGround)
        {
            if (!node.IsActive)
                return;
            var world = ReferenceEquals(node, root) || node.StaticBatchWindow is not null ? Identity() : Mul(parent, Trs(node.Position, node.Rotation, node.Scale));
            var isGround = underGround || node.Name.Contains("ground", StringComparison.OrdinalIgnoreCase);
            foreach (var mesh in node.Meshes)
            {
                var p = mesh.Positions;
                for (int i = 0; i + 2 < p.Length; i += 3)
                {
                    var y = world[1] * p[i] + world[5] * p[i + 1] + world[9] * p[i + 2] + world[13];
                    if (isGround)
                    {
                        var key = (long)System.Math.Round(y * 100.0);
                        histogram[key] = histogram.TryGetValue(key, out var n) ? n + 1 : 1;
                    }
                    else if (y < lowestOther)
                    {
                        lowestOther = y;
                        otherWhere = node.Name;
                    }
                }
            }
            foreach (var child in node.Children)
                Visit(child, world, isGround);
        }
        Visit(root, Identity(), false);
        if (histogram.Count == 0)
            return (double.NaN, 0, lowestOther, otherWhere);
        var best = histogram.OrderByDescending(kv => kv.Value).First();
        return (best.Key / 100.0, best.Value, lowestOther, otherWhere);
    }

    [Fact]
    public void Print_the_ground_surface_of_each_building_level()
    {
        if (KspCorpus.InstallRoot is not { } root || FacilitySiteSource.Open(root) is not { } source) { _out.WriteLine("no install"); return; }
        foreach (var node in source.Catalogue.Nodes)
        {
            if (node.Tiers is null)
                continue;
            for (int level = 1; level <= 3; level++)
            {
                var result = source.Extract(FacilitySelection.ChosenTierRef(node, level));
                if (result.RootNode is null)
                    continue;
                var s = Surface(result.RootNode);
                if (!double.IsNaN(s.GroundMode) && s.GroundCount > 50 && node.Name != "FlagPole" && node.Name != "Runway")
                    Assert.True(System.Math.Abs(s.GroundMode) < 0.2, $"{node.Name} level {level}: ground surface {s.GroundMode} m from the plane");
                _out.WriteLine($"SURF{node.Name,-24} level {level}: ground surface y {s.GroundMode:F2} ({s.GroundCount} vertices), lowest non-ground {s.LowestOther:F2} ({s.OtherWhere})");
            }
        }
    }

    [Fact]
    public void Print_the_gap_between_each_building_level_and_the_ground_plane()
    {
        if (KspCorpus.InstallRoot is not { } root || FacilitySiteSource.Open(root) is not { } source) { _out.WriteLine("no install"); return; }
        foreach (var node in source.Catalogue.Nodes)
        {
            if (node.Tiers is null)
                continue;
            for (int level = 1; level <= 3; level++)
            {
                var result = source.Extract(FacilitySelection.ChosenTierRef(node, level));
                if (result.RootNode is null)
                    continue;
                var (minY, where) = LowestVertex(result.RootNode);
                var gap = node.LocalPosition.Y + minY * node.LocalScale.Y - GroundY;
                _out.WriteLine($"{node.Name,-24} level {level}: node y {node.LocalPosition.Y:F3}, lowest vertex {minY:F3} ({where}), gap to ground {gap:F3} m");
            }
        }
    }

    private static double[] Identity() => new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

    /// <summary>Column-major 4x4: translation * rotation * scale.</summary>
    private static double[] Trs(float[] pos, float[] rot, float[] scale)
    {
        double x = rot[0], y = rot[1], z = rot[2], w = rot[3];
        double sx = scale[0], sy = scale[1], sz = scale[2];
        return new double[]
        {
            (1 - 2 * (y * y + z * z)) * sx, (2 * (x * y + z * w)) * sx, (2 * (x * z - y * w)) * sx, 0,
            (2 * (x * y - z * w)) * sy, (1 - 2 * (x * x + z * z)) * sy, (2 * (y * z + x * w)) * sy, 0,
            (2 * (x * z + y * w)) * sz, (2 * (y * z - x * w)) * sz, (1 - 2 * (x * x + y * y)) * sz, 0,
            pos[0], pos[1], pos[2], 1,
        };
    }

    private static double[] Mul(double[] a, double[] b)
    {
        var r = new double[16];
        for (int c = 0; c < 4; c++)
            for (int rw = 0; rw < 4; rw++)
            {
                double s = 0;
                for (int k = 0; k < 4; k++)
                    s += a[k * 4 + rw] * b[c * 4 + k];
                r[c * 4 + rw] = s;
            }
        return r;
    }
}
