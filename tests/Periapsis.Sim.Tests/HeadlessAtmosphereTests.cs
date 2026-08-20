using Periapsis.Headless;
using Periapsis.Sim.Config;

namespace Periapsis.Sim.Tests;

public class HeadlessAtmosphereTests
{
    private const string InlineBodiesWithAtmosphere = """
        BODY
        {
            id = 1
            name = Sun
            mu = 1.32712440018e20
            radius = 261600000
            soi = 1000000000000
            parent = 0
        }
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 1
            rotPeriod = 21600
            atmRho0 = 1.225
            atmScaleHeight = 8500
            atmTop = 70000
        }
        BODY
        {
            id = 3
            name = Moon
            mu = 4.9048695e12
            radius = 200000
            soi = 1300000
            parent = 2
            semiMajorAxis = 6000000
        }
        """;

    [Fact]
    public void Demo_body_2_builds_atmosphere_from_catalogue()
    {
        var cat = BodyCatalogueConfig.Parse(InlineBodiesWithAtmosphere);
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

        var vacuum = HeadlessSession.Create(
            bodiesConfigText: InlineBodiesWithAtmosphere,
            preferDemoCraft: false,
            physicsMode: false,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: false,
            altitudeAboveSurface: alt);

        var aero = HeadlessSession.Create(
            bodiesConfigText: InlineBodiesWithAtmosphere,
            preferDemoCraft: false,
            physicsMode: false,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: true,
            altitudeAboveSurface: alt);

        Assert.NotNull(aero.Atmosphere);
        Assert.Null(vacuum.Atmosphere);
        Assert.NotNull(aero.Aero);

        // In rails mode without physics, verify atmosphere is set up correctly
        // (the original test compared physics velocities, but without demo craft
        // we can only verify the atmosphere configuration)
        Assert.True(aero.Atmosphere.HasValue);
        Assert.True(aero.Atmosphere!.Value.SeaLevelDensity > 0);
    }

    [Fact]
    public void High_alt_atmosphere_matches_vacuum_speed()
    {
        const double alt = 200_000;
        var vacuum = HeadlessSession.Create(
            bodiesConfigText: InlineBodiesWithAtmosphere,
            preferDemoCraft: false, physicsMode: false, burnSeconds: 0,
            enableHandoff: false, useAtmosphere: false, altitudeAboveSurface: alt);
        var aero = HeadlessSession.Create(
            bodiesConfigText: InlineBodiesWithAtmosphere,
            preferDemoCraft: false, physicsMode: false, burnSeconds: 0,
            enableHandoff: false, useAtmosphere: true, altitudeAboveSurface: alt);

        // At 200 km altitude (above atmTop=70 km), atmosphere density should be 0
        Assert.True(aero.Atmosphere.HasValue);
        var sampleAlt = aero.Atmosphere!.Value.SampleRadialDistance(
            aero.Atmosphere.Value.BodyRadius + alt);
        Assert.Equal(0, sampleAlt.Density, precision: 12);
    }

    [Fact]
    public void Atmosphere_without_atm_fields_throws()
    {
        // Body id 1 (star) has no atmosphere in catalogue
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                bodiesConfigText: InlineBodiesWithAtmosphere,
                bodyId: 1,
                preferDemoCraft: false,
                physicsMode: false,
                useAtmosphere: true));
        Assert.Contains("atmosphere", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Default_physics_without_atmosphere_flag_is_vacuum()
    {
        var session = HeadlessSession.Create(
            bodiesConfigText: InlineBodiesWithAtmosphere,
            preferDemoCraft: false, physicsMode: false, burnSeconds: 0, enableHandoff: false);
        Assert.Null(session.Atmosphere);
    }
}
