using Periapsis.Headless;
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Tests;

public class HeadlessThermalTests
{
    [Fact]
    public void Thermal_without_physics_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(preferDemoCraft: true, useThermal: true, physicsMode: false));
    }

    [Fact]
    public void Physics_thermal_short_run_finite_temp()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: true,
            altitudeAboveSurface: 15_000,
            useThermal: true);

        Assert.True(session.ThermalEnabled);
        Assert.NotNull(session.Thermal);
        var t0 = session.Thermal!.Value.Temperature;
        Assert.True(double.IsFinite(t0));

        for (var i = 0; i < 10; i++)
            session.Step(0.5);

        Assert.NotNull(session.Thermal);
        Assert.True(double.IsFinite(session.Thermal!.Value.Temperature));
        Assert.True(session.Thermal.Value.Temperature >= ThermalModel.MinTemperatureKelvin);
        Assert.Contains("temp=", session.FormatLine());
    }

    [Fact]
    public void Without_thermal_flag_no_temp_state()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false);
        Assert.False(session.ThermalEnabled);
        Assert.Null(session.Thermal);
        session.Step(1.0);
        Assert.DoesNotContain("temp=", session.FormatLine());
    }
}
