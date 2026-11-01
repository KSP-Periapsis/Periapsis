// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1330: a transfer to a vessel in an eccentric orbit must meet it (the far apsis aimed at the target's real radius at arrival, not its semi-major axis).</summary>
public class VesselTransferMiss1330Tests
{
    private const double Mu = 1.7658e9;
    private const double R = 60_000.0;
    private readonly ITestOutputHelper _out;
    public VesselTransferMiss1330Tests(ITestOutputHelper o) => _out = o;

    private const string BodiesText = """
        BODY
        {
            id = 10
            name = Moon
            mu = 1.7658e9
            radius = 60000
            soi = 2247428
            parent = 0
        }
        """;

    private static OrbitalElements Orbit(double peAlt, double apAlt, double inc, double ma)
    {
        var rp = R + peAlt;
        var ra = R + apAlt;
        return new OrbitalElements(0.5 * (rp + ra), (ra - rp) / (ra + rp), inc, 0.3, 0.0, ma, 0.0, 10);
    }

    private double Closest(OrbitalElements chaser, OrbitalElements target, out double expectedPlaneMiss)
    {
        var bodies = BodyCatalogueConfig.Parse(BodiesText).ToList();
        var vessel = new RailsVessel(10, chaser, 0.0, "Lander");
        Assert.True(HohmannPlanner.TryPlanToOrbit(vessel, bodies, target, out var plan, out var why), why);
        var p = plan!.Value;
        var dep = p.Node1;
        var s = TwoBody.StateFromElements(Mu, chaser, dep.UniversalTime);
        var after = TwoBody.ElementsFromState(Mu, new StateVector(s.Position, s.Velocity * (1.0 + dep.DeltaVPrograde / s.Velocity.Magnitude)), dep.UniversalTime);
        var arrive = p.Node1.UniversalTime + p.Transfer.TransferTime;
        var min = double.MaxValue;
        for (var t = arrive - 600; t <= arrive + 600; t += 1.0)
        {
            var a = TwoBody.StateFromElements(Mu, after, t).Position;
            var b = TwoBody.StateFromElements(Mu, target, t).Position;
            min = System.Math.Min(min, (a - b).Magnitude);
        }
        expectedPlaneMiss = 0;
        return min;
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.5)]
    [InlineData(3.0)]
    [InlineData(4.5)]
    [InlineData(6.0)]
    public void Coplanar_eccentric_transfer_meets_the_station(double stationPhase)
    {
        var chaser = Orbit(24_000, 34_000, 0.0, 0.0);
        var target = Orbit(43_000, 52_000, 0.0, stationPhase);
        var miss = Closest(chaser, target, out _);
        _out.WriteLine($"phase {stationPhase}: closest approach {miss:F0} m");
        Assert.True(miss < 1_000.0, $"closest approach {miss:F0} m");
    }

    [Theory]
    [InlineData(0.2)]
    [InlineData(2.5)]
    public void Highly_eccentric_target_orbit_is_met_at_its_real_radius(double phase)
    {
        var chaser = Orbit(30_000, 30_000, 0.0, 0.0);
        var target = Orbit(60_000, 400_000, 0.0, phase);
        Assert.True(TransferAim.TryAim(Mu, chaser, target, 0.0, 60.0, 0.0, 0.0, out var aim, out var why, 0.0), why);
        var s = TwoBody.StateFromElements(Mu, chaser, aim.DepartureUt);
        var after = TwoBody.ElementsFromState(Mu, new StateVector(s.Position, s.Velocity * (1.0 + aim.DeltaVPrograde / s.Velocity.Magnitude)), aim.DepartureUt);
        var gap = (TwoBody.StateFromElements(Mu, after, aim.ArrivalUt).Position - TwoBody.StateFromElements(Mu, target, aim.ArrivalUt).Position).Magnitude;
        Assert.True(gap < 1_000.0, $"gap at arrival {gap:F0} m");
    }}
