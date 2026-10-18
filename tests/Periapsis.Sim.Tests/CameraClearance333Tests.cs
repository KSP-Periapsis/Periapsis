// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 333: the orbit camera stays above the ground and in front of buildings.</summary>
public class CameraClearance333Tests
{
    private static readonly Vec3 Up = new(0, 1, 0);
    private static double Flat(Vec3 p) => p.Y;

    [Fact]
    public void Open_air_is_left_alone()
    {
        var p = CameraClearance.Constrain(new Vec3(0, 5, 0), new Vec3(10, 12, 3), Up, Flat, null);
        Assert.Equal(10, p.X, 9);
        Assert.Equal(12, p.Y, 9);
    }

    [Fact]
    public void Camera_under_the_ground_comes_up_to_the_clearance_and_the_line_of_sight_stays_above_it()
    {
        // Looking at a vehicle on the ground from below: the orbit would put the camera 6 m under it.
        var p = CameraClearance.Constrain(new Vec3(0, 1, 0), new Vec3(10, -6, 0), Up, Flat, null);
        Assert.True(p.Y >= CameraClearance.GroundClearanceMetres - 1e-9, $"camera height {p.Y}");
        Assert.True(p.X > 0 && (new Vec3(p.X, p.Y, p.Z) - new Vec3(0, 1, 0)).Magnitude < 13.0);
    }

    [Fact]
    public void A_ridge_between_the_target_and_the_camera_pulls_the_camera_in()
    {
        // A 6 m ridge across the line of sight at x = 20: the camera at x = 40 would look through it.
        double Ridge(Vec3 p) => p.Y - (System.Math.Abs(p.X - 20) < 3 ? 6.0 : 0.0);
        var p = CameraClearance.Constrain(new Vec3(0, 2, 0), new Vec3(40, 2, 0), Up, Ridge, null);
        Assert.InRange(p.X, CameraClearance.MinPulledDistanceMetres, 18.0);
    }

    [Fact]
    public void A_building_on_the_line_of_sight_pulls_the_camera_to_just_in_front_of_it()
    {
        double? Wall(Vec3 origin, Vec3 direction, double max) => direction.X > 0.5 && 12.0 <= max ? 12.0 : null;
        var p = CameraClearance.Constrain(new Vec3(0, 5, 0), new Vec3(30, 5, 0), Up, Flat, Wall);
        Assert.Equal(12.0 - CameraClearance.ObstacleMarginMetres, p.X, 6);
    }

    [Fact]
    public void A_target_standing_on_the_ground_does_not_collapse_the_camera_onto_it()
    {
        var p = CameraClearance.Constrain(new Vec3(0, 0, 0), new Vec3(8, 3, 0), Up, Flat, null);
        Assert.True((p - new Vec3(0, 0, 0)).Magnitude > 5.0, $"collapsed to {(p - new Vec3(0, 0, 0)).Magnitude:F2} m");
    }

    [Fact]
    public void A_target_deep_under_the_ground_is_a_body_centre_and_leaves_the_camera_alone_342()
    {
        // Focus on the body itself: the target is its centre, 600 km under the surface, the camera 720 km out.
        double Sphere(Vec3 p) => p.Magnitude - 600_000.0;
        var desired = new Vec3(720_000, 0, 0);
        var p = CameraClearance.Constrain(new Vec3(0, 0, 0), desired, new Vec3(1, 0, 0), Sphere, null);
        Assert.Equal(720_000.0, p.X, 6);
    }
}
