// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 655 (owner, 2026-10-26): a part snapped to one of the eight meridians of a cylinder must face straight out of the hull. The re-probe after the snap returns the mesh's facet normal, up to half
/// a facet off the radial direction (15 degrees on a 12-sided tank), which the squaring step leaves alone beyond 12 degrees: the part sat on the meridian but leaned.
/// </summary>
public class SnapNormal655Tests
{
    private static Vec3 Radial(double degrees) => new(System.Math.Cos(degrees * System.Math.PI / 180), 0, System.Math.Sin(degrees * System.Math.PI / 180));

    [Theory]
    [InlineData(0.0)]
    [InlineData(25.0)]
    [InlineData(70.0)]
    [InlineData(133.0)]
    [InlineData(-100.0)]
    public void A_snapped_hit_on_a_faceted_hull_takes_the_radial_normal_not_the_facets(double hitAzimuth)
    {
        var parent = new Pose(new Vec3(0.2, 0.3, -0.1), Quat.FromAxisAngle(Vec3.UnitX, 0.7));
        var axis = parent.Rotation.Rotate(Vec3.UnitY);
        var x = parent.Rotation.Rotate(Vec3.UnitX);
        var z = Vec3.Cross(axis, x); // the snap measures the azimuth from the parent's X toward axis x X
        Vec3 Out(double deg) => x * System.Math.Cos(deg * System.Math.PI / 180) + z * System.Math.Sin(deg * System.Math.PI / 180);
        // The snap step rounds the azimuth to 45 degrees; the mesh answers with a facet normal 15 degrees off the radial direction there (the point is the snapped one, as the re-probe's is).
        var snappedAzimuth = System.Math.Round(hitAzimuth / 45.0) * 45.0;
        EditorMeshProbe facets = (Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal) =>
        {
            point = parent.Position + Out(snappedAzimuth) * 0.625 + axis * 0.1;
            normal = (Out(snappedAzimuth) * System.Math.Cos(15 * System.Math.PI / 180) + Vec3.Cross(axis, Out(snappedAzimuth)) * System.Math.Sin(15 * System.Math.PI / 180)).Normalized;
            return true;
        };
        var colliderPoint = parent.Position + Out(hitAzimuth) * 0.625 + axis * 0.1;
        var hit = EditorSurfaceAttach.Resolve(parent, colliderPoint, Out(hitAzimuth), colliderPoint + Out(hitAzimuth) * 3, -Out(hitAzimuth), true, facets);
        var want = Out(snappedAzimuth);
        Assert.True((hit.Normal - want).Magnitude < 1e-9, $"normal ({hit.Normal.X:F3},{hit.Normal.Y:F3},{hit.Normal.Z:F3}) against the radial ({want.X:F3},{want.Y:F3},{want.Z:F3})");
        var off = hit.Point - parent.Position;
        var radial = off - axis * Vec3.Dot(off, axis);
        Assert.True((radial.Normalized - want).Magnitude < 1e-9, "the point is on the meridian");
    }

    [Fact]
    public void A_slope_along_the_axis_is_kept_when_the_normal_is_squared_after_a_snap()
    {
        // A cone: the facet normal tilts along the axis; only its heading goes to the radial direction.
        var parent = Pose.Identity;
        var slope = 0.3;
        EditorMeshProbe cone = (Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal) =>
        {
            var r = Radial(-45); // the azimuth is measured from X toward Y x X, which is -Z here
            point = r * 0.5 + new Vec3(0, 0.2, 0);
            var heading = (r * System.Math.Cos(15 * System.Math.PI / 180) + Vec3.Cross(Vec3.UnitY, r) * System.Math.Sin(15 * System.Math.PI / 180)).Normalized;
            normal = (heading * System.Math.Sqrt(1 - slope * slope) + Vec3.UnitY * slope).Normalized;
            return true;
        };
        var hit = EditorSurfaceAttach.Resolve(parent, Radial(-40) * 0.5 + new Vec3(0, 0.2, 0), Radial(-40), new Vec3(3, 0.2, -3), -Radial(-45), true, cone);
        Assert.Equal(slope, Vec3.Dot(hit.Normal, Vec3.UnitY), 9);
        var heading2 = hit.Normal - Vec3.UnitY * slope;
        Assert.True((heading2.Normalized - Radial(-45)).Magnitude < 1e-9);
    }
}
