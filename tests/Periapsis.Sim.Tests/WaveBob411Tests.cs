// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 411: the visual bob of floating things: a few centimetres and about a degree, slow, tiled like the water, faded for a big craft.</summary>
public class WaveBob411Tests
{
    [Fact]
    public void The_motion_stays_within_a_few_centimetres_and_a_degree_over_a_sea_and_a_minute()
    {
        double maxH = 0, maxS = 0;
        for (var i = 0; i < 400; i++)
        {
            var x = i * 37.3 % 4096.0;
            var y = i * 11.9 % 4096.0;
            var z = i * 53.1 % 4096.0;
            var t = i * 0.15;
            var b = WaveBobRules.At(x, y, z, t, 2.0);
            maxH = System.Math.Max(maxH, System.Math.Abs(b.HeightMetres));
            maxS = System.Math.Max(maxS, System.Math.Max(System.Math.Abs(b.SlopeX), System.Math.Max(System.Math.Abs(b.SlopeY), System.Math.Abs(b.SlopeZ))));
        }
        Assert.InRange(maxH, 0.005, WaveBobRules.AmplitudeMetres + 1e-9);
        Assert.InRange(maxS, 1e-4, WaveBobRules.MaxTiltRadians + 1e-12);
        Assert.True(WaveBobRules.MaxTiltRadians * 180.0 / System.Math.PI < 1.0);
    }

    [Fact]
    public void The_swell_follows_the_water_tile_and_changes_slowly_in_time()
    {
        // Tiled like the water mesh: a whole tile along any axis gives the same value.
        Assert.Equal(WaveBobRules.Swell(100.5, 2000.25, 3000.75, 7.0), WaveBobRules.Swell(100.5 + 4096.0, 2000.25, 3000.75 + 4096.0, 7.0), 9);
        // Slow: over a tenth of a second the value moves by a small fraction of its range.
        for (var i = 0; i < 50; i++)
        {
            var x = 91.7 * i;
            var d = System.Math.Abs(WaveBobRules.Swell(x, 5.0, 40.0 * i, 3.0) - WaveBobRules.Swell(x, 5.0, 40.0 * i, 3.1));
            Assert.True(d < 0.12, $"swell moved {d} in 0.1 s");
        }
        // It does move: over a minute it covers a good part of its range somewhere.
        double lo = 9, hi = -9;
        for (var i = 0; i < 600; i++)
        {
            var s = WaveBobRules.Swell(1234.5, 99.0, 777.0, i * 0.1);
            lo = System.Math.Min(lo, s);
            hi = System.Math.Max(hi, s);
        }
        Assert.True(hi - lo > 0.3, $"the swell only spans {hi - lo}");
        Assert.InRange(WaveBobRules.Hash(5, 6, 7, 128), 0.0, 1.0);
        Assert.Equal(WaveBobRules.Hash(5, 6, 7, 128), WaveBobRules.Hash(5 + 128, 6, 7 + 256, 128), 12);
    }

    [Fact]
    public void A_large_craft_hardly_moves_and_a_swimmer_moves_in_full()
    {
        Assert.Equal(1.0, WaveBobRules.SizeFade(1.5), 9);
        Assert.Equal(1.0, WaveBobRules.SizeFade(3.0), 9);
        Assert.Equal(0.5, WaveBobRules.SizeFade(14.0), 9);
        Assert.Equal(0.0, WaveBobRules.SizeFade(25.0), 9);
        Assert.Equal(WaveBob.None, WaveBobRules.At(10, 20, 30, 1.0, 60.0));
        var small = WaveBobRules.At(321.0, 654.0, 987.0, 12.0, 1.0);
        var mid = WaveBobRules.At(321.0, 654.0, 987.0, 12.0, 14.0);
        Assert.Equal(small.HeightMetres * 0.5, mid.HeightMetres, 9);
    }
}
