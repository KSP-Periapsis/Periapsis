// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1655: the lap a click on stacked laps means, the duplicate-lap test and the brightness gradient along a long path.</summary>
public class OrbitLapRulesTests
{
    private static List<ForwardOrbitPath.Point> Circle(double radius, int samples, double startUt, double period, double radialWobble = 0.0)
    {
        var points = new List<ForwardOrbitPath.Point>(samples);
        for (var i = 0; i < samples; i++)
        {
            var angle = 2.0 * System.Math.PI * i / samples;
            var r = radius + radialWobble * System.Math.Sin(3.0 * angle);
            points.Add(new ForwardOrbitPath.Point(startUt + period * i / samples, new Vec3(r * System.Math.Cos(angle), r * System.Math.Sin(angle), 0.0), 1));
        }
        return points;
    }

    [Fact]
    public void Stacked_laps_pick_the_earliest_ahead_even_when_a_later_lap_is_nearer()
    {
        var candidates = new[] { new LapCandidate(5000.0, 2.0), new LapCandidate(1500.0, 4.5), new LapCandidate(9000.0, 1.0) };
        Assert.Equal(1, OrbitLapRules.ChooseLap(candidates, nowUt: 1000.0));
    }

    [Fact]
    public void A_lap_already_behind_the_craft_is_not_chosen()
    {
        var candidates = new[] { new LapCandidate(900.0, 1.0), new LapCandidate(4000.0, 2.0) };
        Assert.Equal(1, OrbitLapRules.ChooseLap(candidates, nowUt: 1000.0));
    }

    [Fact]
    public void A_line_clearly_further_from_the_pointer_does_not_win()
    {
        var candidates = new[] { new LapCandidate(5000.0, 1.0), new LapCandidate(1500.0, 1.0 + OrbitLapRules.OverlapPixels + 5.0) };
        Assert.Equal(0, OrbitLapRules.ChooseLap(candidates, nowUt: 1000.0));
        Assert.Equal(-1, OrbitLapRules.ChooseLap(new LapCandidate[0], 0.0));
    }

    [Fact]
    public void A_repeated_lap_deviates_by_its_wobble_and_a_bent_lap_by_more()
    {
        var first = Circle(1.0e6, 256, 0.0, 3600.0);
        var same = Circle(1.0e6, 300, 3600.0, 3600.0, radialWobble: 50.0);
        var bent = Circle(1.2e6, 300, 3600.0, 3600.0);
        var sameDeviation = OrbitLapRules.MaxDeviation(same, first, earlierLoop: true);
        Assert.InRange(sameDeviation, 0.0, 200.0); // the wobble (50 m) plus the chord sag of 256 samples (about 75 m)
        Assert.True(OrbitLapRules.MaxDeviation(bent, first, earlierLoop: true) > 1.9e5);
        Assert.True(double.IsPositiveInfinity(OrbitLapRules.MaxDeviation(new List<ForwardOrbitPath.Point>(), first, true)));
    }

    [Fact]
    public void The_duplicate_margin_follows_the_zoom()
    {
        var near = OrbitLapRules.DuplicateLapPixels * OrbitLapRules.MetresPerPixel(1.0e6, 1000.0);
        var far = OrbitLapRules.DuplicateLapPixels * OrbitLapRules.MetresPerPixel(1.0e8, 1000.0);
        Assert.True(System.Math.Abs(far / near - 100.0) < 1e-9);
        Assert.True(System.Math.Abs(OrbitLapRules.MetresPerPixel(1.0e6, 0.0)) < 1e-12);
    }

    [Fact]
    public void The_gradient_runs_from_full_to_the_end_brightness_and_segments_meet()
    {
        var a = OrbitLapRules.SegmentFade(0, 100, 300, 0.4f);
        var b = OrbitLapRules.SegmentFade(100, 200, 300, 0.4f);
        Assert.True(System.Math.Abs(a.Start - 1f) < 1e-6f);
        Assert.True(System.Math.Abs(a.End - b.Start) < 1e-6f);
        Assert.True(System.Math.Abs(b.End - 0.4f) < 1e-6f);
        Assert.True(System.Math.Abs(OrbitLapRules.BrightnessAt(1f, 0.4f, 5, 11) - 0.7f) < 1e-6f);
        var none = OrbitLapRules.SegmentFade(0, 0, 0);
        Assert.True(System.Math.Abs(none.Start - 1f) < 1e-6f && System.Math.Abs(none.End - 1f) < 1e-6f);
    }
}
