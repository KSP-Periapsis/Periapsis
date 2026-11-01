// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 631: on-rails warp is refused inside an atmosphere and stops at its top. Owner report 2026-10-24: 10x was possible in the
/// home planet's atmosphere. Plan 602's per-body altitude list had replaced the atmosphere rule.
/// </summary>
public sealed class WarpAtmosphere631Tests
{
    private const string BodiesText = """
        BODY
        {
            id = 2
            name = Homelike
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21549.425
            atmTop = 70000
            warpAltitudeLimits = 0 30000 30000 60000 120000 240000 480000 600000
        }
        """;

    private const string MoonText = """
        BODY
        {
            id = 3
            name = Moonlike
            mu = 6.5138398e10
            radius = 200000
            soi = 2429559
            parent = 0
            rotPeriod = 138984
            warpAltitudeLimits = 0 5000 5000 10000 25000 50000 100000 200000
        }
        """;

    private static Periapsis.Sim.Presentation.DemoFreePlaySession At(int bodyId, double altitudeMetres) =>
        TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: bodyId, altitudeAboveSurface: altitudeMetres, bodiesConfigText: bodyId == 2 ? BodiesText : MoonText);

    [Fact]
    public void Rails_warp_is_refused_in_the_home_atmosphere()
    {
        // 50 km is above the limit list's 10x altitude (30 km) but inside the 70 km atmosphere.
        var session = At(2, 50_000);
        Assert.Equal(1.0, session.ClampWarpRate(10.0));
        Assert.Equal(1.0, session.ClampWarpRate(100.0));
    }

    [Fact]
    public void Physics_warp_is_allowed_in_the_air()
    {
        var session = At(2, 50_000);
        Assert.Equal(4.0, session.ClampWarpRate(4.0));
    }

    [Fact]
    public void Rails_warp_is_allowed_at_five_km_over_an_airless_moon()
    {
        var session = At(3, 5_000);
        Assert.Equal(10.0, session.ClampWarpRate(10.0));
    }

    // Plan 1200: a state at radius r on the orbit with apsis radii ra, rp, on the way down.
    private static PhysicsState Descending(double r, double ra, double rp, double ut)
    {
        const double mu = 3.5316e12;
        var a = (ra + rp) / 2.0;
        var h = System.Math.Sqrt(mu * 2.0 * ra * rp / (ra + rp));
        var vt = h / r;
        var vr = -System.Math.Sqrt(System.Math.Max(0.0, mu * (2.0 / r - 1.0 / a) - vt * vt));
        return new PhysicsState(2, new Vec3(r, 0, 0), new Vec3(vr, vt, 0), ut, 1000.0);
    }

    // Owner report 2026-11-01: in a 103 x 98 km orbit "warp to node" was refused as "descending into the atmosphere" (10x worked).
    [Fact]
    public void Warp_to_a_node_is_allowed_in_a_circular_orbit_above_the_atmosphere()
    {
        var session = At(2, 100_000);
        session.SetPrimaryPhysics(Descending(600_000.0 + 101_500.0, 600_000.0 + 103_000.0, 600_000.0 + 98_000.0, session.UniversalTime));
        Assert.True(session.TryGetPrimaryRelativeState(out var state, out _));
        Assert.True(Vec3.Dot(state.Position, state.Velocity) < 0.0, "falling inward at this point of the orbit");

        session.SetWarpTarget(session.UniversalTime + 20_000.0);
        var rate = session.ClampWarpRate(Periapsis.Sim.Time.TimeWarp.Steps[^1]);
        Assert.True(rate >= 50.0, $"rate {rate}"); // the altitude table's own limit at 101 km, not the atmosphere stop (1x)
        Assert.DoesNotContain("atmosphere", session.WarpRefusalReason ?? "");
        Assert.Equal(10.0, session.ClampWarpRate(10.0), 6);
    }

    [Fact]
    public void A_genuinely_descending_orbit_with_a_50_km_periapsis_is_still_refused()
    {
        var session = At(2, 100_000);
        session.SetPrimaryPhysics(Descending(600_000.0 + 72_000.0, 600_000.0 + 103_000.0, 600_000.0 + 50_000.0, session.UniversalTime));
        Assert.Equal(1.0, session.ClampWarpRate(100.0), 6);
        Assert.False(string.IsNullOrEmpty(session.WarpRefusalReason));
    }

    [Fact]
    public void A_descent_at_10x_stops_at_1x_at_the_top_of_the_atmosphere()
    {
        var session = At(2, 75_000);
        var orbitRadius = 600_000.0 + 75_000.0;
        var speed = System.Math.Sqrt(3.5316e12 / orbitRadius);
        // Falling inward at 300 m/s on top of a slow tangential speed: it reaches the 70 km line well inside a few minutes of warp.
        session.SetPrimaryPhysics(new PhysicsState(2, new Vec3(orbitRadius, 0, 0), new Vec3(-300.0, speed * 0.2, 0), session.UniversalTime, 1000.0));

        var rate = 1.0;
        var lowest = double.MaxValue;
        for (int i = 0; i < 2000 && rate >= 1.0; i++)
        {
            rate = session.ClampWarpRate(10.0);
            session.Step(0.05 * rate, rate);
            Assert.True(session.TryGetPrimaryRelativeState(out var state, out _));
            lowest = System.Math.Min(lowest, state.Position.Magnitude - 600_000.0);
            if (rate <= 1.0 + 1e-9)
                break;
        }

        Assert.Equal(1.0, rate, 6);
        Assert.InRange(lowest, 69_500.0, 75_000.0);
    }
}
