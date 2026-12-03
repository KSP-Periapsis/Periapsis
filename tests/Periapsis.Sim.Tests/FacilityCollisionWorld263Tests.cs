// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Collision;
using Periapsis.Sim.Math;
using Xunit.Abstractions;
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 263: the engine-free facility collision world. Cast expectations are worked out by hand from the geometry, not from the
/// implementation; the real facility set (install-backed, skipped without an install) checks the hierarchy against brute force.
/// </summary>
[Trait("Tier", "Install")]
public class FacilityCollisionWorld263Tests
{
    private readonly ITestOutputHelper _out;

    public FacilityCollisionWorld263Tests(ITestOutputHelper output) => _out = output;

    internal static void Near(double expected, double actual, double tol, string what) =>
        Assert.True(System.Math.Abs(expected - actual) <= tol, $"{what}: expected {expected}, got {actual}");

    internal static void Near(Vec3 expected, Vec3 actual, double tol, string what) =>
        Assert.True((expected - actual).Magnitude <= tol,
            $"{what}: expected ({expected.X}, {expected.Y}, {expected.Z}), got ({actual.X}, {actual.Y}, {actual.Z})");

    private static FacilityCollisionWorld UnitBox()
    {
        var world = new FacilityCollisionWorld();
        world.AddBox("box", false, -1, null, Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(0.5, 0.5, 0.5));
        return world;
    }

    [InstallFact]
    public void Ray_OntoUnitBoxTopFace_HitsAtHandValues()
    {
        var world = UnitBox();
        Assert.True(world.TryRaycast(new Vec3(0.2, 3, -0.1), -Vec3.UnitY, 10, out var hit));
        Near(2.5, hit.Distance, 1e-12, "distance (3 - 0.5)");
        Near(new Vec3(0.2, 0.5, -0.1), hit.Point, 1e-12, "point");
        Near(Vec3.UnitY, hit.Normal, 1e-12, "normal");
    }

    [InstallFact]
    public void Ray_OntoTiltedTriangle_HitsAtHandValues()
    {
        // Vertices (0,0,0), (4,0,0), (0,4,4): the plane y = z. cross(b - a, c - a) = (4,0,0) x (0,4,4) = (0,-16,16): normal (0,-1,1)/sqrt 2.
        var world = new FacilityCollisionWorld();
        var verts = new[] { new Vec3(0, 0, 0), new Vec3(4, 0, 0), new Vec3(0, 4, 4) };
        world.AddMesh("tri", false, -1, null, verts, new[] { 0, 1, 2 }, TriangleWinding.CounterClockwise);
        // From (1, -3, 2) heading +y the ray meets y = z = 2 after 5 m, at (1, 2, 2); the front face looks towards -y and +z.
        Assert.True(world.TryRaycast(new Vec3(1, -3, 2), Vec3.UnitY, 20, out var hit));
        Near(5.0, hit.Distance, 1e-12, "distance");
        Near(new Vec3(1, 2, 2), hit.Point, 1e-12, "point");
        var s = 1 / System.Math.Sqrt(2);
        Near(new Vec3(0, -s, s), hit.Normal, 1e-12, "normal");
        // From the other side it is a back face: nothing.
        Assert.False(world.TryRaycast(new Vec3(1, 6, 2), -Vec3.UnitY, 20, out _));
    }

    [InstallFact]
    public void ClockwiseWinding_FlipsTheFrontFace()
    {
        var world = new FacilityCollisionWorld();
        var verts = new[] { new Vec3(0, 0, 0), new Vec3(4, 0, 0), new Vec3(0, 4, 4) };
        world.AddMesh("tri", false, -1, null, verts, new[] { 0, 1, 2 }, TriangleWinding.Clockwise);
        Assert.False(world.TryRaycast(new Vec3(1, -3, 2), Vec3.UnitY, 20, out _));
        Assert.True(world.TryRaycast(new Vec3(1, 6, 2), -Vec3.UnitY, 20, out var hit));
        Near(4.0, hit.Distance, 1e-12, "distance");
    }

    [InstallFact]
    public void Ray_StartingInsideABox_FindsNothing()
    {
        Assert.False(UnitBox().TryRaycast(new Vec3(0.1, 0.1, 0.1), Vec3.UnitX, 10, out _));
    }

