// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for the plan 023a Block 1 navball frame source (sim/Presentation/NavReference.cs).
/// Covers the Surface/Orbit/Docking/Auto frame rules and the degenerate-input fallbacks that must
/// not throw.
/// </summary>
public class NavReferenceTests
{
    private static void AssertUnitLength(Vec3 v, string name)
    {
        Assert.True(System.Math.Abs(v.Magnitude - 1.0) < 1e-9, $"{name} should be unit length, was {v.Magnitude}");
    }

    private static void AssertNearZero(double x, string what) =>
        Assert.True(System.Math.Abs(x) < 1e-9, $"expected {what} ~0, got {x}");

    [Fact]
    public void Circular_equatorial_orbit_prograde_aligns_with_velocity_and_radial_out_aligns_with_position()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);

        var frame = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Orbit);

        var vHat = v.Normalized;
        var rHat = r.Normalized;

        Assert.Equal(vHat.X, frame.Prograde.X, precision: 9);
        Assert.Equal(vHat.Y, frame.Prograde.Y, precision: 9);
        Assert.Equal(vHat.Z, frame.Prograde.Z, precision: 9);

        Assert.Equal(rHat.X, frame.RadialOut.X, precision: 9);
        Assert.Equal(rHat.Y, frame.RadialOut.Y, precision: 9);
        Assert.Equal(rHat.Z, frame.RadialOut.Z, precision: 9);
    }

    [Fact]
    public void On_pad_zero_velocity_surface_up_aligns_with_position_radial_and_does_not_throw()
    {
        var r = new Vec3(6.371e6, 0, 0);
        var v = Vec3.Zero;

        var exception = Record.Exception(() =>
            NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Surface));

        Assert.Null(exception);

        var frame = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Surface);
        var rHat = r.Normalized;

        Assert.Equal(rHat.X, frame.Up.X, precision: 9);
        Assert.Equal(rHat.Y, frame.Up.Y, precision: 9);
        Assert.Equal(rHat.Z, frame.Up.Z, precision: 9);
    }

    [Fact]
    public void Degenerate_radial_trajectory_does_not_throw_and_falls_back_to_surface()
    {
        var r = new Vec3(1e7, 0, 0);
        var v = new Vec3(1000, 0, 0); // parallel to r: |r x v| == 0

        var exception = Record.Exception(() =>
            NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Orbit));

        Assert.Null(exception);

        var frame = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Orbit);
        var rHat = r.Normalized;

        // Falls back to the surface frame: up == radial-out.
        Assert.Equal(rHat.X, frame.Up.X, precision: 9);
        Assert.Equal(rHat.Y, frame.Up.Y, precision: 9);
        Assert.Equal(rHat.Z, frame.Up.Z, precision: 9);
    }

    [Fact]
    public void Auto_view_mode_does_not_throw_and_behaves_like_surface()
    {
        var r = new Vec3(6.371e6, 1e5, 2e5);
        var v = new Vec3(50, 100, 10);

        var exception = Record.Exception(() =>
            NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Auto));
        Assert.Null(exception);

        var auto = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Auto);
        var surface = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Surface);

        Assert.Equal(surface.Up.X, auto.Up.X, precision: 12);
        Assert.Equal(surface.Up.Y, auto.Up.Y, precision: 12);
        Assert.Equal(surface.Up.Z, auto.Up.Z, precision: 12);
        Assert.Equal(surface.Forward.X, auto.Forward.X, precision: 12);
        Assert.Equal(surface.Forward.Y, auto.Forward.Y, precision: 12);
        Assert.Equal(surface.Forward.Z, auto.Forward.Z, precision: 12);
    }

    [Fact]
    public void Docking_matches_orbit_frame_in_this_block()
    {
        var r = new Vec3(7e6, 1e5, 3e5);
        var v = new Vec3(-200, 7300, 150);

        var orbit = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Orbit);
        var docking = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Docking);

        Assert.Equal(orbit.Up.X, docking.Up.X, precision: 12);
        Assert.Equal(orbit.Up.Y, docking.Up.Y, precision: 12);
        Assert.Equal(orbit.Up.Z, docking.Up.Z, precision: 12);
        Assert.Equal(orbit.Forward.X, docking.Forward.X, precision: 12);
        Assert.Equal(orbit.Forward.Y, docking.Forward.Y, precision: 12);
        Assert.Equal(orbit.Forward.Z, docking.Forward.Z, precision: 12);
        Assert.Null(docking.TargetDirection);
    }

    [Theory]
    [InlineData(FlightViewMode.Surface)]
    [InlineData(FlightViewMode.Orbit)]
    [InlineData(FlightViewMode.Docking)]
    [InlineData(FlightViewMode.Auto)]
    public void All_marker_vectors_are_unit_length_and_frame_is_orthonormal(FlightViewMode mode)
    {
        var r = new Vec3(6.9e6, 1.2e6, 4e5);
        var v = new Vec3(-300, 7200, 250);

        var frame = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: mode);

        AssertUnitLength(frame.Right, nameof(frame.Right));
        AssertUnitLength(frame.Up, nameof(frame.Up));
        AssertUnitLength(frame.Forward, nameof(frame.Forward));
        AssertUnitLength(frame.Prograde, nameof(frame.Prograde));
        AssertUnitLength(frame.Retrograde, nameof(frame.Retrograde));
        AssertUnitLength(frame.RadialOut, nameof(frame.RadialOut));
        AssertUnitLength(frame.RadialIn, nameof(frame.RadialIn));
        AssertUnitLength(frame.Normal, nameof(frame.Normal));
        AssertUnitLength(frame.AntiNormal, nameof(frame.AntiNormal));
        AssertUnitLength(frame.VesselForward, nameof(frame.VesselForward));

        AssertNearZero(Vec3.Dot(frame.Right, frame.Up), "Right . Up");
        AssertNearZero(Vec3.Dot(frame.Right, frame.Forward), "Right . Forward");
        AssertNearZero(Vec3.Dot(frame.Up, frame.Forward), "Up . Forward");

        // Plan 059: right = Forward x Up (east), forward re-derived as Up x Right.
        // This gives a left-handed triad: Right x Up == -Forward (heading 90° = east).
        var cross = Vec3.Cross(frame.Right, frame.Up);
        Assert.Equal(-frame.Forward.X, cross.X, precision: 9);
        Assert.Equal(-frame.Forward.Y, cross.Y, precision: 9);
        Assert.Equal(-frame.Forward.Z, cross.Z, precision: 9);

        Assert.Null(frame.TargetDirection);
        Assert.Null(frame.ManoeuvreDirection);
    }

    [Fact]
    public void Retrograde_radial_in_and_anti_normal_are_exact_negations()
    {
        var r = new Vec3(7e6, 5e5, 1e5);
        var v = new Vec3(-100, 7400, 80);

        var frame = NavReference.Compute(r, v, vesselOrientation: Quat.Identity, viewMode: FlightViewMode.Orbit);

        Assert.Equal(-frame.Prograde.X, frame.Retrograde.X, precision: 12);
        Assert.Equal(-frame.Prograde.Y, frame.Retrograde.Y, precision: 12);
        Assert.Equal(-frame.Prograde.Z, frame.Retrograde.Z, precision: 12);

        Assert.Equal(-frame.RadialOut.X, frame.RadialIn.X, precision: 12);
        Assert.Equal(-frame.RadialOut.Y, frame.RadialIn.Y, precision: 12);
        Assert.Equal(-frame.RadialOut.Z, frame.RadialIn.Z, precision: 12);

        Assert.Equal(-frame.Normal.X, frame.AntiNormal.X, precision: 12);
        Assert.Equal(-frame.Normal.Y, frame.AntiNormal.Y, precision: 12);
        Assert.Equal(-frame.Normal.Z, frame.AntiNormal.Z, precision: 12);
    }
}
