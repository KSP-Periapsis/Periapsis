// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 763: the polar ice shelves' ground height against sea level.</summary>
[Trait("Tier", "Install")]
public class IceShelf763Tests
{
    private readonly ITestOutputHelper _out;
    public IceShelf763Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Ice_shelf_ground_is_not_under_the_sea()
    {
        var root = KspCorpus.InstallRootRequired;
        var cat = BodyElevationCatalog.Load(root);
        Assert.NotNull(cat);
        var s = cat!.Sampler;
        int under = 0, total = 0;
        foreach (var name in new[] { "Northern Ice Shelf", "Southern Ice Shelf", "Ice Caps" })
        {
            double min = 1e9, max = -1e9, sum = 0; int n = 0, nu = 0;
            for (double lat = -89.5; lat <= 89.5; lat += 1.0)
                for (double lon = -179.5; lon <= 179.5; lon += 1.0)
                {
                    double la = lat * Math.PI / 180, lo = lon * Math.PI / 180;
                    var b = cat.Biomes!.Lookup(5, la, lo);
                    if (b == null || b.Value.Name != name) continue;
                    if (!s.TryGetElevationMetres(5, la, lo, out var h)) continue;
                    n++; sum += h; min = Math.Min(min, h); max = Math.Max(max, h);
                    if (h <= 0) nu++;
                }
            _out.WriteLine($"{name}: n={n} min={min:F1} max={max:F1} mean={(n > 0 ? sum / n : 0):F1} atOrUnderSea={nu}");
            under += nu; total += n;
        }
        _out.WriteLine($"under {under} of {total}");
        // Before plan 763: 9,251 of 11,373 texels at or under sea level (shelf mean about -1000 m).
        Assert.True(under < total * 0.2, $"{under} of {total} ice points still at or under sea level");
    }
}
