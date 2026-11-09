// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Science;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1596: the experiment rules that read the world around the vessel (anomaly in range, seismic pods, a scan through a held rock).</summary>
public class ScienceWorldRulesTests
{
    private const string Aliases = "MSL=MastCamera,Randolith=RandomMonolith";

    [Fact]
    public void An_anomaly_rule_reads_its_range_and_renames()
    {
        Assert.True(ScienceModuleRules.TryNearAnomaly("near-anomaly:250;" + Aliases, out var range, out var aliases));
        Assert.Equal(250.0, range, 9);
        Assert.Equal("MastCamera", ScienceModuleRules.AnomalyKey("MSL", aliases));
        Assert.Equal("Monolith1", ScienceModuleRules.AnomalyKey("Monolith00", aliases));
        Assert.Equal("RockArch3", ScienceModuleRules.AnomalyKey("RockArch02", aliases));
        Assert.Equal("KSC2", ScienceModuleRules.AnomalyKey("KSC2", aliases));
        Assert.Equal("UFO", ScienceModuleRules.AnomalyKey("UFO", aliases));
        Assert.False(ScienceModuleRules.TryNearAnomaly("bathymetry", out _, out _));
        Assert.True(ScienceModuleRules.SetsOwnSituation("near-anomaly:250"));
        Assert.False(ScienceModuleRules.SetsOwnSituation("space-scale:5"));
    }

    [Fact]
    public void A_chord_scan_gives_the_share_of_the_rock_width()
    {
        var widths = ScienceModuleRules.ChordWidths("chord-scan:4,8,14,20,26,40")!;
        Assert.Equal(0.5, ScienceModuleRules.ChordShare(2.0, 0, widths), 9);
        Assert.Equal(1.0, ScienceModuleRules.ChordShare(30.0, 2, widths), 9);
        Assert.Equal(0.25, ScienceModuleRules.ChordShare(10.0, 8, widths), 9);
        Assert.Equal(0.0, ScienceModuleRules.ChordShare(0.0, 1, widths), 9);
        Assert.Null(ScienceModuleRules.ChordWidths("bathymetry"));
    }

    [Fact]
    public void A_hammer_alone_scores_its_base_and_pods_raise_it()
    {
        Assert.True(ScienceModuleRules.TrySeismic("seismic-hammer:0.4", out var hammer, out var baseScore));
        Assert.True(hammer);
        Assert.Equal(0.4, baseScore, 9);
        Assert.True(ScienceModuleRules.TrySeismic("seismic-pod:0.2", out hammer, out baseScore));
        Assert.False(hammer);
        Assert.Equal(0.4, ScienceModuleRules.SeismicScore(0.4, Array.Empty<(double, double)>()), 9);
        // One pod at the near threshold: base 0.4 + 0.1 for the count + 0.15 distance + 0.05 angle (no far pod yet).
        Assert.Equal(0.7, ScienceModuleRules.SeismicScore(0.4, new[] { (500.0, 10.0) }), 6);
        // A near and a far pod 90 degrees apart, both beyond their thresholds: 0.4 + 0.2 + 2 * 0.2 = 1.
        Assert.Equal(1.0, ScienceModuleRules.SeismicScore(0.4, new[] { (600.0, 0.0), (5000.0, 90.0) }), 6);
        // The same two in line (angle under the minimum): the angle shares are lost for the second.
        Assert.Equal(0.4 + 0.2 + 0.2 + 0.15, ScienceModuleRules.SeismicScore(0.4, new[] { (600.0, 0.0), (5000.0, 5.0) }), 6);
        // A pod closer than the minimum counts for nothing beyond the pod count.
        Assert.Equal(0.5, ScienceModuleRules.SeismicScore(0.4, new[] { (5.0, 0.0) }), 6);
        Assert.Equal(1.0, ScienceModuleRules.SeismicScore(0.2, new[] { (20.0, 0.0), (30.0, 0.0), (40.0, 0.0), (50.0, 0.0), (60.0, 0.0) }), 9);
    }
}
