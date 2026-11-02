// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Scanning;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1406: the anomaly positions of the install and what the scans reveal of them.</summary>
public class AnomalySourceTests
{
    private readonly ITestOutputHelper _out;

    public AnomalySourceTests(ITestOutputHelper output) => _out = output;

    private static SurfaceObjectRecord Record(string name, int bodyId, float x, float y, float z) => new()
    {
        Name = name, BodyName = "B", BodyId = bodyId, IsStaticObject = true, Placement = SurfaceObjectPlacement.DirectionVector, DirectionVector = (x, y, z),
    };

    [Fact]
    public void Facilities_AreLeftOut_AndStateFollowsTheBits()
    {
        var bodies = new[] { new BodyRecord(5, 1e10, 1e9, null, 600_000) { Name = "Kerbin" } };
        var records = new[] { Record("Monolith00", 5, 1, 0, 0), Record("KSC", 5, 0, 1, 0), Record("Cove_Launch_Site", 5, 0, 0, 1), Record("CommNetDish", 5, 0, 1, 1) };
        var catalogue = AnomalyCatalogue.FromInstall(records, bodies);
        var a = Assert.Single(catalogue.All);
        Assert.Equal("Kerbin/Monolith00", a.Id);
        // Scene +x is body +x: the equator, geodetic longitude 0.
        Assert.True(System.Math.Abs(a.LatitudeDegrees) < 1e-9 && System.Math.Abs(a.GeodeticLongitudeDegrees) < 1e-9);
        var store = new ScanCoverageStore();
        Assert.Equal(AnomalyReveal.Hidden, AnomalyCatalogue.Reveal(store, a));
        store.Mark("Kerbin", AnomalyCatalogue.AnomalyBit, ScanCoverage.XOf(a.ElevationLongitudeDegrees), ScanCoverage.YOf(a.LatitudeDegrees));
        Assert.Equal(AnomalyReveal.Known, AnomalyCatalogue.Reveal(store, a));
        store.Mark("Kerbin", AnomalyCatalogue.DetailBit, ScanCoverage.XOf(a.ElevationLongitudeDegrees), ScanCoverage.YOf(a.LatitudeDegrees));
        Assert.Equal(AnomalyReveal.Detailed, AnomalyCatalogue.Reveal(store, a));
    }

    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_AnomalyCountsPerBody()
    {
        var records = SurfaceObjectCatalogue.ReadInstall(KspCorpus.InstallRootRequired);
        Assert.NotNull(records);
        var bodies = StockBodyConfigGenerator.BodyIdByName.Select(kv => new BodyRecord(kv.Value, 1e10, 1e9, null, 600_000) { Name = kv.Key }).ToList();
        var catalogue = AnomalyCatalogue.FromInstall(records, bodies);
        var perBody = catalogue.All.GroupBy(a => a.BodyName).ToDictionary(g => g.Key, g => g.Count());
        _out.WriteLine($"{catalogue.All.Count} anomalies of {records!.Count} placed records: " + string.Join(", ", perBody.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value)));
        Assert.Equal(43, catalogue.All.Count);
        Assert.Equal(8, perBody["Kerbin"]);
        Assert.Equal(9, perBody["Mun"]);
        Assert.Equal(5, perBody["Duna"]);
        foreach (var a in catalogue.All)
            Assert.True(System.Math.Abs(a.LatitudeDegrees) <= 90 && System.Math.Abs(a.GeodeticLongitudeDegrees) <= 180);
    }
}
