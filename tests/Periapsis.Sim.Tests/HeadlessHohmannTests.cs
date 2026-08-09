using Periapsis.Headless;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class HeadlessHohmannTests
{
    [Fact]
    public void Hohmann_200km_to_400km_near_circular()
    {
        // Demo body 2: R=600_000; start alt 200 km → r1=800 km; target alt 400 km → r2=1e6
        const double R = 600_000;
        const double targetAlt = 400_000;
        const double r2 = R + targetAlt;

        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: false,
            altitudeAboveSurface: 200_000,
            hohmannToAlt: targetAlt);

        Assert.False(session.HohmannExecuted);
        session.ExecuteHohmannToAltitude();
        Assert.True(session.HohmannExecuted);

        var el = session.CurrentElements!.Value;
        Assert.True(el.Eccentricity < 1e-4, $"e={el.Eccentricity}");
        Assert.True(System.Math.Abs(el.SemiMajorAxis - r2) / r2 < 1e-4,
            $"sma={el.SemiMajorAxis} expected ~{r2}");
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(el));

        // Further rails steps keep SMA
        session.Step(1.0);
        session.Step(1.0);
        Assert.Equal(el.SemiMajorAxis, session.CurrentElements!.Value.SemiMajorAxis, precision: 2);
        Assert.True(session.CurrentUniversalTime > 0);
    }

    [Fact]
    public void Hohmann_plus_physics_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                preferDemoCraft: true,
                physicsMode: true,
                burnSeconds: 0,
                hohmannToAlt: 400_000));
    }

    [Fact]
    public void Hohmann_plus_dv_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                preferDemoCraft: true,
                physicsMode: false,
                dvPrograde: 1,
                hohmannToAlt: 400_000));
    }

    [Fact]
    public void Hohmann_rejects_outside_soi()
    {
        // body 2 SOI ~ 84e6; R+alt huge
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            altitudeAboveSurface: 200_000,
            hohmannToAlt: 1e12);
        Assert.Throws<InvalidOperationException>(() => session.ExecuteHohmannToAltitude());
    }
}
