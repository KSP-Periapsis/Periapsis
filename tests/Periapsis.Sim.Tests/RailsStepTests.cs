// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Rails step tests. Child body fixed in parent-inertial (zero velocity), same as SOI fixture.
/// Synthetic μ only — not stock.
/// </summary>
public class RailsStepTests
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
    public void Ellipse_quarter_period_on_parent_keeps_radius()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 0);
        var T = TwoBody.Period(MuParent, a);

        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, T / 4.0);

        Assert.Equal(ParentId, stepped.DominantBodyId);
        Assert.Equal(T / 4.0, stepped.UniversalTime, precision: 6);
        var rel = stepped.RelativeState(MuParent);
        Assert.Equal(a, rel.Position.Magnitude, precision: 3);
    }

    [Fact]
    public void Orbit_text_factory_then_rails_step()
    {
        var text = """
            ORBIT
            {
            	SMA = 25000000
            	ECC = 0.01
            	INC = 0
            	LPE = 0
            	LAN = 0
            	MNA = 0
            	EPH = 0
            	REF = 1
            }
            """;
        var vessel = RailsVessel.FromOrbitText(text, Catalogue, name: "test");
        Assert.Equal(ParentId, vessel.DominantBodyId);
        Assert.Equal("test", vessel.Name);

        var T = TwoBody.Period(MuParent, vessel.Elements.SemiMajorAxis);
        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, T / 8.0);
        Assert.Equal(ParentId, stepped.DominantBodyId);
        Assert.True(stepped.RelativeState(MuParent).Position.Magnitude > 0);
    }

    [Fact]
    public void Cross_into_child_soi_changes_dominant_inertial_continuous()
    {
        // Parent-centred ellipse: periapsis on +X just inside child SOI, apoapsis far on −X (outside).
        // Child fixed at (1e8, 0, 0), R_SOI = 5e6 → inside when |r − child| < 5e6.
        const double rp = 9.9e7;  // dist to child = 1e6 < SOI
        const double ra = 1.5e8;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);

        // Start at apoapsis (outside), one half-period step → periapsis (inside child SOI).
        var elStart = new OrbitalElements(a, e, 0, 0, 0, MeanAnomaly: System.Math.PI, Epoch: 0, BodyRefId: ParentId);
        var vessel0 = new RailsVessel(ParentId, elStart, 0);

        var s0 = vessel0.InertialState(MuParent, Vec3.Zero, Vec3.Zero);
        var dist0 = (s0.Position - ChildCentre).Magnitude;
        Assert.True(dist0 >= SoiChild, $"start should be outside SOI, dist={dist0}");
        Assert.Equal(ParentId, SphereOfInfluence.SelectDominant(Catalogue, s0.Position, BodyPositions));

        var dt = TwoBody.Period(MuParent, a) / 2.0;
        var expectedInertial = TwoBody.StateFromElements(MuParent, elStart, dt);
        var dist1 = (expectedInertial.Position - ChildCentre).Magnitude;
        Assert.True(dist1 < SoiChild, $"target state should be inside SOI, dist={dist1}");

        var entered = RailsPropagator.Step(vessel0, Catalogue, BodyPositions, dt);
        Assert.Equal(ChildId, entered.DominantBodyId);

        // Inertial continuity: reconstruct from child-relative elements
        var afterRel = entered.RelativeState(MuChild);
        var afterInertial = new StateVector(afterRel.Position + ChildCentre, afterRel.Velocity);
        AssertRelativeClose(expectedInertial.Position, afterInertial.Position, 1e-8);
        AssertRelativeClose(expectedInertial.Velocity, afterInertial.Velocity, 1e-8);

        Assert.True(double.IsFinite(entered.Elements.SemiMajorAxis));
        Assert.True(entered.Elements.Eccentricity >= 0);
        Assert.Equal(ChildId, entered.Elements.BodyRefId);
    }

    [Fact]
    public void Hyperbola_about_parent_rails_step_smoke()
    {
        const double e = 1.5;
        const double rp = 3e7;
        var a = rp / (1.0 - e); // negative
        var el = new OrbitalElements(a, e, 0.2, 0.1, 0.3, MeanAnomaly: 0, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var r0 = vessel.RelativeState(MuParent).Position.Magnitude;
        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, deltaTime: 5000.0);

        Assert.Equal(5000.0, stepped.UniversalTime, precision: 6);
        Assert.True(double.IsFinite(stepped.Elements.SemiMajorAxis));
        Assert.True(double.IsFinite(stepped.Elements.MeanAnomaly));

        // If still on parent, radius should grow after periapsis on the escape branch
        if (stepped.DominantBodyId == ParentId)
        {
            Assert.True(stepped.RelativeState(MuParent).Position.Magnitude > r0 * 0.99);
        }
    }

    [Fact]
    public void Zero_dt_preserves_state()
    {
        var el = new OrbitalElements(2e7, 0.05, 0.1, 0.2, 0.3, 0.4, 10, ParentId);
        var vessel = new RailsVessel(ParentId, el, 10);
        var s0 = vessel.InertialState(MuParent, Vec3.Zero, Vec3.Zero);
        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, 0);
        var s1 = stepped.InertialState(MuParent, Vec3.Zero, Vec3.Zero);
        // Dominant still parent; epoch may re-normalize
        Assert.Equal(ParentId, stepped.DominantBodyId);
        AssertRelativeClose(s0.Position, s1.Position, 1e-9);
        AssertRelativeClose(s0.Velocity, s1.Velocity, 1e-9);
    }

    [Fact]
    public void Orbit_node_round_trip_through_vessel()
    {
        var text = """
            ORBIT
            {
            	SMA = 22000000
            	ECC = 0.02
            	INC = 5
            	LPE = 10
            	LAN = 15
            	MNA = 0.3
            	EPH = 100
            	REF = 1
            }
            """;
        var v = RailsVessel.FromOrbitText(text, Catalogue);
        var node = v.ToOrbitNode();
        var el = OrbitConfigMap.FromNode(node);
        Assert.Equal(v.Elements.SemiMajorAxis, el.SemiMajorAxis, precision: 3);
        Assert.Equal(v.Elements.InclinationDegrees, el.InclinationDegrees, precision: 8);
        Assert.Equal(v.DominantBodyId, el.BodyRefId);
    }

    [Fact]
    public void Skip_path_preserves_elements_bit_identical_when_dominant_body_unchanged()
    {
        var el = new OrbitalElements(2e7, 0.3, 0.1, 0.5, 0.7, 1.2, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 0);

        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, deltaTime: 60.0);

        Assert.Equal(ParentId, stepped.DominantBodyId);
        Assert.Equal(vessel.Elements.SemiMajorAxis, stepped.Elements.SemiMajorAxis);
        Assert.Equal(vessel.Elements.Eccentricity, stepped.Elements.Eccentricity);
        Assert.Equal(vessel.Elements.Inclination, stepped.Elements.Inclination);
        Assert.Equal(vessel.Elements.ArgumentOfPeriapsis, stepped.Elements.ArgumentOfPeriapsis);
        Assert.Equal(vessel.Elements.LongitudeOfAscendingNode, stepped.Elements.LongitudeOfAscendingNode);
        Assert.Equal(vessel.Elements.MeanAnomaly, stepped.Elements.MeanAnomaly);
        Assert.Equal(vessel.Elements.Epoch, stepped.Elements.Epoch);
        Assert.Equal(60.0, stepped.UniversalTime, precision: 9);
    }

    [Fact]
    public void Circular_orbit_no_omega_drift_over_many_ticks()
    {
        const double e = 1e-10;
        var el = new OrbitalElements(2e7, e, 0, 0, 0, 0, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 0);
        var originalOmega = vessel.Elements.ArgumentOfPeriapsis;

        var current = vessel;
        for (int i = 0; i < 2000; i++)
            current = RailsPropagator.Step(current, Catalogue, BodyPositions, deltaTime: 60.0);

        Assert.Equal(originalOmega, current.Elements.ArgumentOfPeriapsis);
    }

    [Fact]
    public void Position_velocity_unaffected_on_circular_orbit()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 1e-10, 0, 0, 0, 0, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 0);
        var T = TwoBody.Period(MuParent, a);

        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, T / 4.0);
        var rel = stepped.RelativeState(MuParent);

        Assert.Equal(a, rel.Position.Magnitude, precision: 3);
        Assert.True(double.IsFinite(rel.Velocity.Magnitude));
    }

    [Fact]
    public void Position_velocity_unaffected_on_eccentric_orbit()
    {
        const double a = 2e7;
        const double e = 0.5;
        var el = new OrbitalElements(a, e, 0.1, 0.2, 0.3, 0.4, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 0);

        var expected = TwoBody.StateFromElements(MuParent, el, 60.0);
        var stepped = RailsPropagator.Step(vessel, Catalogue, BodyPositions, deltaTime: 60.0);
        var actual = stepped.RelativeState(MuParent);

        AssertRelativeClose(expected.Position, actual.Position, 1e-9);
        AssertRelativeClose(expected.Velocity, actual.Velocity, 1e-9);
    }

    private static void AssertRelativeClose(Vec3 expected, Vec3 actual, double relTol)
    {
        var scale = System.Math.Max(expected.Magnitude, 1.0);
        var err = (actual - expected).Magnitude / scale;
        Assert.True(err <= relTol,
            $"relative error {err:E4} > {relTol:E4}; expected {expected}, actual {actual}");
    }
}
