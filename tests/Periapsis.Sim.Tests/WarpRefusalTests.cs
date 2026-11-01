// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 830: rails warp under thrust is refused with a reason (a toast), and a pending "warp here" follows the limits as they change.</summary>
public sealed class WarpRefusalTests
{
    private const string MoonText = """
        BODY
        {
            id = 2
            name = Moonlike
            mu = 6.5138398e10
            radius = 200000
            soi = 2429559
            parent = 0
            rotPeriod = 138984
            warpAltitudeLimits = 0 5000 5000 10000 25000 50000 100000 200000
        }
        """;

    private static DemoFreePlaySession At(double altitudeMetres) =>
        TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, altitudeAboveSurface: altitudeMetres, bodiesConfigText: MoonText);

    [Fact]
    public void Rails_warp_is_refused_while_an_engine_fires_and_says_why()
    {
        var session = At(60_000);
        Assert.Equal(100.0, session.ClampWarpRate(100.0), 6);
        Assert.Null(session.WarpRefusalReason);

        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        Assert.True(session.BurningUnderThrottle);
        Assert.Equal(TimeWarp.PhysicsMaxRate, session.ClampWarpRate(100.0), 6);
        Assert.False(string.IsNullOrEmpty(session.WarpRefusalReason));
        // Physics warp stays allowed under thrust, with nothing to explain.
        Assert.Equal(3.0, session.ClampWarpRate(3.0), 6);
        Assert.Null(session.WarpRefusalReason);

        session.SetControls(session.CurrentControls with { Throttle = 0.0 });
        Assert.Equal(100.0, session.ClampWarpRate(100.0), 6);
    }

    [Fact]
    public void The_refusal_is_posted_as_a_toast_and_not_a_blocking_message()
    {
        var session = At(60_000);
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        session.ClampWarpRate(100.0);
        Assert.True(session.PostWarpRefusalToast());
        var toasts = session.TakeCareerToasts();
        Assert.Single(toasts);
        Assert.Contains(session.WarpRefusalReason!, toasts[0].Text);
        Assert.Contains(session.Messages.NewestFirst(), m => m.Body == session.WarpRefusalReason);
        // Nothing refused: nothing posted.
        session.ClampWarpRate(2.0);
        Assert.False(session.PostWarpRefusalToast());
    }

    [Fact]
    public void The_hub_is_not_blocked_by_the_throttle()
    {
        var session = At(60_000);
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        session.Frozen = true;
        Assert.False(session.BurningUnderThrottle);
        Assert.Equal(100.0, session.ClampWarpRate(100.0), 6);
    }

    [Theory]
    [InlineData(13_000, 50.0)]
    [InlineData(24_000, 50.0)]
    [InlineData(30_000, 100.0)]
    [InlineData(60_000, 1000.0)]
    public void A_pending_warp_here_takes_the_highest_rate_the_present_altitude_allows(double altitude, double expected)
    {
        var session = At(altitude);
        session.SetWarpTarget(session.UniversalTime + 5_000_000.0);
        // The rate it had a moment ago (1x, as the first frame of the warp) does not matter: the limits of where the craft is decide.
        Assert.Equal(expected, session.WarpTowardTargetRate(1.0), 6);
        Assert.NotNull(session.WarpTargetUt);
    }

    [Fact]
    public void A_pending_warp_here_eases_down_near_the_target()
    {
        var session = At(60_000);
        session.SetWarpTarget(session.UniversalTime + 100.0);
        var rate = session.WarpTowardTargetRate(1.0);
        Assert.True(rate <= (100.0 - DemoFreePlaySession.WarpStopLeadSeconds) / DemoFreePlaySession.WarpApproachSeconds + 1e-9, $"rate {rate}");
        Assert.True(rate > 1.0);
    }

    [Fact]
    public void A_pending_warp_here_the_limits_refuse_is_cancelled_with_a_reason()
    {
        var session = At(3_000);
        session.SetWarpTarget(session.UniversalTime + 5_000_000.0);
        Assert.True(session.WarpTowardTargetRate(1.0) <= TimeWarp.PhysicsMaxRate);
        Assert.Null(session.WarpTargetUt);
        Assert.False(string.IsNullOrEmpty(session.WarpRefusalReason));
    }
}
