// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Which home-body biomes have water in our terrain: samples on a fine grid, counting per biome the points whose
/// terrain height is below sea level (0 m) and the points in all. Corpus-gated. The sampler and the biome map use one
/// elevation-convention latitude/longitude.
/// </summary>
public class BiomeWaterTests
{
    private const int HomeBodyId = 5;
    private readonly ITestOutputHelper _out;
    public BiomeWaterTests(ITestOutputHelper o) => _out = o;

    /// <summary>Per biome name: (points in the biome, points below sea level) on a grid of <paramref name="stepDegrees"/>.</summary>
    internal static Dictionary<string, (long Total, long Wet)> Measure(BodyElevationCatalog catalogue, double stepDegrees)
    {
        var sampler = catalogue.Sampler;
        var biomes = catalogue.Biomes!;
        Assert.True(biomes.TryGetMap(HomeBodyId, out var map));
        var rows = (int)Math.Round(180.0 / stepDegrees);
        var cols = (int)Math.Round(360.0 / stepDegrees);
        var total = new long[map.Attributes.Count];
        var wet = new long[map.Attributes.Count];
        var gate = new object();
        Parallel.For(0, rows, () => (new long[total.Length], new long[total.Length]), (r, _, local) =>
        {
            var lat = (-90.0 + (r + 0.5) * stepDegrees) * Math.PI / 180.0;
            for (var c = 0; c < cols; c++)
            {
                var lon = (-180.0 + (c + 0.5) * stepDegrees) * Math.PI / 180.0;
                if (biomes.Lookup(HomeBodyId, lat, lon) is not { } sample || !sampler.TryGetElevationMetres(HomeBodyId, lat, lon, out var h))
                    continue;
                local.Item1[sample.AttributeIndex]++;
                if (h < 0.0)
                    local.Item2[sample.AttributeIndex]++;
            }
            return local;
        }, local =>
        {
            lock (gate)
                for (var i = 0; i < total.Length; i++) { total[i] += local.Item1[i]; wet[i] += local.Item2[i]; }
        });
        var result = new Dictionary<string, (long, long)>();
        for (var i = 0; i < total.Length; i++)
            result[map.Attributes[i].Name] = (total[i], wet[i]);
        return result;
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_home_biome_has_water_in_our_terrain()
    {
        var catalogue = BodyElevationCatalog.Load(KspCorpus.InstallRootRequired);
        Assert.NotNull(catalogue);
        var table = Measure(catalogue!, 0.1);
        foreach (var (name, (total, wet)) in table)
            _out.WriteLine($"{name,-24} points {total,9}  below sea level {wet,9}  ({(total == 0 ? 0 : 100.0 * wet / total):F3} %)");
        _out.WriteLine($"grid 0.1 degrees: {table.Values.Sum(v => v.Total)} points");
        var dry = table.Where(p => p.Value.Total > 0 && p.Value.Wet == 0).Select(p => p.Key).ToList();
        Assert.True(dry.Count == 0, "no water: " + string.Join(", ", dry));
    }
}
