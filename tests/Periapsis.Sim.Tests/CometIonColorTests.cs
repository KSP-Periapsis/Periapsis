// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.SpaceObjects;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1453: the weighted ion tail colour of a comet.</summary>
public class CometIonColorTests
{
    [Fact]
    public void Colour_is_stable_per_seed_and_follows_the_weights()
    {
        var counts = new int[CometIonColors.Count];
        const int n = 20000;
        for (var seed = 0; seed < n; seed++)
        {
            var c = new CometInfo("t", 3, seed * 7919 + 1, 1000.0);
            Assert.Equal(CometIonColors.IndexFor(c), CometIonColors.IndexFor(c));
            counts[CometIonColors.IndexFor(c)]++;
        }
        var total = 0;
        for (var i = 0; i < counts.Length; i++)
            total += CometIonColors.At(i).Weight;
        for (var i = 0; i < counts.Length; i++)
        {
            var expected = CometIonColors.At(i).Weight / (double)total;
            Assert.InRange((double)counts[i] / n, expected - 0.03, expected + 0.03);
        }
    }
}
