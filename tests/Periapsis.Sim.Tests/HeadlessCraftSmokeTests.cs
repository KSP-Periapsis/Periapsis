// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Headless;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Headless session smoke against committed demo craft/parts (relative content discovery).
/// </summary>
public class HeadlessCraftSmokeTests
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
        }
        """;

    [Fact]
    public void Headless_loads_demo_craft_and_advances()
    {
        var session = TestCraftHelper.CreateHeadlessSession();
        Assert.NotNull(session.CraftSource);
        Assert.NotNull(session.Mass);
        // PART text masses are now converted at boundary: 0.0015 t → 1.5 kg, 0.004 t → 4.0 kg.
        // dry = 1.5 + 4.0 = 5.5 kg; propellant = 80 × 0.005 = 0.4 kg; wet = 5.9 kg.
        Assert.Equal(5.9, session.Mass!.Value, precision: 12);
        Assert.Equal(5.5, session.DryMass!.Value, precision: 12);

        session.Step(1.0);
        var line = session.FormatLine();
        Assert.Contains("Demo Probe", line);
        Assert.Contains("mode=Rails", line);
    }

    [Fact]
    public void Headless_probe_flag_path_still_works()
    {
        var session = HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: false);
        // preferDemoCraft: false → no craft file search → probe fallback
        Assert.Null(session.CraftSource);
        session.Step(1.0);
        Assert.Contains("HeadlessProbe", session.FormatLine());
    }

    [Fact]
    public void Headless_physics_burn_decreases_propellant()
    {
        var session = TestCraftHelper.CreateHeadlessSession(
            physicsMode: true,
            burnSeconds: 2.0,
            enableHandoff: false);

        Assert.NotNull(session.Inventory);
        var prop0 = session.Inventory!.PropellantMass("LiquidFuel");
        Assert.True(prop0 > 0);
        var mass0 = session.Mass!.Value;

        session.Step(1.0);
        session.Step(1.0);

        var prop1 = session.Inventory.PropellantMass("LiquidFuel");
        Assert.True(prop1 < prop0, $"Expected propellant drop: {prop0} → {prop1}");
        Assert.Equal(mass0 - (prop0 - prop1), session.Mass!.Value, precision: 6);

        var line = session.FormatLine();
        Assert.Contains("mode=Physics", line);
        Assert.Contains("mass=", line);
    }
}
