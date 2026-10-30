// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 343 on the reference install (they return early without one): the biome lookup's orientation against the elevation sampler (docs/14 section 7.22.4:
/// the biome map shares its body's elevation pixel grid), the blend over every real map, and the surface table's coverage of every real biome name.
/// </summary>
public class BiomeOrientation343Tests
{
    private readonly ITestOutputHelper _out;
    public BiomeOrientation343Tests(ITestOutputHelper o) => _out = o;

    private const int HomeBodyId = 5;
    private const int LargeMoonId = 6;

    private static readonly Lazy<BodyElevationCatalog?> Catalog = new(() =>
        Periapsis.Data.Tests.KspCorpus.InstallRoot is { } root ? BodyElevationCatalog.Load(root) : null);

    private static (double Lat, double Lon) RandomPoint(Random rng) =>
        (System.Math.Asin(rng.NextDouble() * 2 - 1), (rng.NextDouble() - 0.5) * 2 * System.Math.PI);

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Home_water_biome_is_the_sea_and_a_shifted_lookup_is_not()
    {
        var catalog = Catalog.Value;
        if (catalog?.Biomes is not { } biomes) { _out.WriteLine("no install"); return; }
        var sampler = catalog.Sampler;
        Assert.True(biomes.TryGetMap(HomeBodyId, out var map));
        var water = map.Attributes.Select((a, i) => (a, i)).Single(t => t.a.Name == "Water").i;

        var rng = new Random(343);
        int n = 0, waterAndBelow = 0, landAndAbove = 0, waterCount = 0, landCount = 0, shiftedAgree = 0, shiftedWater = 0, shiftedLand = 0;
        for (var k = 0; k < 40_000; k++)
        {
            var (lat, lon) = RandomPoint(rng);
            if (!sampler.TryGetElevationMetres(HomeBodyId, lat, lon, out var elevation)) continue;
            var biome = biomes.LookupBlend(HomeBodyId, lat, lon)!.Value.Dominant;
            n++;
            if (biome == water) { waterCount++; if (elevation <= 5) waterAndBelow++; }
            else { landCount++; if (elevation > 0) landAndAbove++; }
            // The wrong convention a half turn of longitude away must not agree.
            var shifted = biomes.LookupBlend(HomeBodyId, lat, lon + System.Math.PI)!.Value.Dominant;
            if (shifted == water) { shiftedWater++; if (elevation <= 5) shiftedAgree++; }
            else { shiftedLand++; if (elevation > 0) shiftedAgree++; }
        }
        var agree = (waterAndBelow + landAndAbove) / (double)n;
        var wrong = shiftedAgree / (double)n;
        _out.WriteLine($"points {n}; water {waterCount} (at or below 5 m: {waterAndBelow}); land {landCount} (above 0 m: {landAndAbove}); agreement {agree:F4}; half-turn shifted agreement {wrong:F4}");
        Assert.True(agree > 0.9, $"agreement {agree}");
        Assert.True(wrong < agree - 0.2, $"shifted {wrong}");
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Moon_lowlands_are_lower_than_highlands()
    {
        var catalog = Catalog.Value;
        if (catalog?.Biomes is not { } biomes) { _out.WriteLine("no install"); return; }
        var sampler = catalog.Sampler;
        Assert.True(biomes.TryGetMap(LargeMoonId, out var map));
        var low = map.Attributes.Select((a, i) => (a, i)).Single(t => t.a.Name == "Lowlands").i;
        var high = map.Attributes.Select((a, i) => (a, i)).Single(t => t.a.Name == "Highlands").i;
        var rng = new Random(344);
        double lowSum = 0, highSum = 0, shiftedLow = 0, shiftedHigh = 0;
        int lowN = 0, highN = 0, shiftedLowN = 0, shiftedHighN = 0;
        for (var k = 0; k < 60_000; k++)
        {
            var (lat, lon) = RandomPoint(rng);
            if (!sampler.TryGetElevationMetres(LargeMoonId, lat, lon, out var e)) continue;
            var d = biomes.LookupBlend(LargeMoonId, lat, lon)!.Value.Dominant;
            if (d == low) { lowSum += e; lowN++; } else if (d == high) { highSum += e; highN++; }
            var s = biomes.LookupBlend(LargeMoonId, lat, lon + System.Math.PI)!.Value.Dominant;
            if (s == low) { shiftedLow += e; shiftedLowN++; } else if (s == high) { shiftedHigh += e; shiftedHighN++; }
        }
        var gap = highSum / highN - lowSum / lowN;
        var shiftedGap = shiftedHigh / shiftedHighN - shiftedLow / shiftedLowN;
        _out.WriteLine($"mean elevation highlands {highSum / highN:F0} m ({highN}), lowlands {lowSum / lowN:F0} m ({lowN}), gap {gap:F0} m; half-turn shifted gap {shiftedGap:F0} m");
        Assert.True(gap > 200, $"gap {gap}");
        Assert.True(shiftedGap < gap * 0.5, $"shifted gap {shiftedGap}");
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_real_map_blends_to_one_and_every_biome_has_a_surface()
    {
        var catalog = Catalog.Value;
        if (catalog?.Biomes is not { } biomes) { _out.WriteLine("no install"); return; }
        var rng = new Random(345);
        var neutral = new List<string>();
        foreach (var b in biomes.Bindings)
        {
            for (var k = 0; k < 3000; k++)
            {
                var (lat, lon) = RandomPoint(rng);
                var s = biomes.LookupBlend(b.BodyId, lat, lon)!.Value;
                var sum = 0.0;
                for (var i = 0; i < s.Count; i++) sum += s[i].Weight;
                Assert.Equal(1.0, sum, 9);
                Assert.True(s.Count >= 1 && s.Count <= 4);
                Assert.Equal(biomes.Lookup(b.BodyId, lat, lon)!.Value.AttributeIndex, s.Dominant);
            }
            foreach (var a in b.Map.Attributes)
                if (BiomeSurfaceRules.Find(b.BodyId, a.Name).Equals(BiomeSurface.Neutral))
                    neutral.Add($"{b.BodyId}:{a.Name}");
        }
        _out.WriteLine($"biomes with the neutral surface: {neutral.Count} of 145: " + string.Join(", ", neutral));
        // Only water (a sea or a lake draws as water) and names with no land word may be neutral.
        Assert.True(neutral.Count <= 20, string.Join(", ", neutral));
    }

    [Fact]
    public void Real_home_images_bake_with_strong_land_surfaces()
    {
        var catalog = Catalog.Value;
        if (catalog?.Biomes is not { } biomes) { _out.WriteLine("no install"); return; }
        Assert.True(biomes.TryGetMap(HomeBodyId, out var map));
        var started = System.Diagnostics.Stopwatch.StartNew();
        var images = BiomeSurfaceImages.Bake(map, HomeBodyId);
        _out.WriteLine($"bake {images.Width}x{images.Height} in {started.ElapsedMilliseconds} ms");
        Assert.Equal((2048, 1024), (images.Width, images.Height));
        // The grassland at the space centre side of the map is strong; the open sea is neutral.
        var strong = 0;
        for (var y = 0; y < images.Height; y += 8)
            for (var x = 0; x < images.Width; x += 8)
                if (images.StrengthAt(x, y) > 0.5) strong++;
        _out.WriteLine($"strong-surface samples {strong} of {(images.Height / 8) * (images.Width / 8)}");
        Assert.True(strong > 1000);
    }
}
