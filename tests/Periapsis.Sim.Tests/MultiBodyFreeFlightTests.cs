using Periapsis.Headless;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

public class MultiBodyFreeFlightTests
{
    private static string FindDemoBodies()
    {
        foreach (var c in HeadlessSession.EnumerateContentCandidates("demo-bodies.cfg"))
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException("demo-bodies.cfg");
    }

    [Fact]
    public void Demo_layout_planet_moon_geometry()
    {
        var cat = BodyCatalogueConfig.Parse(File.ReadAllText(FindDemoBodies()));
        var bodies = cat.ToList();
        var pos = BodyLayout.DemoLayout(bodies);

        Assert.True(pos.ContainsKey(1));
        Assert.True(pos.ContainsKey(2));
        Assert.True(pos.ContainsKey(3));
        Assert.Equal(Vec3.Zero, pos[1]);

        var planet = cat[2];
        var moon = cat[3];
        var d = (pos[3] - pos[2]).Magnitude;
        Assert.True(d < planet.SphereOfInfluenceRadius, "moon centre must be inside planet SOI");
        Assert.True(d > moon.SphereOfInfluenceRadius, "planet centre outside moon SOI");
    }

    [Fact]
    public void SelectDominant_near_moon_is_3()
    {
        var cat = BodyCatalogueConfig.Parse(File.ReadAllText(FindDemoBodies()));
        var bodies = cat.ToList();
        var pos = BodyLayout.DemoLayout(bodies);
        var nearMoon = pos[3] + new Vec3(50_000, 0, 0);
        Assert.Equal(3, SphereOfInfluence.SelectDominant(bodies, nearMoon, pos));
    }

    [Fact]
    public void SelectDominant_planet_leo_is_2()
    {
        var cat = BodyCatalogueConfig.Parse(File.ReadAllText(FindDemoBodies()));
        var bodies = cat.ToList();
        var pos = BodyLayout.DemoLayout(bodies);
        var R = cat[2].EquatorialRadius!.Value;
        var leo = pos[2] + new Vec3(R + 200_000, 0, 0);
        Assert.Equal(2, SphereOfInfluence.SelectDominant(bodies, leo, pos));
    }

    [Fact]
    public void Headless_body_3_circular_spawn()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            bodyId: 3,
            altitudeAboveSurface: 50_000);
        Assert.Equal(3, session.PrimaryBodyId);
        Assert.Equal(3, session.World.Bodies.Count); // full hierarchy
        var a = session.CurrentElements!.Value.SemiMajorAxis;
        Assert.Equal(200_000 + 50_000, a, precision: 1);
        Assert.Contains("body=3", session.FormatLine());
    }

    [Fact]
    public void Headless_body_2_leo_no_soi_flip_short_coast()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            bodyId: 2,
            altitudeAboveSurface: 200_000);
        Assert.Equal(2, session.PrimaryBodyId);
        for (var i = 0; i < 20; i++)
            session.Step(1.0);
        Assert.Equal(2, session.PrimaryBodyId);
    }

    [Fact]
    public void Near_body_3_changes_dominant_from_2()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            bodyId: 2,
            altitudeAboveSurface: 200_000);
        Assert.Equal(2, session.PrimaryBodyId);

        session.PlaceNearBody(3, altitudeAboveSurface: 50_000);
        Assert.Equal(3, session.PrimaryBodyId);
        Assert.Equal(250_000, session.CurrentElements!.Value.SemiMajorAxis, precision: 1);
        Assert.Contains("body=3", session.FormatLine());
    }

    [Fact]
    public void Near_body_via_create_flag()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            nearBodyId: 3);
        Assert.Equal(3, session.PrimaryBodyId);
    }
}