    [InstallFact]
    public void SphereCast_AlongAnAxisIntoABox_TravelsGapMinusRadius()
    {
        var world = UnitBox();
        // Centre at x = 5, radius 0.75, towards -X: the +X face is at x = 0.5, so the centre stops at 1.25: travel 3.75 = gap 4.5 - radius.
        Assert.True(world.TrySphereCast(new Vec3(5, 0.1, 0.2), 0.75, -Vec3.UnitX, 10, out var hit));
        Near(3.75, hit.Distance, 1e-12, "travel");
        Near(new Vec3(0.5, 0.1, 0.2), hit.Point, 1e-12, "contact point");
        Near(Vec3.UnitX, hit.Normal, 1e-12, "normal");
        Assert.False(world.TrySphereCast(new Vec3(5, 0.1, 0.2), 0.75, -Vec3.UnitX, 3.7, out _));
    }

    [InstallFact]
    public void SphereCast_PastABoxEdge_ContactsTheEdgeNotTheFace()
    {
        var world = UnitBox();
        // Sweeping -Y along x = 1.0, radius 1: the line is 0.5 from the box's top edge (x = 0.5, y = 0.5). The sphere meets that edge when its
        // centre is 0.5 to the side and sqrt(1 - 0.25) above it.
        Assert.True(world.TrySphereCast(new Vec3(1.0, 5, 0), 1.0, -Vec3.UnitY, 10, out var hit));
        Near(5 - (0.5 + System.Math.Sqrt(0.75)), hit.Distance, 1e-9, "travel to the edge");
        Near(new Vec3(0.5, 0.5, 0), hit.Point, 1e-9, "edge point");
        Near(new Vec3(0.5, System.Math.Sqrt(0.75), 0), hit.Normal, 1e-9, "edge normal");
    }

    [InstallFact]
    public void SphereCast_StartingOverlappingAShape_IgnoresThatShape()
    {
        Assert.False(UnitBox().TrySphereCast(new Vec3(0.9, 0, 0), 0.75, Vec3.UnitX, 10, out _));
    }

    [InstallFact]
    public void UpwardFilter_RejectsAWall_ButNotTheFloor()
    {
        var world = new FacilityCollisionWorld();
        // A floor slab (top at y = 0) and a wall standing on it at x = 3, 0.2 thick and 4 high (x in [2.9, 3.1]).
        world.AddBox("floor", true, -1, null, new Vec3(0, -0.5, 0), Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(10, 0.5, 10));
        world.AddBox("wall", false, -1, null, new Vec3(3, 2, 0), Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(0.1, 2, 10));

        // A ray nearly along +X at y = 1 meets the wall's side face (facing 0.99 against the ray) before the floor.
        var along = new Vec3(0.99, -0.01, 0).Normalized;
        Assert.True(world.TryRaycast(new Vec3(0, 1, 0), along, 20, out var side));
        Assert.Equal(1, side.ShapeIndex);
        // The probe's filter wants the surface to face up against a downward ray: this ray is nearly horizontal, so
        // the wall (facing = dot(normal, -direction) = 0.99 here) passes a facing test but a steep downward ray meets
        // the wall face at facing ~ 0.14 and is refused.
        var steep = new Vec3(0.14, -0.99, 0).Normalized;
        Assert.True(world.TryRaycast(new Vec3(2.4, 3.9, 0), steep, 20, out var wallHit));
        Assert.Equal(1, wallHit.ShapeIndex);
        Assert.True(world.TryRaycast(new Vec3(2.4, 3.9, 0), steep, 20, out var filtered, 0.5));
        Assert.Equal(0, filtered.ShapeIndex); // the wall face is rejected, the ray goes on to the floor
        // Straight down away from the wall: the floor top.
        Assert.True(world.TryRaycast(new Vec3(-5, 3, 0), -Vec3.UnitY, 20, out var floor, 0.5));
        Assert.Equal(0, floor.ShapeIndex);
        Near(3.0, floor.Distance, 1e-12, "floor at y = 0");
    }

    [InstallFact]
    public void ClosestPoint_OnABox_IsTheNearestFacePoint()
    {
        var world = UnitBox();
        Assert.True(world.TryClosestPoint(new Vec3(2, 0.2, 0.3), 5, out var hit));
        Near(1.5, hit.Distance, 1e-12, "distance");
        Near(new Vec3(0.5, 0.2, 0.3), hit.Point, 1e-12, "point");
        Assert.False(world.TryClosestPoint(new Vec3(20, 0, 0), 5, out _));
    }

