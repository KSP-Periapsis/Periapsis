// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 347: a body with procedural terrain and no height map has ground to rest on, and contact is that ground, also where it dips below the datum.</summary>
[Trait("Tier", "Install")]
public class ProceduralBodies347Tests
{
    private readonly ITestOutputHelper _out;
    public ProceduralBodies347Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Contact_follows_a_procedural_ground_below_the_datum_and_keeps_the_floor_on_a_mapped_body()
    {
        var sampler = BodyElevationSampler.BuildFromBindings(System.Array.Empty<HeightBinding>());
        // Offset -700 under a 300 m term: the ground is everywhere below the datum.
        sampler.SetProceduralTerrain(16, new ProceduralBodyTerrain(16, new ProceduralHeightTerm[]
        {
            new RollingNoiseTerm(10, 5, 300, 4, 0.5, 2),
            new OffsetTerm(80, -700),
        }));
        var body = new BodyRecord(Id: 16, Mu: 1.0e9, SphereOfInfluenceRadius: 1e6, ParentId: 11, EquatorialRadius: 44_000, RotationPeriod: null);
        Assert.False(sampler.FloorsContactAtDatum(16));
        for (int i = 0; i < 20; i++)
        {
            var lat = -1.2 + i * 0.12; var lon = -3.0 + i * 0.3;
            Assert.True(sampler.TryGetRenderElevationMetres(16, lat, lon, out var elevation));
            Assert.InRange(elevation, -700.0, -399.0);
            Assert.Equal(44_000 + elevation, SurfaceQuery.ContactRadius(body, sampler, lat, lon), 6);
        }

        // A body that is not procedural keeps the old rule: no map and no terrain means no floor change (the radius).
        var plain = new BodyRecord(Id: 3, Mu: 1.0e9, SphereOfInfluenceRadius: 1e6, ParentId: 1, EquatorialRadius: 700_000, RotationPeriod: null);
        Assert.True(sampler.FloorsContactAtDatum(3));
        Assert.Equal(700_000, SurfaceQuery.ContactRadius(plain, sampler, 0.2, 0.3), 6);
    }

    [InstallFact]
    public void Install_contact_equals_the_drawn_ground_on_all_five_procedural_bodies()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root) });
        var sampler = result.Session.ElevationSampler!;
        var bodies = result.Session.DebugBodies().ToDictionary(b => b.Id);
        double deepestAnywhere = 0;
        foreach (var id in new[] { 4, 7, 9, 15, 16 })
        {
            var body = bodies[id];
            Assert.True(sampler.HasTerrain(id), $"body {id} has terrain");
            int total = 0, differ = 0;
            double worst = 0, deepest = 0, highest = double.MinValue;
            for (var lat = -85; lat <= 85; lat += 5)
                for (var lon = -180; lon < 180; lon += 5)
                {
                    var la = lat * System.Math.PI / 180.0; var lo = lon * System.Math.PI / 180.0;
                    Assert.True(sampler.TryGetRenderElevationMetres(id, la, lo, out var elevation));
                    total++;
                    deepest = System.Math.Min(deepest, elevation);
                    highest = System.Math.Max(highest, elevation);
                    var gap = SurfaceQuery.ContactRadius(body, sampler, la, lo) - (body.EquatorialRadius!.Value + elevation);
                    if (System.Math.Abs(gap) > 0.001) differ++;
                    worst = System.Math.Max(worst, System.Math.Abs(gap));
                }
            deepestAnywhere = System.Math.Min(deepestAnywhere, deepest);
            _out.WriteLine($"body {id}: {total} points, ground {deepest:F0} .. {highest:F0} m, mean {sampler.GetProceduralTerrain(id)!.MeanMetres():F0} m of radius {body.EquatorialRadius:F0} m, bound {sampler.MaximumProceduralElevationMetres(id):F0} m, contact differs from the drawn ground at {differ}, largest gap {worst:F3} m");
            Assert.Equal(0, differ);
        }
        _out.WriteLine($"deepest ground over the five bodies: {deepestAnywhere:F1} m");
    }

    [InstallFact]
    public void Install_generated_session_turns_the_procedural_bodies_with_their_stored_day()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root) });
        var bodies = result.Session.DebugBodies().ToDictionary(b => b.Id);
        var sf = SerializedFile.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "KSP_x64_Data", "sharedassets9.assets")));
        var stored = BodyRotationReader.ReadStoredPeriods(sf);
        // Stored periods (docs/15 section 11): ids 7 and 4 turn at theirs; ids 15 and 16 carry the synchronous flag (plan 667) and turn once per orbit, as does id 9.
        foreach (var id in new[] { 7, 4 })
            Assert.Equal(stored[StockBodyConfigGenerator.GetBodyName(id)!], bodies[id].RotationPeriod!.Value, 6);
        Assert.InRange(bodies[15].RotationPeriod!.Value, 544_506, 544_508);
        Assert.InRange(bodies[16].RotationPeriod!.Value, 901_902, 901_904);
        Assert.InRange(bodies[9].RotationPeriod!.Value, 10_000, 1_000_000);
        Assert.NotEqual(100.0, bodies[9].RotationPeriod!.Value);
    }
}
