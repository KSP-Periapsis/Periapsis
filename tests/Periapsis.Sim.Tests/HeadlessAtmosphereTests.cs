using Periapsis.Headless;
using Periapsis.Sim.Config;

namespace Periapsis.Sim.Tests;

public class HeadlessAtmosphereTests
{
    private static string FindDemoBodies()
    {
        foreach (var c in HeadlessSession.EnumerateContentCandidates("demo-bodies.cfg"))
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException("content/demo-bodies.cfg not found.");
    }

    [Fact]
    public void Demo_body_2_builds_atmosphere_from_catalogue()
    {
        var cat = BodyCatalogueConfig.Parse(File.ReadAllText(FindDemoBodies()));
        Assert.True(cat.Atmospheres.TryGetValue(2, out var atm));
        Assert.True(atm.SeaLevelDensity > 0);
        Assert.True(atm.ScaleHeight > 0);
        Assert.True(atm.TopAltitude > 0);
        // 15 km is well inside atmTop=70 km
        var sample = atm.SampleRadialDistance(atm.BodyRadius + 15_000);
        Assert.True(sample.Density > 0);
        // 200 km above top → vacuum
        var high = atm.SampleRadialDistance(atm.BodyRadius + 200_000);
        Assert.Equal(0, high.Density, precision: 12);
    }

    [Fact]
    public void Low_alt_atmosphere_coast_slower_than_vacuum()
    {
        const double alt = 15_000;
        const double dt = 0.5;
        const int steps = 20;

        var vacuum = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: false,
            altitudeAboveSurface: alt);

        var aero = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: true,
            altitudeAboveSurface: alt);

        Assert.NotNull(aero.Atmosphere);
        Assert.Null(vacuum.Atmosphere);
        Assert.NotNull(aero.Aero);

        var v0 = vacuum.Flight!.ActivePhysics!.Value.Velocity.Magnitude;
        Assert.True(v0 > 1000);

        for (var i = 0; i < steps; i++)
        {
            vacuum.Step(dt);
            aero.Step(dt);
        }

        var vVac = vacuum.Flight!.ActivePhysics!.Value.Velocity.Magnitude;
        var vAero = aero.Flight!.ActivePhysics!.Value.Velocity.Magnitude;
        Assert.True(double.IsFinite(vAero) && vAero > 0, $"aero speed blew up: {vAero}");
        Assert.True(vAero < vVac - 0.5,
            $"Expected atmosphere drag to reduce speed: aero={vAero} vacuum={vVac}");
    }

    [Fact]
    public void High_alt_atmosphere_matches_vacuum_speed()
    {
        const double alt = 200_000;
        var vacuum = HeadlessSession.Create(
            preferDemoCraft: true, physicsMode: true, burnSeconds: 0,
            enableHandoff: false, useAtmosphere: false, altitudeAboveSurface: alt);
        var aero = HeadlessSession.Create(
            preferDemoCraft: true, physicsMode: true, burnSeconds: 0,
            enableHandoff: false, useAtmosphere: true, altitudeAboveSurface: alt);

        for (var i = 0; i < 5; i++)
        {
            vacuum.Step(1.0);
            aero.Step(1.0);
        }

        var vVac = vacuum.Flight!.ActivePhysics!.Value.Velocity.Magnitude;
        var vAero = aero.Flight!.ActivePhysics!.Value.Velocity.Magnitude;
        Assert.Equal(vVac, vAero, precision: 3);
    }

    [Fact]
    public void Atmosphere_without_atm_fields_throws()
    {
        // Body id 1 (star) has no atmosphere in demo catalogue
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                bodyId: 1,
                preferDemoCraft: true,
                physicsMode: true,
                useAtmosphere: true));
        Assert.Contains("atmosphere", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Default_physics_without_atmosphere_flag_is_vacuum()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true, physicsMode: true, burnSeconds: 0, enableHandoff: false);
        Assert.Null(session.Atmosphere);
    }
}
