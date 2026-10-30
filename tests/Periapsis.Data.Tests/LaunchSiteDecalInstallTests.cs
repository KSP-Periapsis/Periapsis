// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 066 acceptance on the reference install: the space-centre decal covers the pad and not its
/// antipode, and with it the ground at the pad, a runway end and the decal's inner ring is the observed
/// plateau (OBS-2026-10-03, 64.785 m) with no pinned height. Skipped without an install.
/// </summary>
[Trait("Tier", "Install")]
public class LaunchSiteDecalInstallTests
{
    private readonly ITestOutputHelper _out;
    public LaunchSiteDecalInstallTests(ITestOutputHelper o) => _out = o;

    private const double ObservedPlateauMetres = 64.785;

    // Game (geodetic) latitude/longitude in degrees -> elevation-convention radians (lon -> 90 deg - lon).
    private static (double Lat, double Lon) Elev(double latDeg, double lonDeg) =>
        (latDeg * Math.PI / 180.0, (90.0 - lonDeg) * Math.PI / 180.0);

    [InstallFact]
    public void Space_centre_decal_covers_the_pad_and_holds_the_plateau()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var sf = SerializedFile.Parse(File.ReadAllBytes(Path.Combine(root, "KSP_x64_Data", "sharedassets9.assets")));
        var sampler = BodyElevationSampler.Build(sf);
        var ksc = Assert.Single(sampler.Decals, d => d.Map.Name == "ksc_decal_heightMap");

        var pad = Elev(-0.097208, -74.557676);
        var antipode = Elev(0.097208, -74.557676 + 180.0);
        Assert.Equal(1.0, ksc.CoverageWeight(pad.Lat, pad.Lon));
        Assert.Equal(0.0, ksc.CoverageWeight(antipode.Lat, antipode.Lon));

        foreach (var (name, lat, lon) in new[]
                 {
                     ("pad", -0.097208, -74.557676),
                     ("runway End09 (west)", -0.048613, -74.717653),
                     ("space-centre origin", -0.096910, -74.600388),
                     ("2 km N of the decal centre", -0.099700, -74.600400),
                 })
        {
            var p = Elev(lat, lon);
            Assert.True(sampler.TryGetElevationMetres(LaunchSiteDecalCatalog.HomeBodyId, p.Lat, p.Lon, out var e));
            _out.WriteLine($"{name}: {e:F3} m");
            Assert.InRange(e, ObservedPlateauMetres - 0.5, ObservedPlateauMetres + 0.5);
        }
    }
}
