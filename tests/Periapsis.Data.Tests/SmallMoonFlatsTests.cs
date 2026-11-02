// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1411: the small moon's flats biomes are level ground. Per biome of the moon, on a 0.5 degree grid: the share of points within 0.5 m of the datum and the largest height, from the project's
/// noise alone (the "before") and from the sampler (what is drawn and landed on). Corpus-gated.
/// </summary>
public class SmallMoonFlatsTests
{
    private const int SmallMoonBodyId = 7;
    private readonly ITestOutputHelper _out;
    public SmallMoonFlatsTests(ITestOutputHelper o) => _out = o;

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Flats_biomes_are_level_in_the_sampler()
    {
        var catalogue = BodyElevationCatalog.Load(KspCorpus.InstallRootRequired);
        Assert.NotNull(catalogue);
        var sampler = catalogue!.Sampler;
        var noise = catalogue.ProceduralTerrains[SmallMoonBodyId];
        Assert.True(catalogue.Biomes!.TryGetMap(SmallMoonBodyId, out var map));
        var n = map.Attributes.Count;
        var total = new long[n]; var levelNoise = new long[n]; var levelSampler = new long[n];
        var sumNoise = new double[n]; var sumSampler = new double[n];
        var maxNoise = new double[n]; var maxSampler = new double[n];
        for (var lat = -89.75; lat < 90; lat += 0.5)
            for (var lon = -179.75; lon < 180; lon += 0.5)
            {
                var la = lat * Math.PI / 180.0; var lo = lon * Math.PI / 180.0;
                if (catalogue.Biomes.Lookup(SmallMoonBodyId, la, lo) is not { } s || !sampler.TryGetElevationMetres(SmallMoonBodyId, la, lo, out var h))
                    continue;
                var b = s.AttributeIndex;
                var hn = noise.ElevationMetres(la, lo);
                total[b]++; sumNoise[b] += hn; sumSampler[b] += h;
                if (Math.Abs(hn) < 0.5) levelNoise[b]++;
                if (Math.Abs(h) < 0.5) levelSampler[b]++;
                maxNoise[b] = Math.Max(maxNoise[b], hn); maxSampler[b] = Math.Max(maxSampler[b], h);
            }
        var flatsSeen = 0;
        for (var i = 0; i < n; i++)
        {
            var name = map.Attributes[i].Name;
            _out.WriteLine($"{name,-16} points {total[i],6}  level (noise only) {Share(levelNoise[i], total[i]):F3}  level (sampler) {Share(levelSampler[i], total[i]):F3}  mean noise {sumNoise[i] / Math.Max(total[i], 1):F0} m  mean sampler {sumSampler[i] / Math.Max(total[i], 1):F0} m  max noise {maxNoise[i]:F0} m  max sampler {maxSampler[i]:F0} m");
            // The thin flats ("Flats", "Lesser Flats") are narrower than the edge blend (about 3 degrees each side); the broad ones must be level.
            if (name is not ("Greater Flats" or "Great Flats") || total[i] == 0)
                continue;
            flatsSeen++;
            Assert.True(Share(levelSampler[i], total[i]) >= 0.55, $"{name}: {Share(levelSampler[i], total[i]):F3} level");
            Assert.True(sumSampler[i] / total[i] < 150.0, $"{name}: mean {sumSampler[i] / total[i]:F0} m");
        }
        Assert.True(flatsSeen > 0, "no flats biome found");
    }

    private static double Share(long part, long all) => all == 0 ? 0.0 : part / (double)all;
}