    [InstallFact]
    public void Bvh_EqualsBruteForce_OnRandomTriangleSoup()
    {
        var rng = new Random(263);
        var world = new FacilityCollisionWorld();
        var verts = new List<Vec3>();
        var idx = new List<int>();
        for (var i = 0; i < 3000; i++)
        {
            var c = new Vec3(rng.NextDouble() * 200 - 100, rng.NextDouble() * 40, rng.NextDouble() * 200 - 100);
            for (var k = 0; k < 3; k++)
            {
                idx.Add(verts.Count);
                verts.Add(c + new Vec3(rng.NextDouble() * 6 - 3, rng.NextDouble() * 6 - 3, rng.NextDouble() * 6 - 3));
            }
        }
        world.AddMesh("soup", false, -1, null, verts, idx);
        var hits = 0;
        for (var i = 0; i < 2000; i++)
        {
            var o = new Vec3(rng.NextDouble() * 200 - 100, rng.NextDouble() * 50, rng.NextDouble() * 200 - 100);
            var d = new Vec3(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1).Normalized;
            var minFacing = i % 3 == 0 ? 0.5 : 0.0;
            var a = world.TryRaycast(o, d, 400, out var ha, minFacing);
            Assert.Equal(world.TryRaycastBruteForce(o, d, 400, out var hb, minFacing), a);
            if (a)
            {
                hits++;
                Assert.Equal(hb.ShapeIndex, ha.ShapeIndex);
                Near(hb.Distance, ha.Distance, 1e-9, "ray distance");
            }
            var r = 0.3 + rng.NextDouble() * 2;
            var sa = world.TrySphereCast(o, r, d, 100, out var sha);
            Assert.Equal(world.TrySphereCastBruteForce(o, r, d, 100, out var shb), sa);
            if (sa)
                Near(shb.Distance, sha.Distance, 1e-9, "sweep distance");
        }
        Assert.True(hits > 100);
    }

    // ---- The real facility set -------------------------------------------------------------------

    private const int Tier = 3;
    private static readonly (double X, double Y, double Z) PadMarker = (447.36, 29.70, 0.0);

    /// <summary>Builds the whole roster's collision world at tier 3 from the install; null without an install.</summary>
    internal static (FacilityCollisionWorld World, Dictionary<string, FacilityCollisionCounts> Counts, SpaceCentreSiteFrame Frame)? BuildRealWorld(string? installRoot = null, Vec3? padBodyFixed = null)
    {
        installRoot ??= KspCorpus.InstallRoot;
        if (installRoot == null)
            return null;
        var source = FacilitySiteSource.Open(installRoot);
        if (source == null)
            return null;
        // The sim's stock pad position (latitude/longitude as in DemoFreePlaySession.StockPad*Degrees) a little above the surface.
        var lat = -0.096910 * System.Math.PI / 180.0;
        var lon = -74.557674 * System.Math.PI / 180.0;
        const double radius = 600_140.0;
        // A session's own pad point anchors the site as the head does (<c>BuildSiteFrame</c>); without one the stock point at a nominal radius.
        var frame = SpaceCentreSiteFrame.Create(
            padBodyFixed is { } own ? new GVec(own.X, own.Y, own.Z)
                : new GVec(radius * System.Math.Cos(lat) * System.Math.Cos(lon), radius * System.Math.Cos(lat) * System.Math.Sin(lon), radius * System.Math.Sin(lat)),
            PadMarker);
        var world = new FacilityCollisionWorld();
        var builder = new FacilityCollisionWorldBuilder(world, frame);
        var counts = new Dictionary<string, FacilityCollisionCounts>();
        var index = 0;
        foreach (var node in FacilitySelection.PadFirstOrder(source.Catalogue.Nodes))
        {
            var prefab = node.Tiers is not null ? FacilitySelection.ChosenTierRef(node, Tier) : node.PlacedConnectorRef;
            if (prefab is not { } p)
                continue;
            var result = source.Extract(p);
            if (result.RootNode is null)
                continue;
            counts[node.Tiers is null ? $"{node.Name}_{result.RootNode.Name}" : node.Name] = builder.AddRosterNode(node, index++, result.RootNode);
        }
        return (world, counts, frame);
    }

    [InstallFact]
    public void RealSet_Census_AndBvhEqualsBruteForce()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (BuildRealWorld() is not { } built)
            return;
        var (world, counts, frame) = built;
        var buildMs = sw.ElapsedMilliseconds;
        foreach (var kv in counts)
            _out.WriteLine($"{kv.Key}: meshes {kv.Value.Meshes} boxes {kv.Value.Boxes} (+{kv.Value.DisabledBoxes} disabled) ground {kv.Value.GroundShapes} sphere {kv.Value.Spheres} capsule {kv.Value.Capsules} triangles {kv.Value.Triangles}");
        _out.WriteLine($"world: {world.Shapes.Count} shapes, {world.TriangleCount} triangles, {world.NodeCount} nodes, extract+build {buildMs} ms");
        Assert.True(world.TriangleCount > 1000);

