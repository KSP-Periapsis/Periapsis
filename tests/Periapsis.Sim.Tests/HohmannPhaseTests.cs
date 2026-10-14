// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class HohmannPhaseTests
{
    private const double Mu = 1e14;
    private const int BodyId = 1;
    private static readonly BodyRecord Body = new(BodyId, Mu, 5e9, null);
    private static readonly BodyRecord[] Catalogue = [Body];
    private static readonly Dictionary<int, Vec3> Positions = new() { [BodyId] = Vec3.Zero };

    [Fact]
    public void Lead_angle_r2_double_r1_matches_textbook()
    {
        const double r1 = 1e7;
        const double r2 = 2e7;
        var phi = HohmannPhase.RequiredLeadAngle(r1, r2);

        var aT = 0.5 * (r1 + r2);
        var expected = System.Math.PI * (1.0 - System.Math.Pow(aT / r2, 1.5));
        // WrapPi of expected (should already be in (0, π))
        Assert.Equal(expected, phi, precision: 12);

        // Sanity: between 0 and π for outward
        Assert.True(phi > 0 && phi < System.Math.PI);
    }

    [Fact]
    public void Already_at_correct_phase_wait_is_zero()
    {
        const double r1 = 1e7;
        const double r2 = 2e7;
        var phi = HohmannPhase.RequiredLeadAngle(r1, r2);
        // Chaser at ν=0, target at ν=φ
        var chaser = new OrbitalElements(r1, 0, 0, 0, 0, MeanAnomaly: 0, Epoch: 0, BodyRefId: BodyId);
        var dt = HohmannPhase.TimeToHohmannPhase(chaser, targetTrueAnomaly: phi, Mu, r2);
        Assert.Equal(0, dt, precision: 9);
    }

    [Fact]
    public void Ninety_degrees_off_wait_then_phase_matches()
    {
        const double r1 = 1.5e7;
        const double r2 = 3e7;
        var phiReq = HohmannPhase.RequiredLeadAngle(r1, r2);
        var chaser = new OrbitalElements(r1, 0, 0, 0, 0, MeanAnomaly: 0, Epoch: 0, BodyRefId: BodyId);
        // Target 90° off from required (required is φ, set to φ + π/2)
        var nu2 = phiReq + System.Math.PI / 2;
        var dt = HohmannPhase.TimeToHohmannPhase(chaser, nu2, Mu, r2);
        Assert.True(dt > 0);

        var n1 = TwoBody.MeanMotion(Mu, r1);
        var n2 = TwoBody.MeanMotion(Mu, r2);
        var nu1T = n1 * dt; // started at 0
        var nu2T = nu2 + n2 * dt;
        var phase = RelativePhase.PhaseAngle(nu1T, nu2T);
        var err = System.Math.Abs(OrbitalMathWrapPi(phase - phiReq));
        Assert.True(err < 1e-8, $"phase error {err}; got {phase}, want {phiReq}");
    }

    [Fact]
    public void Wait_then_execute_hohmann_reaches_near_circular_r2()
    {
        const double r1 = 2e7;
        const double r2 = 4e7;
        var phiReq = HohmannPhase.RequiredLeadAngle(r1, r2);

        // Start with wrong phase: target anomaly = 0, chaser at 0 → phase 0 ≠ φ
        var chaser = new RailsVessel(
            BodyId,
            new OrbitalElements(r1, 0, 0, 0, 0, 0, 0, BodyId),
            0);
        var nu2_0 = 0.0;
        var dt = HohmannPhase.TimeToHohmannPhase(chaser.Elements, nu2_0, Mu, r2);
        Assert.True(dt > 0);

        // Propagate chaser to departure
        var maxStep = TwoBody.Period(Mu, r1) / 50.0;
        chaser = RailsPropagator.Propagate(chaser, Catalogue, Positions, chaser.UniversalTime + dt, maxStep);

        // After wait, phase should match (target advances with n2)
        var n2 = TwoBody.MeanMotion(Mu, r2);
        var nu2 = nu2_0 + n2 * dt;
        var st = chaser.RelativeState(Mu);
        var nu1State = System.Math.Atan2(st.Position.Y, st.Position.X);
        if (nu1State < 0) nu1State += 2 * System.Math.PI;
        var phase = RelativePhase.PhaseAngle(nu1State, nu2);
        Assert.True(System.Math.Abs(OrbitalMathWrapPi(phase - phiReq)) < 1e-4,
            $"phase after wait {phase} vs required {phiReq}");

        // Execute Hohmann from current chaser state
        chaser = HohmannPlanner.Execute(chaser, Catalogue, Positions, r2, maxStep);
        Assert.True(chaser.Elements.Eccentricity < 1e-3, $"e={chaser.Elements.Eccentricity}");
        var rFinal = chaser.RelativeState(Mu).Position.Magnitude;
        Assert.True(System.Math.Abs(rFinal - r2) / r2 < 1e-3, $"r={rFinal}, r2={r2}");
    }

    private static double OrbitalMathWrapPi(double a)
    {
        var twoPi = 2 * System.Math.PI;
        a %= twoPi;
        if (a > System.Math.PI) a -= twoPi;
        if (a <= -System.Math.PI) a += twoPi;
        return a;
    }
}
