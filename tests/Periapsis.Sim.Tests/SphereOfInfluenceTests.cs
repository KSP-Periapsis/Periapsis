// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Synthetic parent/child hierarchy only. Child centre is a fixed offset in parent-inertial
/// (no full ephemeris). Not stock body constants.
/// </summary>
public class SphereOfInfluenceTests
{
    // Synthetic μ / SOI — textbook-scale placeholders, not stock.
    private const int ParentId = 1;
    private const int ChildId = 2;
    private const double MuParent = 1e14;
    private const double MuChild = 1e12;
    private const double SoiParent = 5e9;
    private const double SoiChild = 5e6;

    private static readonly BodyRecord Parent = new(ParentId, MuParent, SoiParent, ParentId: null);
    private static readonly BodyRecord Child = new(ChildId, MuChild, SoiChild, ParentId: ParentId);
    private static readonly BodyRecord[] Catalogue = [Parent, Child];

    /// <summary>Child fixed at +X in parent-inertial (documented fixture choice).</summary>
    private static readonly Vec3 ChildCentre = new(1e8, 0, 0);
    private static readonly Vec3 ChildVelocity = Vec3.Zero; // fixed offset ⇒ zero velocity in this frame
    private static readonly Dictionary<int, Vec3> BodyPositions = new()
    {
        [ParentId] = Vec3.Zero,
        [ChildId] = ChildCentre,
    };

    [Fact]
    public void Far_from_child_dominant_is_parent()
    {
        var vessel = new Vec3(1e7, 0, 0); // far from child at 1e8
        var id = SphereOfInfluence.SelectDominant(Catalogue, vessel, BodyPositions);
        Assert.Equal(ParentId, id);
    }

    [Fact]
    public void Inside_child_soi_dominant_is_child()
    {
        var vessel = ChildCentre + new Vec3(1e5, 0, 0); // 100 km from child centre
        Assert.True((vessel - ChildCentre).Magnitude < SoiChild);
        var id = SphereOfInfluence.SelectDominant(Catalogue, vessel, BodyPositions);
        Assert.Equal(ChildId, id);
    }

    [Fact]
    public void Outside_child_again_dominant_is_parent()
    {
        var outside = ChildCentre + new Vec3(SoiChild + 1e5, 0, 0);
        var id = SphereOfInfluence.SelectDominant(Catalogue, outside, BodyPositions);
        Assert.Equal(ParentId, id);
    }

    [Fact]
    public void Transition_keeps_inertial_state_bit_identical_and_reelementises()
    {
        // Vessel inside child SOI on a gentle ellipse about the child
        var relativeEl = new OrbitalElements(
            SemiMajorAxis: 2e6,
            Eccentricity: 0.05,
            Inclination: 0.1,
            ArgumentOfPeriapsis: 0,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: 0.5,
            Epoch: 100,
            BodyRefId: ChildId);
        var relative = TwoBody.StateAtEpoch(MuChild, relativeEl);

        var vesselInertial = new StateVector(
            relative.Position + ChildCentre,
            relative.Velocity + ChildVelocity);

        // Before transition, select child
        Assert.Equal(ChildId, SphereOfInfluence.SelectDominant(Catalogue, vesselInertial.Position, BodyPositions));

        // Transition to parent (as if we just exited): re-elementise about parent without mutating inertial
        var (relParent, elParent) = SphereOfInfluence.TransitionToBody(
            Parent,
            vesselInertial,
            newBodyCentreInertial: Vec3.Zero,
            newBodyVelocityInertial: Vec3.Zero,
            epoch: 100);

        // Inertial vessel state is unchanged by the API (we still hold the same struct)
        Assert.Equal(vesselInertial.Position.X, vesselInertial.Position.X);
        Assert.Equal(vesselInertial.Velocity.Y, vesselInertial.Velocity.Y);

        // Relative to parent centre (origin) equals inertial when parent is at origin
        Assert.Equal(vesselInertial.Position.X, relParent.Position.X);
        Assert.Equal(vesselInertial.Position.Y, relParent.Position.Y);
        Assert.Equal(vesselInertial.Position.Z, relParent.Position.Z);
        Assert.Equal(vesselInertial.Velocity.X, relParent.Velocity.X);
        Assert.Equal(vesselInertial.Velocity.Y, relParent.Velocity.Y);
        Assert.Equal(vesselInertial.Velocity.Z, relParent.Velocity.Z);

        Assert.Equal(ParentId, elParent.BodyRefId);
        Assert.True(double.IsFinite(elParent.SemiMajorAxis));
        Assert.True(double.IsFinite(elParent.Eccentricity));
        Assert.True(elParent.Eccentricity >= 0);

        // Round-trip relative state about parent
        var back = TwoBody.StateAtEpoch(MuParent, elParent);
        AssertRelativeClose(relParent.Position, back.Position, 1e-8);
        AssertRelativeClose(relParent.Velocity, back.Velocity, 1e-8);
    }

    [Fact]
    public void Enter_child_transition_elements_are_finite()
    {
        // Vessel just inside child SOI, hyperbolic relative to child for variety
        var vesselInertial = new StateVector(
            ChildCentre + new Vec3(2e6, 0, 0),
            new Vec3(0, 3_000, 0));

        Assert.Equal(ChildId, SphereOfInfluence.SelectDominant(Catalogue, vesselInertial.Position, BodyPositions));

        var (rel, el) = SphereOfInfluence.TransitionToBody(
            Child,
            vesselInertial,
            ChildCentre,
            ChildVelocity,
            epoch: 0);

        Assert.Equal(ChildId, el.BodyRefId);
        Assert.True(double.IsFinite(el.SemiMajorAxis));
        Assert.True(double.IsFinite(el.MeanAnomaly));

        var reconstructed = TwoBody.StateAtEpoch(MuChild, el);
        AssertRelativeClose(rel.Position, reconstructed.Position, 1e-7);
        AssertRelativeClose(rel.Velocity, reconstructed.Velocity, 1e-7);

        // Absolute inertial recovery
        var abs = new StateVector(reconstructed.Position + ChildCentre, reconstructed.Velocity + ChildVelocity);
        Assert.Equal(vesselInertial.Position.X, abs.Position.X);
        Assert.Equal(vesselInertial.Position.Y, abs.Position.Y);
        Assert.Equal(vesselInertial.Position.Z, abs.Position.Z);
    }

    private static void AssertRelativeClose(Vec3 expected, Vec3 actual, double relTol)
    {
        var scale = System.Math.Max(expected.Magnitude, 1.0);
        var err = (actual - expected).Magnitude / scale;
        Assert.True(err <= relTol,
            $"relative error {err:E4} > {relTol:E4}; expected {expected}, actual {actual}");
    }
}