        // The collider count per facility is what the Unity head logs when it builds the same site ("SC: collision for 'X' - N authored",
        // Editor.log of 2026-10-15, before and after the builder moved onto FacilityCollisionClassification). Plan 2148: a mesh collider with no MeshFilter now
        // gives its own mesh, so the pad gains 5 (Launch Pad, collider_roost, three Water Tower), the hangar and the R&D building 3 (the Water Towers), the runway 1 (runway_collider).
        var unityAuthored = new Dictionary<string, int>
        {
            ["LaunchPad"] = 82, ["FlagPole"] = 3, ["AstronautComplex"] = 2, ["Crawlerway"] = 1, ["VehicleAssemblyBuilding"] = 68,
            ["TrackingStation"] = 23, ["SpaceplaneHangar"] = 56, ["Runway"] = 12, ["ResearchAndDevelopment"] = 57, ["MissionControl"] = 2,
            ["Administration"] = 16,
        };
        foreach (var (facility, authored) in unityAuthored)
            Assert.Equal(authored, counts[facility].Authored);
        Assert.Equal(0, counts.Values.Sum(c => c.Spheres));

        // 10,000 random rays and 400 sweeps over the whole site, from points around and above it.
        var rng = new Random(20263);
        var lo = new Vec3(-700, -2, -250);
        var hi = new Vec3(700, 60, 800);
        Vec3 Map(Vec3 l)
        {
            var p = frame.LocalToBodyFixed((l.X, l.Y, l.Z));
            return new Vec3(p.X, p.Y, p.Z);
        }
        sw.Restart();
        const int rayCount = 10000;
        var origins = new Vec3[rayCount];
        var dirs = new Vec3[rayCount];
        for (var i = 0; i < rayCount; i++)
        {
            var l = new Vec3(lo.X + rng.NextDouble() * (hi.X - lo.X), lo.Y + rng.NextDouble() * (hi.Y - lo.Y), lo.Z + rng.NextDouble() * (hi.Z - lo.Z));
            origins[i] = Map(l);
            var dl = new Vec3(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1).Normalized;
            if (i % 2 == 0)
                dl = new Vec3(dl.X * 0.2, -1, dl.Z * 0.2).Normalized; // mostly downward, like the probe's
            var dp = frame.LocalDirectionToBodyFixed((dl.X, dl.Y, dl.Z));
            dirs[i] = new Vec3(dp.X, dp.Y, dp.Z);
        }

        // Rays are read-only queries, so the brute-force reference runs across cores (156,000 triangles x 10,000 rays).
        var viaBvh = new (bool Hit, CollisionHit H)[rayCount];
        var viaBrute = new (bool Hit, CollisionHit H)[rayCount];
        Parallel.For(0, rayCount, i =>
        {
            var minFacing = i % 3 == 0 ? 0.5 : 0.0;
            viaBvh[i].Hit = world.TryRaycast(origins[i], dirs[i], 1000, out viaBvh[i].H, minFacing);
            viaBrute[i].Hit = world.TryRaycastBruteForce(origins[i], dirs[i], 1000, out viaBrute[i].H, minFacing);
        });
        var hits = 0;
        for (var i = 0; i < rayCount; i++)
        {
            Assert.Equal(viaBrute[i].Hit, viaBvh[i].Hit);
            if (!viaBvh[i].Hit)
                continue;
            hits++;
            Assert.Equal(viaBrute[i].H.ShapeIndex, viaBvh[i].H.ShapeIndex);
            Near(viaBrute[i].H.Distance, viaBvh[i].H.Distance, 1e-9, "ray distance");
        }

        // Sweeps share scratch space, so they run one at a time.
        var castHits = 0;
        for (var i = 0; i < rayCount; i += 25)
        {
            var r = 0.3 + rng.NextDouble() * 2;
            var sa = world.TrySphereCast(origins[i], r, dirs[i], 30, out var sha);
            Assert.Equal(world.TrySphereCastBruteForce(origins[i], r, dirs[i], 30, out var shb), sa);
            if (sa)
            {
                castHits++;
                Near(shb.Distance, sha.Distance, 1e-9, "sweep distance");
                Assert.Equal(shb.ShapeIndex, sha.ShapeIndex);
            }
        }
        _out.WriteLine($"10000 rays: {hits} hit; 400 sweeps: {castHits} hit; BVH = brute force on all ({sw.ElapsedMilliseconds} ms incl. brute force)");
        Assert.True(hits > 1000, $"only {hits} of 10000 rays hit");
        Assert.True(castHits > 20, $"only {castHits} of 400 sweeps hit");
    }
}
