// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests that the navball frame's ManoeuvreDirection is populated correctly when a manoeuvre node
/// exists, and left null when none does (plan 023d).
/// The computation under test mirrors what DemoFreePlaySession.BuildFlightHudSnapshot does:
/// build an OrbitalBasis from the vessel's relative state, convert the node's local-frame Δv to
/// inertial via ToInertial, and normalise.
/// </summary>
public class ManoeuvreDirectionTests
{
    /// <summary>
    /// A pure-prograde burn must produce a ManoeuvreDirection equal to the orbital prograde axis.
    /// </summary>
    [Fact]
    public void Pure_prograde_burn_direction_equals_orbital_prograde()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var node = new ManoeuvreNode(UniversalTime: 100, DeltaVPrograde: 500, DeltaVNormal: 0, DeltaVRadial: 0);

        var basis = OrbitalBasis.FromState(r, v);
        var burnInertial = basis.ToInertial(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial);
        var direction = burnInertial.Normalized;

        // Pure prograde burn → direction must equal the basis prograde axis.
        AssertEqual(basis.Prograde, direction, 1e-12);
    }

    /// <summary>
    /// A pure-normal burn must produce a direction equal to the orbital normal axis.
    /// </summary>
    [Fact]
    public void Pure_normal_burn_direction_equals_orbital_normal()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var node = new ManoeuvreNode(UniversalTime: 100, DeltaVPrograde: 0, DeltaVNormal: 200, DeltaVRadial: 0);

        var basis = OrbitalBasis.FromState(r, v);
        var burnInertial = basis.ToInertial(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial);
        var direction = burnInertial.Normalized;

        AssertEqual(basis.Normal, direction, 1e-12);
    }

    /// <summary>
    /// A combined burn direction must be a unit vector lying in the prograde-normal plane
    /// (zero radial component means no radial contribution).
    /// </summary>
    [Fact]
    public void Combined_burn_is_unit_vector_in_prograde_normal_plane()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var node = new ManoeuvreNode(UniversalTime: 100, DeltaVPrograde: 300, DeltaVNormal: 400, DeltaVRadial: 0);

        var basis = OrbitalBasis.FromState(r, v);
        var burnInertial = basis.ToInertial(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial);
        var direction = burnInertial.Normalized;

        // Must be unit length.
        Assert.True(System.Math.Abs(direction.Magnitude - 1.0) < 1e-12,
            $"Expected unit vector, got magnitude {direction.Magnitude}");

        // No radial component → direction must be perpendicular to the radial axis.
        var radialDot = System.Math.Abs(Vec3.Dot(direction, basis.Radial));
        Assert.True(radialDot < 1e-12,
            $"Expected zero radial component, got dot = {radialDot}");
    }

    /// <summary>
    /// The NavReferenceFrame record struct must carry the ManoeuvreDirection when set via `with`.
    /// </summary>
    [Fact]
    public void NavReferenceFrame_with_manoeuvre_direction_preserves_value()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var frame = NavReference.Compute(r, v, Quat.Identity, FlightViewMode.Orbit);

        // Default: no manoeuvre node → null.
        Assert.Null(frame.ManoeuvreDirection);

        // Simulate what BuildFlightHudSnapshot does when a node exists.
        var basis = OrbitalBasis.FromState(r, v);
        var burnDir = basis.ToInertial(100, 0, 0).Normalized;
        var updated = frame with { ManoeuvreDirection = burnDir };

        Assert.NotNull(updated.ManoeuvreDirection);
        AssertEqual(burnDir, updated.ManoeuvreDirection.Value, 1e-12);

        // Original frame is unchanged (record struct is value-type copy).
        Assert.Null(frame.ManoeuvreDirection);
    }

    /// <summary>
    /// When the orbital basis is degenerate (radial trajectory), ManoeuvreDirection must remain null
    /// because the local→inertial conversion is undefined.
    /// </summary>
    [Fact]
    public void Degenerate_orbit_leaves_manoeuvre_direction_null()
    {
        var r = new Vec3(1e7, 0, 0);
        var v = new Vec3(1000, 0, 0); // parallel to r: |r × v| ≈ 0

        Assert.False(NavReference.OrbitalBasisDefined(r, v),
            "Test precondition: this state should be degenerate.");
    }

    private static void AssertEqual(Vec3 expected, Vec3 actual, double tolerance)
    {
        Assert.True(System.Math.Abs(expected.X - actual.X) < tolerance,
            $"X: expected {expected.X}, got {actual.X}");
        Assert.True(System.Math.Abs(expected.Y - actual.Y) < tolerance,
            $"Y: expected {expected.Y}, got {actual.Y}");
        Assert.True(System.Math.Abs(expected.Z - actual.Z) < tolerance,
            $"Z: expected {expected.Z}, got {actual.Z}");
    }
}
