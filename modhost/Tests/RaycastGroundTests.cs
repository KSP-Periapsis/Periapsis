// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2140: a ray that meets the host's ground reports the ground's own normal (the way its surface faces, against the ray), not the reversed ray. KIS's
/// placement pointer turns a part to the hit's normal: with the reversed ray (what the stand-in gave) a camera's oblique ray tilted the part by the ray's slope,
/// and the part sank into the ground on its low side (the preview's lowest point 0.87 m below the hit in the owner's save).
/// </summary>
[Collection("NativeWorld")]
public sealed class RaycastGroundTests
{
    [Fact]
    public void An_oblique_ray_that_meets_the_ground_reports_the_ground_s_normal_not_the_reversed_ray()
    {
        var was = Physics.PeriapsisGround;
        try
        {
            // A flat ground at height 0 facing up, answered as the provider answers it: the distance along the ray to the plane, the terrain collider, the plane's normal.
            var terrain = new GameObject("ground-test");
            var collider = terrain.AddComponent<Collider>();
            var up = Vector3.up;
            Physics.PeriapsisGround = (origin, dir, max, mask) =>
            {
                var denominator = Vector3.Dot(dir, up);
                if (denominator > -1e-6f)
                    return null;
                var t = (0f - origin.y) / denominator;
                return t < 0f || t > max ? null : (t, collider, up);
            };
            var origin = new Vector3(0f, 10f, 0f);
            var dir = new Vector3(0.6f, -0.8f, 0f).normalized; // an oblique ray, as a camera's through a screen point
            Assert.True(Physics.Raycast(origin, dir, out var hit, 100f, -1));
            Assert.Equal(0f, hit.point.y, 3);
            Assert.Equal(12.5f, hit.distance, 3);
            // The ground's normal, not the ray reversed: the reversed ray is 37 degrees off the up, so a part turned to it sinks on its low side.
            Assert.Equal(1f, hit.normal.y, 4);
            Assert.Equal(0f, hit.normal.x, 4);
            Assert.Equal(0f, hit.normal.z, 4);
            // Negative control: the reversed ray (the stand-in's former normal) is not the ground's normal.
            Assert.NotEqual(-dir, hit.normal);
            // The all-hits cast reads the same normal.
            var all = Physics.RaycastAll(origin, dir, 100f, -1);
            Assert.Single(all);
            Assert.Equal(1f, all[0].normal.y, 4);
        }
        finally
        {
            Physics.PeriapsisGround = was;
        }
    }
}

/// <summary>
/// A cast against the ground reaches the surface at the place the ray meets it (the flight's drawn ground and pad deck), not a plane under one vessel. KIS's
/// placement ray hit a flat plane at the height of whichever vessel was nearest the camera, so on a slope the preview sank into the ground (or floated above it)
/// and the part the sim rested on the real surface ended up somewhere else than the preview showed.
/// </summary>
[Collection("NativeWorld")]
public sealed class RaycastSurfaceTests
{
    private static NativeModuleProvider Provider()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-surface-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "GameData"));
        return new NativeModuleProvider(root, Array.Empty<string>());
    }

    [Fact]
    public void A_ray_meets_a_sloped_surface_where_it_is_and_reports_its_normal()
    {
        var provider = Provider();
        // A slope rising 0.3 m a metre towards +x: height above it is y - 0.3 x, its normal (-0.3, 1, 0) normalised.
        var n = new Vector3(-0.3f, 1f, 0f).normalized;
        provider.SupplySurface(p => p.Y - 0.3 * p.X, p => (n.x, n.y, n.z));
        var origin = new Vector3(0f, 5f, 0f);
        var dir = new Vector3(1f, -1f, 0f).normalized;
        var hit = provider.CastAtSurface(origin, dir, 50f);
        Assert.NotNull(hit);
        var point = origin + dir * hit!.Value.Distance;
        Assert.Equal(0.0, point.y - 0.3 * point.x, 3);
        Assert.Equal(n.x, hit.Value.Normal.x, 3);
        Assert.Equal(n.y, hit.Value.Normal.y, 3);
        // Negative control: a flat plane at y = 0 (the old answer) is met 5 m / 0.707 along the ray, far from the slope's real hit.
        var planeT = 5f / -dir.y;
        Assert.True(System.Math.Abs(planeT - hit.Value.Distance) > 0.5f);
    }

    [Fact]
    public void A_ray_that_starts_below_the_surface_runs_level_or_falls_short_misses()
    {
        var provider = Provider();
        provider.SupplySurface(p => p.Y, p => (0, 1, 0));
        Assert.Null(provider.CastAtSurface(new Vector3(0f, -1f, 0f), Vector3.down, 50f));
        Assert.Null(provider.CastAtSurface(new Vector3(0f, 1f, 0f), Vector3.right, 50f));
        Assert.Null(provider.CastAtSurface(new Vector3(0f, 60f, 0f), Vector3.down, 50f));
        Assert.NotNull(provider.CastAtSurface(new Vector3(0f, 10f, 0f), Vector3.down, 50f));
    }
}
