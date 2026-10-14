// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class FlightSessionTests
{
    private const int ParentId = 1;
    private const int ChildId = 2;
    private const double MuParent = 1e14;
    private const double MuChild = 1e12;
    private const double SoiChild = 5e6;

    private static readonly BodyRecord Parent = new(ParentId, MuParent, 5e9, null, EquatorialRadius: 6e6);
    private static readonly BodyRecord Child = new(ChildId, MuChild, SoiChild, ParentId, EquatorialRadius: 5e5);
    private static readonly BodyRecord[] Catalogue = [Parent, Child];
    private static readonly Vec3 ChildCentre = new(1e8, 0, 0);
    private static readonly Dictionary<int, Vec3> BodyPositions = new()
    {
        [ParentId] = Vec3.Zero,
        [ChildId] = ChildCentre,
    };

    [Fact]
    public void Physics_coast_handoff_to_rails()
    {
        const double a = 2e7;
        var rails = new RailsVessel(ParentId, new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId), 0);
        var policy = new HandoffPolicy(
            PhysicsToRailsMaxExtraAccel: 1e-6,
            CoastStepsRequired: 1,
            MinAltitudeForRails: 0);
        var session = FlightSession.FromRails(rails, policy).EnterPhysics(Catalogue);

        Assert.Equal(FlightMode.Physics, session.Mode);

        var T = TwoBody.Period(MuParent, a);
        var dt = T / 100.0;
        // One physics step with zero thrust → coast → handoff
        session = session.Advance(dt, maxStep: dt, Catalogue, BodyPositions, extraAcceleration: Vec3.Zero);

        Assert.Equal(FlightMode.Rails, session.Mode);
        Assert.NotNull(session.Rails);
        Assert.True(double.IsFinite(session.Rails!.Elements.SemiMajorAxis));
        Assert.True(session.Rails.Elements.Eccentricity < 0.01);

        // Continue on rails
        session = session.Advance(T / 4, maxStep: T / 20, Catalogue, BodyPositions);
        Assert.Equal(FlightMode.Rails, session.Mode);
        Assert.Equal(a, session.Rails!.RelativeState(MuParent).Position.Magnitude, precision: 0);
    }

    [Fact]
    public void Rails_enter_physics_thrust_stays_physics_then_coast_returns()
    {
        const double a = 2e7;
        var rails = new RailsVessel(ParentId, new OrbitalElements(a, 0, 0, 0, 0, 0, 0, ParentId), 0);
        var session = FlightSession.FromRails(rails, HandoffPolicy.Default);

        var thrust = new Vec3(0, 0.2, 0);
        session = session.Advance(10, maxStep: 1, Catalogue, BodyPositions, extraAcceleration: thrust);
        Assert.Equal(FlightMode.Physics, session.Mode);

        // Still thrusting → remain physics
        session = session.Advance(5, maxStep: 1, Catalogue, BodyPositions, extraAcceleration: thrust);
        Assert.Equal(FlightMode.Physics, session.Mode);

        // Coast → handoff to rails
        session = session.Advance(5, maxStep: 1, Catalogue, BodyPositions, extraAcceleration: Vec3.Zero);
        Assert.Equal(FlightMode.Rails, session.Mode);
        Assert.True(session.Rails!.Elements.SemiMajorAxis > a * 0.9);
    }

    [Fact]
    public void Physics_coast_near_child_can_change_dominant()
    {
        // Same geometry as rails SOI cross: ellipse apo outside → integrate toward peri inside child SOI
        const double rp = 9.9e7;
        const double ra = 1.5e8;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        var el = new OrbitalElements(a, e, 0, 0, 0, MeanAnomaly: System.Math.PI, Epoch: 0, BodyRefId: ParentId);
        var rails = new RailsVessel(ParentId, el, 0);
        var session = FlightSession.FromRails(rails, new HandoffPolicy(1e-6, CoastStepsRequired: 1000, 0))
            .EnterPhysics(Catalogue);

        // Prevent handoff (high CoastStepsRequired) so we stay in physics through SOI
        var T = TwoBody.Period(MuParent, a);
        var half = T / 2.0;
        session = session.Advance(
            half,
            maxStep: half / 80.0,
            Catalogue,
            BodyPositions,
            extraAcceleration: Vec3.Zero,
            tryRailsHandoffWhenCoasting: false);

        Assert.Equal(FlightMode.Physics, session.Mode);
        Assert.Equal(ChildId, session.DominantBodyId);
    }

    [Fact]
    public void Enter_physics_preserves_position()
    {
        const double a = 2e7;
        var rails = new RailsVessel(ParentId, new OrbitalElements(a, 0.05, 0.2, 0.1, 0.3, 0.5, 0, ParentId), 0);
        var r0 = rails.RelativeState(MuParent).Position;
        var session = FlightSession.FromRails(rails).EnterPhysics(Catalogue);
        AssertRelativeClose(r0, session.ActivePhysics!.Value.Position, 1e-12);
    }

    private static void AssertRelativeClose(Vec3 expected, Vec3 actual, double relTol)
    {
        var scale = System.Math.Max(expected.Magnitude, 1.0);
        var err = (actual - expected).Magnitude / scale;
        Assert.True(err <= relTol, $"rel err {err:E4}");
    }
}
