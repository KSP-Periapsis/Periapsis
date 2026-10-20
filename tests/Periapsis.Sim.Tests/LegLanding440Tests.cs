// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 440: a lander on four landing legs (the LT-1 values from the install: travel 0.75 m, rated load 20 t, springRatio 30, damperRatio 2.2,
/// impactTolerance 150) touches down on the Mun at 2, 4 and 6 m/s. The spring and damper absorb the landing, and the break rule reads the peak load
/// after the suspension.
/// </summary>
public class LegLanding440Tests
{
    private const double MunGravity = 1.63;
    private const double LanderMassKg = 4000.0;
    private readonly ITestOutputHelper _output;

    public LegLanding440Tests(ITestOutputHelper output) => _output = output;

    private static WheelSpec Lt1() => new(
        "collider", 0.104, 30.0, 2.2, 0.75, 20.0, 0.0, 0.0, 0.0, false, WheelKind.Leg,
        StressTolerance: 99999999, ImpactTolerance: 150);

    /// <summary>Touches down at <paramref name="speed"/> and returns the peak load on any one leg in kilonewtons, whether the leg bottomed out, and whether the break rule fired.</summary>
    private (double PeakKilonewtons, bool BottomedOut, bool Broke) Land(double speed, double massKg = LanderMassKg)
    {
        var spec = Lt1();
        var elements = new List<ContactElement>();
        var anchors = new[] { new Vec3(1.5, -1.0, 1.5), new Vec3(-1.5, -1.0, 1.5), new Vec3(1.5, -1.0, -1.5), new Vec3(-1.5, -1.0, -1.5) };
        for (var i = 0; i < 4; i++)
            elements.Add(ContactElement.FromSpec("L" + i, spec, anchors[i], new Vec3(0, -1, 0), Vec3.UnitZ, massKg / 4));
        var probe = new PlaneGroundProbe(Vec3.Zero, Vec3.UnitY);
        var reach = 1.0 + spec.SuspensionDistanceMetres + spec.RadiusMetres;
        var state = new GroundContactState(new Vec3(0, reach + 0.01, 0), new Vec3(0, -speed, 0), Quat.Identity, Vec3.Zero);
        var states = new ContactElementState[4];
        var peak = 0.0;
        var bottomed = false;
        var broke = false;
        var overload = new double[4];
        var touch = new double[4];
        const double dt = 0.02;
        for (var step = 0; step < 150; step++)
        {
            (state, var summary) = GroundContactDynamics.Step(state, massKg, massKg * 1.5, new Vec3(0, -MunGravity, 0), elements, states, probe, DriveCommand.None, dt);
            bottomed |= summary.AnyBottomedOut;
            for (var i = 0; i < 4; i++)
            {
                if (!states[i].InContact)
                    continue;
                var kn = states[i].LoadNewtons / 1000.0;
                peak = System.Math.Max(peak, kn);
                broke |= PartBreakage.Advance(spec, kn, touch[i], dt, ref overload[i]);
                touch[i] += dt;
            }
        }
        return (peak, bottomed, broke);
    }

    [Fact]
    public void LegsAbsorbALanding_PeakLoadRisesWithSpeed_And_NoBottomOutAtSixMetresPerSecond()
    {
        var peaks = new List<double>();
        foreach (var v in new[] { 2.0, 4.0, 6.0 })
        {
            var (peak, bottomed, broke) = Land(v);
            _output.WriteLine($"{v} m/s: peak {peak:F1} kN per leg (limit 150), bottomed {bottomed}, broke {broke}");
            peaks.Add(peak);
            Assert.False(bottomed);
        }
        Assert.True(peaks[0] < peaks[1] && peaks[1] < peaks[2]);
    }

    [Fact]
    public void Lander_SurvivesBelowTheImpactLimit_BreaksAboveIt()
    {
        // Whether a leg breaks depends on the lander's weight on it: a 4 t lander on four 150 kN legs rides out 6 m/s, an 8 t one does not.
        foreach (var (mass, speed) in new[] { (4000.0, 2.0), (4000.0, 4.0), (4000.0, 6.0), (8000.0, 2.0), (8000.0, 4.0) })
        {
            var (peak, _, broke) = Land(speed, mass);
            _output.WriteLine($"{mass} kg at {speed} m/s: peak {peak:F0} kN, broke {broke}");
            Assert.False(broke);
        }
        foreach (var (mass, speed) in new[] { (8000.0, 6.0), (4000.0, 10.0) })
        {
            var (peak, _, broke) = Land(speed, mass);
            _output.WriteLine($"{mass} kg at {speed} m/s: peak {peak:F0} kN, broke {broke}");
            Assert.True(broke);
        }
    }

    [Fact]
    public void LegDamper_BuildsUpWithCompression_NotAnInstantSpikeOnContact()
    {
        // The undamped first-instant force of a ratio-2.2 damper at 2 m/s is c * v; the ramp keeps the 2 m/s peak well under it.
        var spec = Lt1();
        var k = WheelSuspension.SpringConstant(spec);
        var c = WheelSuspension.DamperCoefficient(spec.DamperRatio, k, LanderMassKg / 4);
        var spikeKilonewtons = c * 2.0 / 1000.0;
        var (peak, _, _) = Land(2.0);
        _output.WriteLine($"2 m/s: instant damper spike would be {spikeKilonewtons:F0} kN; measured peak {peak:F0} kN");
        Assert.True(spikeKilonewtons > spec.ImpactLimitKilonewtons);
        Assert.True(peak < spikeKilonewtons * 0.5);
    }

    [Fact]
    public void LegImpactTolerance_ScalesWithRatedLoad_SoItIsAForceAndNotASpeed()
    {
        // Install values: LT-5 3 t rated, impact 40; LT-1 20 t, 150; LT-2 40 t, 600. Read as a speed these would be 40 to 600 m/s.
        var small = new WheelSpec("c", 0.1, 40, 2.2, 0.8, 3.0, 0, 0, 0, false, WheelKind.Leg, ImpactTolerance: 40);
        var mid = Lt1();
        var big = new WheelSpec("c", 0.1, 33, 2.2, 0.95, 40.0, 0, 0, 0, false, WheelKind.Leg, ImpactTolerance: 600);
        Assert.True(small.ImpactLimitKilonewtons < mid.ImpactLimitKilonewtons && mid.ImpactLimitKilonewtons < big.ImpactLimitKilonewtons);
        Assert.True(small.MaximumLoadTonnes < mid.MaximumLoadTonnes && mid.MaximumLoadTonnes < big.MaximumLoadTonnes);
    }
}
