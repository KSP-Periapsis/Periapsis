// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Multi-step rails. Child fixed in parent-inertial. Synthetic μ only.
/// </summary>
public class PropagateRailsTests
{
    private const int ParentId = 1;
    private const int ChildId = 2;
    private const double MuParent = 1e14;
    private const double MuChild = 1e12;
    private const double SoiParent = 5e9;
    private const double SoiChild = 5e6;

    private static readonly BodyRecord Parent = new(ParentId, MuParent, SoiParent, ParentId: null);
    private static readonly BodyRecord Child = new(ChildId, MuChild, SoiChild, ParentId: ParentId);
    private static readonly BodyRecord[] Catalogue = [Parent, Child];

    private static readonly Vec3 ChildCentre = new(1e8, 0, 0);
    private static readonly Dictionary<int, Vec3> BodyPositions = new()
    {
        [ParentId] = Vec3.Zero,
        [ChildId] = ChildCentre,
    };

    [Fact]
    public void Many_small_steps_match_one_large_step_quarter_period()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0.1, 0, 0.2, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);
        var T = TwoBody.Period(MuParent, a);
        var tEnd = T / 4.0;

        var oneShot = RailsPropagator.Step(vessel, Catalogue, BodyPositions, tEnd);
        var multi = RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, tEnd, maxStep: tEnd / 20.0);

        Assert.Equal(oneShot.DominantBodyId, multi.DominantBodyId);
        Assert.Equal(oneShot.UniversalTime, multi.UniversalTime, precision: 9);

        var p1 = oneShot.RelativeState(MuParent).Position;
        var p2 = multi.RelativeState(MuParent).Position;
        AssertRelativeClose(p1, p2, 1e-6);
        AssertRelativeClose(
            oneShot.RelativeState(MuParent).Velocity,
            multi.RelativeState(MuParent).Velocity,
            1e-6);
    }

    [Fact]
    public void Soi_cross_mid_interval_with_small_max_step()
    {
        // Same geometry as single-step SOI cross: apo → peri half-period into child SOI.
        const double rp = 9.9e7;
        const double ra = 1.5e8;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        var el = new OrbitalElements(a, e, 0, 0, 0, MeanAnomaly: System.Math.PI, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var s0 = vessel.InertialState(MuParent, Vec3.Zero, Vec3.Zero);
        Assert.True((s0.Position - ChildCentre).Magnitude >= SoiChild);

        var tEnd = TwoBody.Period(MuParent, a) / 2.0;
        var maxStep = tEnd / 40.0;
        var end = RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, tEnd, maxStep);

        Assert.Equal(ChildId, end.DominantBodyId);
        Assert.Equal(tEnd, end.UniversalTime, precision: 6);

        // Inertial continuous vs pure two-body on parent to tEnd, then rebind
        var expected = TwoBody.StateFromElements(MuParent, el, tEnd);
        var afterRel = end.RelativeState(MuChild);
        var afterInertial = afterRel.Position + ChildCentre;
        AssertRelativeClose(expected.Position, afterInertial, 1e-6);
    }

    [Fact]
    public void Zero_duration_is_noop()
    {
        var el = new OrbitalElements(2e7, 0.05, 0.1, 0.2, 0.3, 0.4, 10, ParentId);
        var vessel = new RailsVessel(ParentId, el, 10);
        var same = RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, timeEnd: 10, maxStep: 1.0);
        Assert.Same(vessel, same);
    }

    [Fact]
    public void Rejects_non_positive_max_step()
    {
        var vessel = new RailsVessel(ParentId, new OrbitalElements(2e7, 0, 0, 0, 0, 0, 0, ParentId), 0);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, timeEnd: 10, maxStep: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, timeEnd: 10, maxStep: -1));
    }

    [Fact]
    public void Rejects_time_end_before_ut()
    {
        var vessel = new RailsVessel(ParentId, new OrbitalElements(2e7, 0, 0, 0, 0, 0, 0, ParentId), 100);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RailsPropagator.Propagate(vessel, Catalogue, BodyPositions, timeEnd: 50, maxStep: 1));
    }

    private static void AssertRelativeClose(Vec3 expected, Vec3 actual, double relTol)
    {
        var scale = System.Math.Max(expected.Magnitude, 1.0);
        var err = (actual - expected).Magnitude / scale;
        Assert.True(err <= relTol,
            $"relative error {err:E4} > {relTol:E4}; expected {expected}, actual {actual}");
    }
}
