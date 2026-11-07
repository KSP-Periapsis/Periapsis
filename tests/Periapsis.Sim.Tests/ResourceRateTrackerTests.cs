// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1521: the shown resource rate is a one-second average, so fixed physics ticks do not make it flicker.</summary>
public class ResourceRateTrackerTests
{
    private static ResourceRow Row(double amount, double capacity = 200) =>
        new("LiquidFuel", amount, capacity, 0, amount / capacity, amount, capacity, 0, amount / capacity, false);

    private static ResourceSummary Summary(ResourceRow row, int stage = 3) =>
        new(new[] { row }, 0, null, null, true, stage);

    /// <summary>Drains 3 units/s in ticks of 1/tickHz; frames come at frameHz and see the amount of the last tick.</summary>
    private static (double? Min, double? Max, int Nulls) Run(double tickHz, double frameHz, double seconds)
    {
        var tracker = new ResourceRows.RateTracker();
        double? min = null, max = null;
        var nulls = 0;
        var amount = 200.0;
        var nextTick = 0.0;
        for (var t = 0.0; t < seconds; t += 1.0 / frameHz)
        {
            while (nextTick <= t)
            {
                amount -= 3.0 / tickHz;
                nextTick += 1.0 / tickHz;
            }
            var row = Row(amount);
            var drain = tracker.Update(row, false, Summary(row), 100.0 + t);
            if (t < 1.5)
                continue; // warm-up: the window is filling
            if (drain is null) { nulls++; continue; }
            min = min is null ? drain : System.Math.Min(min.Value, drain.Value);
            max = max is null ? drain : System.Math.Max(max.Value, drain.Value);
        }
        return (min, max, nulls);
    }

    [Theory]
    [InlineData(30.0, 60.0)]
    [InlineData(30.0, 144.0)]
    [InlineData(10.0, 60.0)]
    [InlineData(10.0, 37.0)]
    [InlineData(30.0, 25.0)]
    public void Uneven_tick_deltas_give_a_steady_rate(double tickHz, double frameHz)
    {
        var (min, max, nulls) = Run(tickHz, frameHz, 6.0);
        Assert.Equal(0, nulls);
        // The true rate is 3/s; one tick of error in a one-second window is at most tickHz^-1 / 1 s = 3 / tickHz units per second.
        var bound = 3.0 / tickHz + 1e-9;
        Assert.InRange(min!.Value, 3.0 - bound, 3.0 + bound);
        Assert.InRange(max!.Value, 3.0 - bound, 3.0 + bound);
    }

    [Fact]
    public void A_per_frame_difference_would_have_flickered_at_these_rates()
    {
        // The old rule: change since the last frame. 30 Hz ticks seen at 60 Hz frames alternate between 0 and 6 per second.
        var amounts = new[] { 200.0, 199.9, 199.9, 199.8, 199.8 };
        var perFrame = new double[amounts.Length - 1];
        for (var i = 1; i < amounts.Length; i++)
            perFrame[i - 1] = (amounts[i - 1] - amounts[i]) / (1.0 / 60.0);
        Assert.True(perFrame[0] > 5.0 && perFrame[1] < 1e-6);
    }

    [Fact]
    public void A_staging_restarts_the_window_so_the_new_stage_shows_promptly()
    {
        var tracker = new ResourceRows.RateTracker();
        double? drain = null;
        for (var i = 0; i <= 40; i++)
        {
            var row = Row(200 - 3.0 * i * 0.05);
            drain = tracker.Update(row, false, Summary(row), i * 0.05);
        }
        Assert.Equal(3.0, drain!.Value, 6);
        // A tank dropped: capacity halves, amount falls; the old window must not average the jump in.
        var after = Row(60, 100);
        Assert.Null(tracker.Update(after, false, Summary(after), 2.05));
        var later = Row(60 - 3.0 * 0.3, 100);
        var shown = tracker.Update(later, false, Summary(later), 2.35);
        Assert.NotNull(shown);
        Assert.Equal(3.0, shown!.Value, 6);
    }

    [Fact]
    public void A_stage_index_change_restarts_the_window()
    {
        var tracker = new ResourceRows.RateTracker();
        var row = Row(100);
        tracker.Update(row, true, Summary(row, 3), 0.0);
        var later = Row(97);
        Assert.NotNull(tracker.Update(later, true, Summary(later, 3), 1.0));
        Assert.Null(tracker.Update(later, true, Summary(later, 2), 1.1));
    }

    [Fact]
    public void A_paused_game_keeps_the_last_average()
    {
        var tracker = new ResourceRows.RateTracker();
        double? drain = null;
        for (var i = 0; i <= 20; i++)
        {
            var row = Row(200 - 3.0 * i * 0.05);
            drain = tracker.Update(row, false, Summary(row), i * 0.05);
        }
        var held = tracker.Update(Row(150), false, Summary(Row(150)), 1.0);
        Assert.Equal(drain!.Value, held!.Value, 9);
    }

    [Fact]
    public void Time_going_backwards_restarts_the_window()
    {
        var tracker = new ResourceRows.RateTracker();
        var row = Row(100);
        tracker.Update(row, false, Summary(row), 50.0);
        Assert.NotNull(tracker.Update(Row(90), false, Summary(Row(90)), 52.0));
        Assert.Null(tracker.Update(Row(90), false, Summary(Row(90)), 10.0));
    }
}
