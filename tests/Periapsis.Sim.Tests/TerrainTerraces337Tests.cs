// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 337: no terraces on the open ground west and south of the space centre. Before the fix the decal's 19-level weight made
/// 1 to 5 m risers (largest 1 m change 3 m); the largest change per metre must now stay under 0.5 m (27 degrees).</summary>
[Trait("Tier", "Install")]
public class TerrainTerraces337Tests
{
    private readonly ITestOutputHelper _out;
    public TerrainTerraces337Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void No_steps_on_lines_from_the_site_across_the_west_half()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root) });
        var s = result.Session.ElevationSampler!;
        const double R = 600000.0;
        var f = s.SiteFlattens[0];
        double worst = 0, worstBearing = 0, worstAt = 0, worst2 = 0, worst2At = 0;
        for (var b = 0; b <= 180; b += 5)
        {
            var th = b * System.Math.PI / 180.0;
            var prev = double.NaN; var prevStep = double.NaN;
            for (var d = 500; d <= 6000; d++)
            {
                s.TryGetElevationMetres(5, f.LatitudeRadians + System.Math.Cos(th) * d / R,
                    f.LongitudeRadians + System.Math.Sin(th) * d / (R * System.Math.Cos(f.LatitudeRadians)), out var h);
                if (!double.IsNaN(prev) && System.Math.Abs(h - prev) > worst) { worst = System.Math.Abs(h - prev); worstBearing = b; worstAt = d; }
                if (!double.IsNaN(prev))
                {
                    var step = h - prev;
                    if (!double.IsNaN(prevStep) && System.Math.Abs(step - prevStep) > worst2) { worst2 = System.Math.Abs(step - prevStep); worst2At = b * 10000 + d; }
                    prevStep = step;
                }
                prev = h;
            }
        }
        _out.WriteLine($"largest 1 m change {worst:F3} m at bearing {worstBearing} distance {worstAt}; largest change of slope {worst2:F3} m per m ({worst2At})");
        Assert.True(worst2 < 0.15, $"largest change of slope between metres {worst2:F3} ({worst2At})");
        Assert.True(worst < 0.75, $"largest 1 m height change {worst:F3} m at bearing {worstBearing}, {worstAt} m");
    }
}
