// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class LocalDeltaVAndManoeuvreTests
{
    private const int ParentId = 1;
    private const double Mu = 1e14;
    private const double Soi = 5e9;

    private static readonly BodyRecord Parent = new(ParentId, Mu, Soi, ParentId: null);
    private static readonly BodyRecord[] Catalogue = [Parent];
    private static readonly Dictionary<int, Vec3> BodyPositions = new() { [ParentId] = Vec3.Zero };

    [Fact]
    public void Local_prograde_matches_inertial_prograde_burn()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);
        var state = vessel.RelativeState(Mu);
        const double dv = 200.0;

        var local = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, Catalogue, BodyPositions, deltaVPrograde: dv, 0, 0);
        var inertial = RailsPropagator.ApplyImpulsiveDeltaV(
            vessel, Catalogue, BodyPositions, state.Velocity.Normalized * dv);

        Assert.Equal(inertial.Elements.SemiMajorAxis, local.Elements.SemiMajorAxis, precision: 3);
        Assert.Equal(inertial.Elements.Eccentricity, local.Elements.Eccentricity, precision: 9);
        Assert.True(local.Elements.SemiMajorAxis > a);
    }

    [Fact]
    public void Pure_normal_burn_changes_inclination()
    {
        // Slightly inclined or equatorial: normal burn tilts the plane
        const double a = 2.5e7;
        var el = new OrbitalElements(a, 0.02, Inclination: 0.05, 0, 0, 0.3, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);
        var i0 = vessel.Elements.Inclination;

        var burned = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, Catalogue, BodyPositions, 0, deltaVNormal: 100, 0);

        Assert.NotEqual(i0, burned.Elements.Inclination);
        Assert.True(System.Math.Abs(burned.Elements.Inclination - i0) > 1e-6,
            $"inclination should change: was {i0}, now {burned.Elements.Inclination}");
        // Distinct from pure prograde of same magnitude (prograde leaves i nearly fixed on this fixture)
        var prograde = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, Catalogue, BodyPositions, 100, 0, 0);
        Assert.True(
            System.Math.Abs(burned.Elements.Inclination - prograde.Elements.Inclination) > 1e-6);
    }

    [Fact]
    public void Local_burn_keeps_position_and_ut()
    {
        var el = new OrbitalElements(2e7, 0.05, 0.1, 0.2, 0.3, 0.4, Epoch: 50, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 50);
        var r0 = vessel.RelativeState(Mu).Position;

        var burned = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, Catalogue, BodyPositions, 10, -5, 3);

        Assert.Equal(50, burned.UniversalTime);
        AssertRelativeClose(r0, burned.RelativeState(Mu).Position, 1e-12);
    }

    [Fact]
    public void Execute_future_prograde_node_raises_a_and_sets_ut()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);
        var T = TwoBody.Period(Mu, a);
        var nodeUt = T / 8.0;
        var node = new ManoeuvreNode(nodeUt, DeltaVPrograde: 150, 0, 0);

        var after = RailsPropagator.ExecuteManoeuvre(
            vessel, Catalogue, BodyPositions, node, maxStep: T / 100.0);

        Assert.Equal(nodeUt, after.UniversalTime, precision: 9);
        Assert.True(after.Elements.SemiMajorAxis > a);
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(after.Elements));
    }

    [Fact]
    public void Execute_node_at_current_ut_burns_only()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 100);
        var node = new ManoeuvreNode(100, DeltaVPrograde: 80, 0, 0);

        var after = RailsPropagator.ExecuteManoeuvre(
            vessel, Catalogue, BodyPositions, node, maxStep: 10);

        Assert.Equal(100, after.UniversalTime);
        Assert.True(after.Elements.SemiMajorAxis > a);
    }

    [Fact]
    public void Execute_past_node_throws()
    {
        var vessel = new RailsVessel(
            ParentId, new OrbitalElements(2e7, 0, 0, 0, 0, 0, 0, ParentId), 100);
        var node = new ManoeuvreNode(50, 10, 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RailsPropagator.ExecuteManoeuvre(vessel, Catalogue, BodyPositions, node, maxStep: 1));
    }

    [Fact]
    public void Two_sequential_nodes()
    {
        const double a = 2e7;
        var vessel = new RailsVessel(
            ParentId, new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId), 0);
        var T = TwoBody.Period(Mu, a);
        var n1 = new ManoeuvreNode(T / 10, DeltaVPrograde: 50, 0, 0);
        var n2 = new ManoeuvreNode(T / 5, DeltaVPrograde: 50, 0, 0);

        var mid = RailsPropagator.ExecuteManoeuvre(vessel, Catalogue, BodyPositions, n1, T / 50);
        var end = RailsPropagator.ExecuteManoeuvre(mid, Catalogue, BodyPositions, n2, T / 50);

        Assert.Equal(n2.UniversalTime, end.UniversalTime, precision: 9);
        Assert.True(end.Elements.SemiMajorAxis > mid.Elements.SemiMajorAxis);
        Assert.True(mid.Elements.SemiMajorAxis > a);
    }

    private static void AssertRelativeClose(Vec3 expected, Vec3 actual, double relTol)
    {
        var scale = System.Math.Max(expected.Magnitude, 1.0);
        var err = (actual - expected).Magnitude / scale;
        Assert.True(err <= relTol,
            $"relative error {err:E4} > {relTol:E4}; expected {expected}, actual {actual}");
    }
}
