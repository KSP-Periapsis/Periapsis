// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1564: the flats' ramp width and the signed distance field it reads (no install needed).</summary>
public class FlatsEdgeProfileTests
{
    [Fact]
    public void Width_is_wide_for_smooth_ground_mid_in_between_and_narrow_for_rugged_ground()
    {
        Assert.Equal(FlatsEdgeProfile.WideMetres, FlatsEdgeProfile.WidthMetres(0.1), 3);
        Assert.Equal(FlatsEdgeProfile.MidMetres, FlatsEdgeProfile.WidthMetres(FlatsEdgeProfile.RuggedMid), 3);
        Assert.Equal(FlatsEdgeProfile.NarrowMetres, FlatsEdgeProfile.WidthMetres(0.95), 3);
        var last = double.MaxValue;
        for (var r = 0.0; r <= 1.0; r += 0.01)
        {
            var w = FlatsEdgeProfile.WidthMetres(r);
            Assert.True(w <= last + 1e-9, "the width never grows with the ruggedness");
            last = w;
        }
    }

    [Fact]
    public void Weight_is_zero_at_the_foot_outside_and_one_on_the_floor()
    {
        const double width = 4000;
        Assert.Equal(0.0, FlatsEdgeProfile.Weight(-FlatsEdgeProfile.FootOutside * width - 1, width), 9);
        Assert.Equal(1.0, FlatsEdgeProfile.Weight(FlatsEdgeProfile.TopInside * width + 1, width), 9);
        Assert.True(FlatsEdgeProfile.Weight(0, width) > 0.7, "at the biome border the ground is already most of the way down");
    }

    [Fact]
    public void SignedDistance_of_a_disc_matches_the_geometry()
    {
        // Within about two cells (a cell is 523 m): the border of a raster mask is a staircase.
        // A disc of 6 degrees radius about the equator at longitude 0 (about 6.3 km at 60 km body radius).
        double Disc(double lat, double lon) => Math.Sqrt(lat * lat + lon * lon) * 180.0 / Math.PI < 6.0 ? 1.0 : 0.0;
        var sd = FlatsEdgeProfile.SignedDistance(Disc);
        var radius = 6.0 * Math.PI / 180.0 * 60_000.0;
        foreach (var (deg, expected) in new[] { (0.0, radius), (3.0, radius - 3.0 * Math.PI / 180.0 * 60_000.0), (9.0, radius - 9.0 * Math.PI / 180.0 * 60_000.0) })
        {
            var got = sd(0.0, deg * Math.PI / 180.0);
            Assert.True(Math.Abs(got - expected) < 1100.0, $"at {deg} deg: {got:F0} m, expected {expected:F0} m");
        }
        Assert.True(sd(0.0, 100.0 * Math.PI / 180.0) <= -39_000.0, "far outside the field is limited to 40 km");
        Assert.True(sd(0.0, -179.0 * Math.PI / 180.0) < 0 && sd(0.0, 179.0 * Math.PI / 180.0) < 0, "the wrap seam is outside");
    }
}
