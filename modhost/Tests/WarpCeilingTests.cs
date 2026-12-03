// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Game;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2081: a mod's stand-in <c>TimeWarp.SetRate</c> is a warp ceiling for the head's rate clamp. The stand-in used to keep the index only, which the
/// next step's refresh overwrote, so a mod that steps the warp down (Kerbal Alarm Clock, as its alarm nears) never slowed the sim.
/// </summary>
[Collection("NativeWorld")]
public sealed class WarpCeilingTests
{
    /// <summary>Restores the process-wide warp hooks the test changes (a test puts back every value it sets).</summary>
    private static void WithWarpHooks(double warpRate, System.Action body)
    {
        var rate = GameHooks.WarpRate;
        var ceiling = GameHooks.WarpRateCeiling;
        var stop = GameHooks.WarpStopRequested;
        try
        {
            GameHooks.WarpRate = warpRate;
            GameHooks.ClearWarpRateCeiling();
            GameHooks.WarpStopRequested = false;
            body();
        }
        finally
        {
            GameHooks.WarpRate = rate;
            GameHooks.WarpRateCeiling = ceiling;
            GameHooks.WarpStopRequested = stop;
        }
    }

    [Fact]
    public void A_mods_stop_while_warping_asks_for_1x_at_once_and_caps_the_rate()
    {
        WithWarpHooks(10_000.0, () =>
        {
            TimeWarp.SetRate(0, true);
            Assert.True(GameHooks.WarpStopRequested, "a stop while warping is still passed on to the head");
            Assert.Equal(1.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
        });
    }

    [Fact]
    public void A_mods_steps_down_the_rate_table_and_the_lowest_asked_holds_for_the_step()
    {
        WithWarpHooks(10_000.0, () =>
        {
            TimeWarp.SetRate(5, false); // 1000x
            Assert.Equal(1_000.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
            TimeWarp.SetRate(4, false); // 100x, the next step down
            Assert.Equal(100.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
            TimeWarp.SetRate(6, false); // a higher rate does not lift a ceiling already set
            Assert.Equal(100.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
            Assert.False(GameHooks.WarpStopRequested, "a slowdown is not a stop");

            GameHooks.ClearWarpRateCeiling(); // the next step: the mod asks again only if it still wants the warp held
            Assert.Equal(100_000.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
        });
    }

    [Fact]
    public void The_ceiling_is_not_an_index_that_the_next_refresh_overwrites()
    {
        WithWarpHooks(10_000.0, () =>
        {
            TimeWarp.SetRate(3, false); // 50x
            TimeWarp.PeriapsisRefresh(); // the step's refresh reads the sim's rate (10000x) back into the index
            Assert.Equal(6, TimeWarp.CurrentRateIndex);
            Assert.Equal(50.0, GameHooks.LimitWarpRate(100_000.0), 1e-9);
        });
    }
}
