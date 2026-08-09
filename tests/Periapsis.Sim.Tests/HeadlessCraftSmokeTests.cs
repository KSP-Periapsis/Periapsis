using Periapsis.Headless;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Headless session smoke against committed demo craft/parts (relative content discovery).
/// </summary>
public class HeadlessCraftSmokeTests
{
    [Fact]
    public void Headless_loads_demo_craft_and_advances()
    {
        var session = HeadlessSession.Create(preferDemoCraft: true);
        Assert.NotNull(session.CraftSource);
        Assert.NotNull(session.Mass);
        // dry 5.5 + 80 * 0.005 = 5.9 wet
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
        var session = HeadlessSession.Create(preferDemoCraft: false);
        Assert.Null(session.CraftSource);
        session.Step(1.0);
        Assert.Contains("HeadlessProbe", session.FormatLine());
    }

    [Fact]
    public void Headless_physics_burn_decreases_propellant()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 2.0,
            enableHandoff: false);

        Assert.NotNull(session.Inventory);
        var prop0 = session.Inventory!.PropellantMass("LiquidFuel");
        Assert.True(prop0 > 0);

        session.Step(1.0);
        session.Step(1.0);

        var prop1 = session.Inventory.PropellantMass("LiquidFuel");
        Assert.True(prop1 < prop0, $"Expected propellant drop: {prop0} → {prop1}");
        Assert.Equal(5.9 - (prop0 - prop1), session.Mass!.Value, precision: 6);

        var line = session.FormatLine();
        Assert.Contains("mode=Physics", line);
        Assert.Contains("mass=", line);
    }
}
