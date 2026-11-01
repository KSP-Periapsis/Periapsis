// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1280: the box a decoupler is picked against when its drawn mesh is open where the player aims.</summary>
public class SurfacePickBox1280Tests
{
    [Fact]
    public void A_ray_through_the_middle_hits_the_near_face_with_its_outward_normal()
    {
        Assert.True(EditorSurfaceAttach.RayBox(new Vec3(3, 0.1, 0), new Vec3(-1, 0, 0), Vec3.Zero, new Vec3(0.4, 0.2, 0.6), out var t, out var n));
        Assert.True(System.Math.Abs(t - 2.8) < 1e-9);
        Assert.True(System.Math.Abs(n.X - 1) < 1e-9 && System.Math.Abs(n.Y) < 1e-9);
    }

    [Fact]
    public void A_ray_that_passes_beside_the_box_or_points_away_misses()
    {
        Assert.False(EditorSurfaceAttach.RayBox(new Vec3(3, 0.5, 0), new Vec3(-1, 0, 0), Vec3.Zero, new Vec3(0.4, 0.2, 0.6), out _, out _));
        Assert.False(EditorSurfaceAttach.RayBox(new Vec3(3, 0, 0), new Vec3(1, 0, 0), Vec3.Zero, new Vec3(0.4, 0.2, 0.6), out _, out _));
    }
}
