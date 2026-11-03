// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1430: which parts the surface pick also tests against their box, and the ray hit on a girder-sized box.</summary>
public class SurfacePickBox1430Tests
{
    [Theory]
    [InlineData("trussPiece1x")]
    [InlineData("trussPiece3x")]
    [InlineData("trussAdapter")]
    [InlineData("strutOcto")]
    [InlineData("strutCube")]
    public void An_open_lattice_part_uses_the_box_pick(string name) => Assert.True(EditorSurfaceAttach.UsesBoxPick(name, false));

    [Theory]
    [InlineData("fuelTank")]
    [InlineData("liquidEngine")]
    [InlineData("structuralPanel1")]
    public void An_ordinary_part_keeps_the_mesh_pick(string name) => Assert.False(EditorSurfaceAttach.UsesBoxPick(name, false));

    [Fact]
    public void A_decoupler_still_uses_the_box_pick() => Assert.True(EditorSurfaceAttach.UsesBoxPick("radialDecoupler1-2", true));

    [Fact]
    public void The_box_face_beats_a_drawn_hit_on_another_part_when_nearer()
    {
        Assert.True(EditorSurfaceAttach.BoxFaceBeatsDrawnHit(5.0, 5.01, false));
        Assert.False(EditorSurfaceAttach.BoxFaceBeatsDrawnHit(5.0, 4.99, false));
        Assert.True(EditorSurfaceAttach.BoxFaceBeatsDrawnHit(5.0, double.PositiveInfinity, true));
    }

    [Fact]
    public void A_far_strut_of_the_same_part_loses_to_the_near_box_face()
    {
        // The decoupler seen across: box face at 6.0 m, a strut of the far side at 7.9 m.
        Assert.True(EditorSurfaceAttach.BoxFaceBeatsDrawnHit(6.0, 7.9, true));
    }

    [Theory]
    [InlineData(6.0, 6.02)]
    [InlineData(6.0, 6.0)]
    [InlineData(6.0, 6.09)]
    public void A_near_strut_of_the_same_part_keeps_its_own_surface(double box, double strut) =>
        Assert.False(EditorSurfaceAttach.BoxFaceBeatsDrawnHit(box, strut, true));

    [Fact]
    public void A_ray_aimed_at_the_gap_of_a_girder_hits_its_box_face()
    {
        // A 1.25 x 1.25 x 1.25 girder at the origin, a ray along -Z through the middle: front face at z = 0.625.
        Assert.True(EditorSurfaceAttach.RayBox(new Vec3(0, 0, 5), new Vec3(0, 0, -1), Vec3.Zero, new Vec3(1.25, 1.25, 1.25), out var t, out var n));
        Assert.True(System.Math.Abs(t - 4.375) < 1e-9);
        Assert.True(System.Math.Abs(n.Z - 1) < 1e-9);
    }
}
