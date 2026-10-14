// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Headless;
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Tests;

public class HeadlessThermalTests
{
    const string TestBodies = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
            atmRho0 = 1.225
            atmScaleHeight = 5000
            atmTop = 70000
        }
        """;

    [Fact]
    public void Thermal_without_physics_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: true, useThermal: true, physicsMode: false));
    }

    [Fact]
    public void Physics_thermal_short_run_finite_temp()
    {
        var session = TestCraftHelper.CreateHeadlessSession(
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            useAtmosphere: true,
            altitudeAboveSurface: 15_000,
            useThermal: true,
            bodiesConfigText: TestBodies);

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
        var session = TestCraftHelper.CreateHeadlessSession(
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            bodiesConfigText: TestBodies);
        Assert.False(session.ThermalEnabled);
        Assert.Null(session.Thermal);
        session.Step(1.0);
        Assert.DoesNotContain("temp=", session.FormatLine());
    }
}
