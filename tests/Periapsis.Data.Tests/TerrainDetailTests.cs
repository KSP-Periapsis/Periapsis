// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>Plan 256: statistics of the procedural relief against the OBS-2026-10-14 targets.</summary>
public class TerrainDetailTests
{
    [Fact]
    public void Envelope_FollowsRecordedBins()
    {
        Assert.Equal(0, TerrainDetail.HeightEnvelope(-1200));
        Assert.Equal(30, TerrainDetail.HeightEnvelope(125), 6);
        Assert.Equal(2200, TerrainDetail.HeightEnvelope(5000));
    }

    [Fact]
    public void LowlandDetail_MatchesRecordedMeanAndSpread()
    {
        var d = new TerrainDetail(256);
        var values = new List<double>();
        for (int lat = -60; lat <= 60; lat += 5)
            for (int lon = -180; lon < 180; lon += 5)
                values.Add(d.DetailMetres(lat * Math.PI / 180, lon * Math.PI / 180, -1000));
        var mean = values.Average();
        var sd = Math.Sqrt(values.Select(v => (v - mean) * (v - mean)).Average());
        // Record: rolling 241.6 ± 52.9, ridged −2.9 ± 36.6 → about 239 ± 64.
        Assert.InRange(mean, 200, 280);
        Assert.InRange(sd, 35, 110);
        Assert.All(values, v => Assert.InRange(v, 0, 700));
    }

    [Fact]
    public void Summits_GainKilometres()
    {
        var d = new TerrainDetail(256);
        double max = 0;
        for (int i = 0; i < 400; i++)
            max = Math.Max(max, d.DetailMetres(i * 0.0137, i * 0.0291, 3500));
        Assert.True(max > 2000, $"max {max}");
    }

    [Fact]
    public void Sampler_DetailIsZeroInsideSite_AndFingerprintChanges()
    {
        var map = new SceneMapAssetData("kerbin_height_new", "kerbin_height_new", 4, 2, 1, new byte[8]);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { new HeightBinding(map, 5000, -1500) }, Array.Empty<LaunchSiteDecalBinding>());
        sampler.AddSiteFlatten(new BodyElevationSampler.SiteFlatten(5, 0, 0, 600_000, 1000, 5000));
        sampler.TryGetElevationMetres(5, 0, 0, out var before);
        sampler.TryGetElevationMetres(5, 0.5, 1.0, out var farBefore);
        var fp = sampler.RenderInputsFingerprint(5);
        sampler.SetTerrainDetail(5, new TerrainDetail(256));
        sampler.TryGetElevationMetres(5, 0, 0, out var after);
        sampler.TryGetElevationMetres(5, 0.5, 1.0, out var farAfter);
        Assert.Equal(before, after, 9);
        Assert.True(farAfter - farBefore > 50);
        Assert.NotEqual(fp, sampler.RenderInputsFingerprint(5));
    }
}
