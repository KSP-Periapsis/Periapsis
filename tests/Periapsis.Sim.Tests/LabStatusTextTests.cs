// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Science;
using Xunit;

namespace Periapsis.Sim.Tests;

public sealed class LabStatusTextTests
{
    [Fact]
    public void Idle_row_shows_both_limits_and_the_reason()
    {
        var t = ScienceLabRules.StatusText(false, 3, 550, 750, 12.4, 500, 0, "needs a scientist in the lab");
        Assert.Contains("data 550 / 750 Mits", t);
        Assert.Contains("science 12.4 / 500", t);
        Assert.Contains("stopped: needs a scientist in the lab", t);
    }

    [Fact]
    public void Running_row_shows_the_rate()
    {
        var rate = ScienceLabRules.SciencePerDay(550, new[] { 1 });
        Assert.True(rate > 0);
        var t = ScienceLabRules.StatusText(true, 1, 550, 750, 0, 500, rate, null);
        Assert.Contains("science/day", t);
        Assert.DoesNotContain("stopped", t);
    }

    [Fact]
    public void No_scientist_gives_no_rate() => Assert.True(ScienceLabRules.SciencePerDay(550, System.Array.Empty<int>()) < 1e-9);
}
