// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 238: the home body's elevation-map scale fitted against the reference grid
/// (<c>docs/observations/data/OBS-2026-10-14-terrain-grid.csv</c>, 2,121 points, `[P]`). Corpus-gated.
/// Sampling convention: elevation longitude = 90 degrees - geodetic longitude, the sampler's own 4x4 filter
/// (the one the renderer uses), no sea-level correction.
/// </summary>
[Trait("Tier", "Install")]
public class TerrainHeightFitTests
{
    private readonly ITestOutputHelper _out;
    public TerrainHeightFitTests(ITestOutputHelper o) => _out = o;

    private sealed record Row(double Lat, double Lon, double Altitude, double Map, double Detail);

    private static List<Row> LoadGrid()
    {
        var dir = AppContext.BaseDirectory;
        string? path = null;
        for (var d = new DirectoryInfo(dir); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "docs", "observations", "data", "OBS-2026-10-14-terrain-grid.csv");
            if (File.Exists(p)) { path = p; break; }
        }
        Assert.NotNull(path);
        double P(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        return File.ReadAllLines(path!)
            .Where(l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith("set,"))
            .Select(l => l.Split(','))
            .Select(r => new Row(P(r[1]), P(r[2]), P(r[3]), P(r[5]), P(r[6])))
            .ToList();
    }

    private static (double A, double B, double R2) Linear(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < x.Count; i++)
        {
            sxy += (x[i] - mx) * (y[i] - my);
            sxx += (x[i] - mx) * (x[i] - mx);
            syy += (y[i] - my) * (y[i] - my);
        }
        double a = sxy / sxx;
        return (a, my - a * mx, sxy * sxy / (sxx * syy));
    }

    private static double Percentile(IEnumerable<double> v, double q)
    {
        var s = v.OrderBy(t => t).ToArray();
        return s[(int)Math.Round(q * (s.Length - 1))];
    }

    [InstallFact]
    public void Map_layer_fits_the_stored_scale_and_the_code_constants_equal_it()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var sf = SerializedFile.Parse(File.ReadAllBytes(Path.Combine(root, "KSP_x64_Data", "sharedassets9.assets")));
        var binding = Assert.Single(BodyHeightMapCatalog.ReadAll(sf), b => b.Map.Name == "kerbin_height_new");
        Assert.True(Math.Abs(binding.A - BodyElevationSampler.HomeMapScaleMetres) < 1e-6);
        Assert.True(Math.Abs(binding.B - BodyElevationSampler.HomeMapOffsetMetres) < 1e-6);

        var sampler = BodyElevationSampler.Build(sf);
        var grid = LoadGrid();
        Assert.Equal(2121, grid.Count);

        var x = new List<double>(); var y = new List<double>();
        foreach (var r in grid)
        {
            double lat = r.Lat * Math.PI / 180.0, lon = (90.0 - r.Lon) * Math.PI / 180.0;
            Assert.True(sampler.TryGetElevationMetres(5, lat, lon, out var m));
            x.Add((m - binding.B) / binding.A); // the filtered byte / 255
            y.Add(r.Map);
        }
        var (a, b, r2) = Linear(x, y);
        var res = x.Select((v, i) => y[i] - (v * BodyElevationSampler.HomeMapScaleMetres
            + BodyElevationSampler.HomeMapOffsetMetres)).ToArray();
        _out.WriteLine($"map fit: A={a:F1} B={b:F1} R2={r2:F5}; with code constants residual rms "
            + $"{Math.Sqrt(res.Select(v => v * v).Average()):F1} m, p95 |r| {Percentile(res.Select(Math.Abs), 0.95):F1} m, "
            + $"max |r| {res.Max(Math.Abs):F1} m, n={grid.Count}");

        Assert.True(r2 >= 0.99, $"R2 {r2}");
        Assert.True(Math.Abs(a - BodyElevationSampler.HomeMapScaleMetres) < 50, $"A {a}");
        Assert.True(Math.Abs(b - BodyElevationSampler.HomeMapOffsetMetres) < 50, $"B {b}");
    }

    [InstallFact]
    public void Procedural_detail_is_mostly_not_a_function_of_the_map_height()
    {
        var grid = LoadGrid();
        var h = grid.Select(r => r.Map).ToArray();
        var d = grid.Select(r => r.Detail).ToArray();

        // 100 m bins of map height, each predicting the bin's mean detail: the strongest height-only model.
        var means = h.Select((v, i) => (bin: Math.Floor(v / 100), i)).GroupBy(t => t.bin)
            .ToDictionary(g => g.Key, g => g.Average(t => d[t.i]));
        double dm = d.Average();
        double var = d.Select(v => (v - dm) * (v - dm)).Average();
        double resVar = h.Select((v, i) => Math.Pow(d[i] - means[Math.Floor(v / 100)], 2)).Average();
        double explained = 1 - resVar / var;

        double rmsNone = Math.Sqrt(grid.Select(r => Math.Pow(r.Map - r.Altitude, 2)).Average());
        double rmsMean = Math.Sqrt(grid.Select(r => Math.Pow(r.Map + dm - r.Altitude, 2)).Average());
        _out.WriteLine($"detail mean {dm:F1} m, sd {Math.Sqrt(var):F1} m; height-binned explains {explained:P1}; "
            + $"altitude rms error: map only {rmsNone:F1} m, map + constant mean detail {rmsMean:F1} m");

        // Plan 238 rule: a deterministic detail model is applied only when it explains at least half.
        Assert.True(explained < 0.5, "a height-only detail model now explains >= 50 %: apply it (plan 238 step 2)");
    }
}
