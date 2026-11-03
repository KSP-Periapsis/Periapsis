// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1428: per-biome height statistics and slope distribution of the four other bodies with no height map (ids 4, 9, 15, 16).</summary>
public class SmallBodyTopographyTests
{
    private const double BodyTopographyTop = SmallBodyTopography.BopPeakMetres;
    private readonly ITestOutputHelper _out;
    public SmallBodyTopographyTests(ITestOutputHelper o) => _out = o;

    [Trait("Tier", "Install")]
    [InstallTheory]
    [InlineData(4, 13000.0)]
    [InlineData(9, 130000.0)]
    [InlineData(15, 65000.0)]
    [InlineData(16, 44000.0)]
    public void Report(int body, double radius)
    {
        var cat = BodyElevationCatalog.Load(KspCorpus.InstallRootRequired)!;
        var sampler = cat.Sampler;
        Assert.True(cat.Biomes!.TryGetMap(body, out var map));
        var n = map.Attributes.Count;
        var cnt = new long[n]; var sum = new double[n]; var mn = new double[n]; var mx = new double[n];
        Array.Fill(mn, double.MaxValue); Array.Fill(mx, double.MinValue);
        var slopes = new List<double>(); var all = new List<double>();
        double H(double lat, double lon) { sampler.TryGetElevationMetres(body, lat * Math.PI / 180, lon * Math.PI / 180, out var h); return h; }
        double gmax = double.MinValue, gmin = double.MaxValue; double gmaxLat = 0, gmaxLon = 0;
        for (var lat = -89.75; lat < 90; lat += 0.5)
            for (var lon = -179.75; lon < 180; lon += 0.5)
            {
                if (cat.Biomes.Lookup(body, lat * Math.PI / 180, lon * Math.PI / 180) is not { } s) continue;
                var h = H(lat, lon); var b = s.AttributeIndex;
                cnt[b]++; sum[b] += h; mn[b] = Math.Min(mn[b], h); mx[b] = Math.Max(mx[b], h); all.Add(h);
                if (h > gmax) { gmax = h; gmaxLat = lat; gmaxLon = lon; }
                gmin = Math.Min(gmin, h);
                if (Math.Abs(lat) > 80) continue;
                const double step = 0.1;
                var dy = (H(lat + step, lon) - H(lat - step, lon)) / (2 * step * Math.PI / 180 * radius);
                var dx = (H(lat, lon + step) - H(lat, lon - step)) / (2 * step * Math.PI / 180 * radius * Math.Cos(lat * Math.PI / 180));
                slopes.Add(Math.Atan(Math.Sqrt(dx * dx + dy * dy)) * 180 / Math.PI);
            }
        for (var i = 0; i < n; i++)
            _out.WriteLine($"BODY {body} {map.Attributes[i].Name,-26} pts {cnt[i],6} mean {sum[i] / Math.Max(cnt[i], 1):F0} min {mn[i]:F0} max {mx[i]:F0}");
        var nz = new List<double>();
        for (var la = -89.5; la < 90; la += 1)
            for (var lo = -179.5; lo < 180; lo += 1)
                nz.Add(cat.ProceduralTerrains[body].ElevationMetres(la * Math.PI / 180, lo * Math.PI / 180));
        nz.Sort();
        _out.WriteLine($"BODY {body} noise p1/p10/p50/p90/p99 {nz[nz.Count / 100]:F0}/{nz[nz.Count / 10]:F0}/{nz[nz.Count / 2]:F0}/{nz[nz.Count * 9 / 10]:F0}/{nz[nz.Count * 99 / 100]:F0}");
        slopes.Sort(); all.Sort();
        _out.WriteLine($"BODY {body} range {gmin:F0}..{gmax:F0} (span {gmax - gmin:F0}) max at lat {gmaxLat} lon {gmaxLon}; height p10/p50/p90 {all[all.Count / 10]:F0}/{all[all.Count / 2]:F0}/{all[all.Count * 9 / 10]:F0}");
        var p90 = slopes[slopes.Count * 9 / 10];
        _out.WriteLine($"BODY {body} slope p50/p90/p99 {slopes[slopes.Count / 2]:F1}/{p90:F1}/{slopes[slopes.Count * 99 / 100]:F1} deg; bound {sampler.MaximumProceduralElevationMetres(body):F0}");
        Assert.True(sampler.MaximumProceduralElevationMetres(body) >= gmax, "the mesh bound must cover the tallest point");
        double Mean(string name) { var i = Array.FindIndex(map.Attributes.ToArray(), a => a.Name == name); return sum[i] / cnt[i]; }
        switch (body)
        {
            case 4:
                Assert.True(Mean("Lowlands") < Mean("Midlands") && Mean("Midlands") < Mean("Highlands"));
                Assert.InRange(p90, 18, 35);
                break;
            case 9:
                Assert.InRange(gmax - gmin, 12.35e3, 13.15e3);
                Assert.True(Mean("Lowlands") < Mean("Midlands") && Mean("Midlands") < Mean("Central Mountain Range"));
                Assert.True(Mean("Polar Lowlands") < Mean("Midlands"));
                Assert.InRange(p90, 8, 22);
                break;
            case 15:
                Assert.InRange(gmax, 21000, BodyTopographyTop);
                Assert.True(sampler.TryGetElevationMetres(body, SmallBodyTopography.BopPeakLatDeg * Math.PI / 180, SmallBodyTopography.BopPeakLonDeg * Math.PI / 180, out var peak));
                Assert.InRange(peak, SmallBodyTopography.BopPeakMetres - 1, SmallBodyTopography.BopPeakMetres + 1);
                Assert.True(Mean("Valley") < Mean("Slopes") && Mean("Slopes") < Mean("Peaks"));
                Assert.InRange(p90, 22, 45);
                break;
            case 16:
                Assert.InRange(gmax, 3900, 4700);
                Assert.True(Mean("Lowlands") < Mean("Midlands") && Mean("Midlands") < Mean("Highlands"));
                Assert.InRange(p90, 15, 35);
                break;
        }
    }
}
