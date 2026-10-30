// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 341: on the moon the ground a craft rests on is the drawn surface. Before the fix the collision radius was floored at the sea-level sphere on every body, so where the
/// moon's height map is below zero the craft stood on an invisible plateau above the drawn ground.</summary>
[Trait("Tier", "Install")]
public class MoonSurface341Tests
{
    private readonly ITestOutputHelper _out;
    public MoonSurface341Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Collision_surface_equals_the_drawn_surface_on_the_moon()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root) });
        var session = result.Session;
        var sampler = session.ElevationSampler!;
        foreach (var body in session.DebugBodies().Where(b => b.ParentId == result.BodyId))
        {
            int total = 0, below = 0, differ = 0;
            double worst = 0, deepest = 0;
            for (var lat = -85; lat <= 85; lat += 5)
                for (var lon = -180; lon < 180; lon += 5)
                {
                    var la = lat * System.Math.PI / 180.0; var lo = lon * System.Math.PI / 180.0;
                    if (!sampler.TryGetRenderElevationMetres(body.Id, la, lo, out var elevation))
                        continue;
                    total++;
                    if (elevation < 0) { below++; deepest = System.Math.Min(deepest, elevation); }
                    var contact = SurfaceQuery.ContactRadius(body, sampler, la, lo);
                    var drawn = body.EquatorialRadius!.Value + elevation;
                    var gap = contact - drawn;
                    if (System.Math.Abs(gap) > 0.001) differ++;
                    worst = System.Math.Max(worst, System.Math.Abs(gap));
                }
            _out.WriteLine($"body {body.Id}: {total} points, {below} with the drawn ground below zero (deepest {deepest:F0} m), collision differs from the drawn surface at {differ}, largest gap {worst:F1} m");
            if (total == 0)
                continue;
            Assert.Equal(0, differ);
        }
    }

    /// <summary>The drawn mesh is the sampler read at the chunk's grid vertices and blended between them: the gap between that blend and the sampler, per quadtree level, at random points.</summary>
    [InstallFact]
    public void Mesh_against_sampler_gap_per_level()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root) });
        var sampler = result.Session.ElevationSampler!;
        var ids = new[] { result.BodyId }.Concat(result.Session.DebugBodies().Where(b => b.ParentId == result.BodyId).Select(b => b.Id)).ToArray();
        foreach (var id in ids)
        {
            var rec = result.Session.DebugBodies().First(b => b.Id == id);
            double Elev(double lat, double lon) => sampler.TryGetRenderElevationMetres(id, lat, lon, out var e) ? e : 0.0;
            if (!sampler.TryGetRenderElevationMetres(id, 0.1, 0.1, out _))
                continue;
            for (var level = 6; level <= 12; level += 2)
            {
                var rng = new System.Random(341 + level);
                var gaps = new System.Collections.Generic.List<double>();
                var n = 1 << level;
                for (var k = 0; k < 120; k++)
                {
                    var face = rng.Next(6); var x = rng.Next(n); var y = rng.Next(n);
                    var key = new Periapsis.Data.Geometry.TerrainQuadtreeKey(face, level, x, y);
                    var grid = Periapsis.Data.Geometry.TerrainChunk.SampleGrid(key, Elev);
                    var edge = Periapsis.Data.Geometry.TerrainQuadtree.NodeEdgeLength(key);
                    var step = edge / Periapsis.Data.Geometry.TerrainChunk.QuadsPerSide;
                    for (var m = 0; m < 6; m++)
                    {
                        var qi = rng.Next(Periapsis.Data.Geometry.TerrainChunk.QuadsPerSide); var qj = rng.Next(Periapsis.Data.Geometry.TerrainChunk.QuadsPerSide);
                        var fu = rng.NextDouble(); var fv = rng.NextDouble();
                        var vs = Periapsis.Data.Geometry.TerrainChunk.VertsPerSide;
                        double G(int i, int j) => grid[j * vs + i];
                        var mesh = (1 - fu) * (1 - fv) * G(qi, qj) + fu * (1 - fv) * G(qi + 1, qj) + (1 - fu) * fv * G(qi, qj + 1) + fu * fv * G(qi + 1, qj + 1);
                        var u = -1.0 + x * edge + (qi + fu) * step; var v = -1.0 + y * edge + (qj + fv) * step;
                        var dir = Periapsis.Data.Geometry.TerrainQuadtree.CubeToSphereDir(face, u, v);
                        var truth = Elev(System.Math.Asin(System.Math.Clamp(dir.Y, -1, 1)), System.Math.Atan2(dir.X, dir.Z));
                        gaps.Add(System.Math.Abs(mesh - truth));
                    }
                }
                gaps.Sort();
                var spacing = System.Math.PI / 2 * rec.EquatorialRadius!.Value / n / 32;
                _out.WriteLine($"body {id} level {level} (vertex spacing about {spacing:F1} m): gap median {gaps[gaps.Count / 2]:F3} m, 95th {gaps[(int)(gaps.Count * 0.95)]:F3} m, max {gaps[^1]:F3} m ({gaps.Count} points)");
            }
        }
    }
}
