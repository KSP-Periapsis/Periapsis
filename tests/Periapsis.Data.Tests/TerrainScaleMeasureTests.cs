// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 192 M1 measurement (no scale assertions): for each reference point, the home body's raw elevation
/// texels around it and what the sampler's current formula gives. Skipped without an install.
/// </summary>
[Trait("Tier", "Install")]
public class TerrainScaleMeasureTests
{
    private readonly ITestOutputHelper _out;
    public TerrainScaleMeasureTests(ITestOutputHelper o) => _out = o;

    private static readonly (double Lat, double Lon, double Ref)[] Points =
    {
        (61.5996, 46.3308, 6767.83),
        (61.6130, 46.1143, 6602.99),
        (-74.4001, -17.5425, 6583.41),
        (-6.5940, 113.6160, 6438.37),
        (-74.2500, -52.5500, 3.47),
        (-0.0972, -74.5577, 64.78),
        (0.0, 0.0, -846.72),
    };

    [InstallFact]
    public void Print_raw_texels_and_current_altitude_at_reference_points()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var sf = SerializedFile.Parse(File.ReadAllBytes(Path.Combine(root, "KSP_x64_Data", "sharedassets9.assets")));
        var bindings = BodyHeightMapCatalog.ReadAll(sf);
        var binding = Assert.Single(bindings, b => b.Map.Name == "kerbin_height_new");
        var map = binding.Map;
        Assert.Equal(1, map.BytesPerTexel);

        var sampler = BodyElevationSampler.Build(sf);
        var shifted = BodyElevationSampler.Build(sf);
        double shift = BodyElevationSampler.HomeSeaLevelByteShift / 255.0 * binding.A;
        shifted.SetSeaLevelCorrection(map.Name, shift);

        _out.WriteLine($"map: {map.Name}, {map.Width} x {map.Height}, bytesPerTexel {map.BytesPerTexel}, payload {map.Payload.Length}");
        _out.WriteLine("convention: elevation lon = 90deg - geodetic lon (rad). u = lon/(2pi) + EquirectMap.UOffset("
            + EquirectMap.UOffset + "), wrapped to [0,1); v = 0.5 + lat/pi clamped (south pole = 0); "
            + "fx = u*W - 0.5, fy = v*H - 0.5 (texel centres at integers); payload row-major, row index = y, v=0 -> row 0; "
            + "sampler uses a 4x4 Mitchell-Netravali (B=1,C=0) blur, not bilinear.");
        _out.WriteLine($"formula: metres = filteredByte/255 * A + B + seaLevelCorrection; A = {binding.A}, B = {binding.B}");
        _out.WriteLine($"default sea-level correction in BodyElevationSampler.Build: 0 (host sets it); "
            + $"the Unity loader sets HomeSeaLevelByteShift({BodyElevationSampler.HomeSeaLevelByteShift})/255*A = {shift:F3} m");
        _out.WriteLine($"zero-metre byte under formula (-B/A*255) = {-binding.B / binding.A * 255.0:F2}");
        _out.WriteLine("decals on body: " + string.Join(", ", sampler.Decals.Select(d => d.Map.Name)));
        _out.WriteLine("");

        foreach (var (latDeg, lonDeg, reference) in Points)
        {
            double lat = latDeg * Math.PI / 180.0;
            double lon = (90.0 - lonDeg) * Math.PI / 180.0;

            double u = EquirectMap.U(lon);
            u -= Math.Floor(u);
            double v = Math.Clamp(EquirectMap.V(lat), 0.0, 1.0);
            double fx = u * map.Width - 0.5;
            double fy = v * map.Height - 0.5;

            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            double tx = fx - x0, ty = fy - y0;
            byte T(int x, int y)
            {
                int tx2 = ((x % map.Width) + map.Width) % map.Width;
                int ty2 = Math.Clamp(y, 0, map.Height - 1);
                return map.Payload[ty2 * map.Width + tx2];
            }
            byte b00 = T(x0, y0), b10 = T(x0 + 1, y0), b01 = T(x0, y0 + 1), b11 = T(x0 + 1, y0 + 1);
            double bil = (b00 * (1 - tx) + b10 * tx) * (1 - ty) + (b01 * (1 - tx) + b11 * tx) * ty;

            Assert.True(sampler.TryGetElevationMetres(5, lat, lon, out var cur));
            Assert.True(shifted.TryGetElevationMetres(5, lat, lon, out var curShifted));

            _out.WriteLine($"lat {latDeg,9:F4} lon {lonDeg,9:F4} (elevLon {lon * 180 / Math.PI,9:F4})  ref {reference,9:F2} m");
            _out.WriteLine($"  u {u:F5} v {v:F5}  fx {fx:F3} fy {fy:F3}  base texel ({x0},{y0}) frac ({tx:F3},{ty:F3})");
            _out.WriteLine($"  neighbours (x0,y0)={b00} (x0+1,y0)={b10} (x0,y0+1)={b01} (x0+1,y0+1)={b11}");
            _out.WriteLine($"  bilinear byte {bil:F2}  nearest-texel byte {T((int)Math.Round(fx), (int)Math.Round(fy))}");
            _out.WriteLine($"  current altitude {cur:F2} m (with Unity sea-level shift: {curShifted:F2} m)");
        }
    }
}
