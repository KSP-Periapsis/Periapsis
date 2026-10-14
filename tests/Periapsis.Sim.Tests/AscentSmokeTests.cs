// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Synthetic end-to-end composition smoke: powered ascent through exponential atmosphere,
/// booster jettison (bookkeeping), physics→rails handoff, one prograde periapsis-raise burn.
/// Numbers are design fixtures — not stock bodies or launch profiles.
/// </summary>
public class AscentSmokeTests
{
    // --- Documented fixtures ---
    private const int BodyId = 1;
    private const double Mu = 1e14;        // m³/s²
    private const double R = 6_000_000;   // m body radius
    private const double HTop = 80_000;   // m atmosphere top
    private const double Rho0 = 0.8;      // kg/m³
    private const double ScaleH = 10_000; // m

    private const double DryCore = 1_200;    // kg after jettison
    private const double DryBooster = 400;   // kg dropped with empty tank 0
    private const double PropBooster = 800;  // kg tank 0
    private const double PropUpper = 4_500;  // kg tank 1
    private const double Isp = 320;          // s
    private const double MDot = 45;          // kg/s
    private const double Cd = 0.25;
    private const double Area = 1.5;         // m²

    private const double PeakAltFractionOfTop = 0.5;
    private const double UtBudget = 900.0;   // s

    [Fact]
    public void Synthetic_ascent_handoff_and_circularise_above_atmosphere()
    {
        var body = new BodyRecord(BodyId, Mu, SphereOfInfluenceRadius: 1e12, ParentId: null, EquatorialRadius: R);
        var bodies = new[] { body };
        var positions = new Dictionary<int, Vec3> { [BodyId] = Vec3.Zero };

        var atm = AtmosphereSource.FromExponential(ExponentialAtmosphere.Create(Rho0, ScaleH, HTop, R));
        var aero = AeroProfile.Create(Cd, Area);
        var lf = new ResourceDefinition("LF", DensityKgPerUnit: 1.0);
        var inv = new ResourceInventory(
            DryCore + DryBooster,
            new[]
            {
                new ResourceTank(lf, PropBooster, PropBooster),
                new ResourceTank(lf, PropUpper, PropUpper),
            });
        var mass0 = inv.TotalMassKg;

        // Fixed loft direction at +X surface point: modest radial + mostly horizontal
        var thrustDir = new Vec3(0.28, 0.96, 0).Normalized;
        var thruster = new SimpleThruster("LF", Isp, MDot, thrustDir);

        var state = new PhysicsState(
            BodyId,
            Position: new Vec3(R + 100, 0, 0),
            Velocity: new Vec3(50, 200, 0),
            UniversalTime: 0,
            Mass: inv.TotalMassKg);

        double peakAlt = 0;
        var jettisoned = false;
        const double dt = 0.25;

        // --- 1) Powered ascent (physics + drag) ---
        while (state.UniversalTime < UtBudget)
        {
            var alt = state.Position.Magnitude - R;
            peakAlt = System.Math.Max(peakAlt, alt);

            if (!jettisoned && inv.Tanks.Count == 2 && inv.Tanks[0].Amount <= 1e-6)
            {
                inv = inv.Jettison(DryBooster, tankIndicesToRemove: new[] { 0 });
                jettisoned = true;
                state = state with { Mass = inv.TotalMassKg };
            }

            var propLeft = inv.PropellantMass("LF");
            // Fire until propellant gone or well above atmosphere
            var firing = propLeft > 1e-6 && alt < HTop * 1.8;

            (state, inv, _) = PoweredPhysics.Step(
                state, inv, Mu, dt, thruster, firing, atm, aero);

            alt = state.Position.Magnitude - R;
            peakAlt = System.Math.Max(peakAlt, alt);

            // Burnout above atmosphere → exit burn loop to coast/handoff
            if (inv.PropellantMass("LF") <= 1e-6 && alt > HTop)
                break;
            // Or coasting high with remaining prop intentionally stopped
            if (!firing && alt > HTop)
                break;
        }

        Assert.True(peakAlt > PeakAltFractionOfTop * HTop,
            $"peak altitude {peakAlt:F0} m should exceed {PeakAltFractionOfTop * HTop:F0} m (h_top={HTop})");
        Assert.True(jettisoned, "expected booster jettison after first tank empty");
        Assert.Equal(DryCore, inv.DryMassKg, precision: 6);
        Assert.True(inv.TotalMassKg < mass0 - 1.0, "mass should fall from propellant + staging");

        // --- 2) Coast above atmosphere until handoff policy (a_extra≈0, h>h_top) ---
        var policy = new HandoffPolicy(
            PhysicsToRailsMaxExtraAccel: 1e-6,
            CoastStepsRequired: 1,
            MinAltitudeForRails: HTop);

        // Ensure we're above top; if still low, continue coasting (no thrust)
        for (var i = 0; i < 200 && state.Position.Magnitude - R <= HTop; i++)
            (state, inv, _) = PoweredPhysics.Step(state, inv, Mu, dt, thruster, firing: false, atm, aero);

        var altCoast = state.Position.Magnitude - R;
        Assert.True(altCoast > HTop, $"need above atmosphere for rails handoff; h={altCoast:F0}");

        // Density above top is 0 → drag 0; one coast step then ToRails
        (state, inv, var aExtra) = PoweredPhysics.Step(
            state, inv, Mu, dt, thruster, firing: false, atm, aero);
        Assert.True(policy.IsCoasting(aExtra.Magnitude), $"expected coast a_extra≈0, got {aExtra.Magnitude}");

        var vessel = state.ToRails(Mu);
        // FlightSession handoff path smoke: session from rails-equivalent and stay on rails
        var session = FlightSession.FromRails(vessel, policy);
        Assert.Equal(FlightMode.Rails, session.Mode);

        // --- 3) One impulsive burn: circularise at current r (pe = ap = r > R+h_top) ---
        {
            var rel = vessel.RelativeState(Mu);
            var rVec = rel.Position;
            var r = rVec.Magnitude;
            Assert.True(r > R + HTop, $"circularise altitude r-R={r - R:F0} must exceed h_top");

            var radial = rVec.Normalized;
            // Horizontal direction: current velocity minus radial, else body-equatorial perpendicular
            var vHoriz = rel.Velocity - radial * Vec3.Dot(rel.Velocity, radial);
            if (vHoriz.SqrMagnitude < 1.0)
                vHoriz = new Vec3(-radial.Y, radial.X, 0);
            vHoriz = vHoriz.Normalized;

            var vCirc = System.Math.Sqrt(Mu / r);
            var vDesired = vHoriz * vCirc;
            var dvInertial = vDesired - rel.Velocity;

            vessel = RailsPropagator.ApplyImpulsiveDeltaV(
                vessel, bodies, positions, dvInertial);
        }

        var peAlt = PeriapsisAltitude(vessel.Elements);
        var situation = OrbitSituationClassifier.Classify(vessel.Elements);

        Assert.Equal(OrbitSituation.BoundEllipse, situation);
        Assert.True(peAlt > HTop,
            $"periapsis altitude {peAlt:F0} m must be > atmosphere top {HTop} m");
        Assert.True(vessel.Elements.SemiMajorAxis > R);
        Assert.True(vessel.Elements.Eccentricity >= 0 && vessel.Elements.Eccentricity < 0.05,
            $"after circularise expect near-circular e, got {vessel.Elements.Eccentricity}");

        session = FlightSession.FromRails(vessel, policy);
        Assert.Equal(FlightMode.Rails, session.Mode);
    }

    private static double PeriapsisAltitude(OrbitalElements el) =>
        TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity) - R;
}
