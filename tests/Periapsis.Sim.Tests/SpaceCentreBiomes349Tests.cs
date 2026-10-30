// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 349 on the reference install (they return early without one): which biomes lie under and around the space centre, and that none of them dresses as sand.</summary>
[Trait("Tier", "Install")]
public class SpaceCentreBiomes349Tests
{
    private readonly ITestOutputHelper _out;
    public SpaceCentreBiomes349Tests(ITestOutputHelper o) => _out = o;

    private const int HomeBodyId = 5;
    private const double Radius = 600_000.0;

    private static readonly Lazy<BodyElevationCatalog?> Catalog = new(() =>
        Periapsis.Data.Tests.KspCorpus.InstallRoot is { } root ? BodyElevationCatalog.Load(root) : null);

    /// <summary>Biome names within a ring of the pad (the pad's geodetic longitude is turned into the elevation-map longitude: 90 degrees minus it).</summary>
    private static Dictionary<string, int> Around(BiomeCatalogue biomes, double maxMetres)
    {
        const double padLat = -0.096910, padLonGeodetic = -74.557674;
        var lat0 = padLat * System.Math.PI / 180;
        var lon0 = (90.0 - padLonGeodetic) * System.Math.PI / 180;
        var counts = new Dictionary<string, int>();
        for (var dx = -maxMetres; dx <= maxMetres; dx += maxMetres / 40)
            for (var dy = -maxMetres; dy <= maxMetres; dy += maxMetres / 40)
            {
                if (dx * dx + dy * dy > maxMetres * maxMetres) continue;
                var sample = biomes.Lookup(HomeBodyId, lat0 + dy / Radius, lon0 + dx / (Radius * System.Math.Cos(lat0)));
                var name = sample?.Name ?? "(none)";
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        return counts;
    }

    [InstallFact]
    public void Biomes_under_and_around_the_space_centre_are_not_sand()
    {
        if (Catalog.Value?.Biomes is not { } biomes) { _out.WriteLine("no install"); return; }
        Assert.True(biomes.TryGetMap(HomeBodyId, out var map));
        _out.WriteLine("home biome names: " + string.Join(", ", map.Attributes.Select(a => a.Name)));
        foreach (var radius in new[] { 300.0, 1_500.0, 6_000.0, 20_000.0 })
        {
            var counts = Around(biomes, radius);
            var total = counts.Values.Sum();
            _out.WriteLine($"within {radius} m: " + string.Join(", ", counts.OrderByDescending(kv => kv.Value).Select(kv =>
                $"{kv.Key} {100.0 * kv.Value / total:F1}% (grass {BiomeSurfaceRules.Find(HomeBodyId, kv.Key).Grass:F2} sand {BiomeSurfaceRules.Find(HomeBodyId, kv.Key).Sand:F2} strength {BiomeSurfaceRules.Find(HomeBodyId, kv.Key).Strength:F2})")));
        }
        // The map itself says Shores under the pad (that is why it was sand); the baked ground says grass there, and sand again on real beaches beyond the disc.
        var images = BiomeSurfaceImages.Bake(map, HomeBodyId, overrides: BiomeSurfaceRules.OverridesFor(HomeBodyId));
        var plain = BiomeSurfaceImages.Bake(map, HomeBodyId);
        double Share(BiomeSurfaceImages im, int channel, double latDeg, double lonDeg)
        {
            var (x, y) = EquirectMap.NearestTexel(latDeg * System.Math.PI / 180, lonDeg * System.Math.PI / 180, im.Width, im.Height);
            return im.Family[(y * im.Width + x) * 4 + channel] / 255.0;
        }
        const double padLat = -0.096910, padLon = 90.0 + 74.557674;
        var grassBefore = Share(plain, 0, padLat, padLon); var sandBefore = Share(plain, 2, padLat, padLon);
        var grassAfter = Share(images, 0, padLat, padLon); var sandAfter = Share(images, 2, padLat, padLon);
        _out.WriteLine($"pad texel: grass {grassBefore:F2} -> {grassAfter:F2}, sand {sandBefore:F2} -> {sandAfter:F2}");
        Assert.True(sandBefore > grassBefore, "the plain bake is sand under the pad (the bug)");
        Assert.True(grassAfter > 0.6 && sandAfter < 0.15, $"grass {grassAfter}, sand {sandAfter}");
        // Real shores beyond the disc stay sand: every Shores texel more than 15 km out keeps the plain bake's numbers, and there are some.
        int beach = 0, changed = 0;
        for (var y = 0; y < images.Height; y++)
            for (var x = 0; x < images.Width; x++)
            {
                var lat = ((y + 0.5) / images.Height * 180.0) - 90.0;
                var lon = ((x + 0.5) / images.Width) * 360.0;
                var sLat = System.Math.Sin((lat - padLat) * System.Math.PI / 360); var sLon = System.Math.Sin((lon - padLon) * System.Math.PI / 360);
                var a = sLat * sLat + System.Math.Cos(lat * System.Math.PI / 180) * System.Math.Cos(padLat * System.Math.PI / 180) * sLon * sLon;
                var metres = 2 * Radius * System.Math.Asin(System.Math.Min(1.0, System.Math.Sqrt(a)));
                if (metres < 15_000) continue;
                var o = (y * images.Width + x) * 4;
                if (images.Family[o + 2] != plain.Family[o + 2] || images.Family[o] != plain.Family[o]) changed++;
                if (plain.Family[o + 2] > 150) beach++;
            }
        _out.WriteLine($"beyond 15 km: {beach} sand texels, {changed} texels differ from the plain bake");
        Assert.True(beach > 100);
        Assert.Equal(0, changed);
    }
}
