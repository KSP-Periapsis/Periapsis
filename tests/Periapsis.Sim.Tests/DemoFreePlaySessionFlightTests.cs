using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

public class DemoFreePlaySessionFlightTests
{
    [Fact]
    public void Default_Step_is_rails_only()
    {
        var session = DemoFreePlaySession.Create();
        Assert.Equal(FlightMode.Rails, session.FlightMode);

        var sma0 = session.World.Vessels[0].Vessel.Elements.SemiMajorAxis;
        var mass0 = session.PrimaryInventory!.TotalMass;

        session.Step(10.0);

        Assert.Equal(FlightMode.Rails, session.FlightMode);
        Assert.Equal(10.0, session.UniversalTime, precision: 6);
        Assert.Equal(sma0, session.World.Vessels[0].Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(mass0, session.PrimaryInventory.TotalMass, precision: 9);
    }

    [Fact]
    public void Throttle_one_prograde_raises_sma_and_drains()
    {
        var session = DemoFreePlaySession.Create();
        var sma0 = session.World.Vessels[0].Vessel.Elements.SemiMajorAxis;
        var mass0 = session.PrimaryInventory!.TotalMass;
        Assert.True(mass0 > 0);

        session.SetControls(session.CurrentControls with { Throttle = 1 });
        session.Step(5.0);

        var sma1 = session.World.Vessels[0].Vessel.Elements.SemiMajorAxis;
        var inv = session.World.Vessels[0].Inventory!;
        Assert.True(sma1 > sma0, $"SMA should rise: {sma0} → {sma1}");
        Assert.True(inv.TotalMass < mass0, $"wet mass should drop: {mass0} → {inv.TotalMass}");
        Assert.Equal(inv.TotalMass, session.PrimaryInventory!.TotalMass, precision: 12);
        Assert.Equal(session.UniversalTime, session.World.Vessels[0].Vessel.UniversalTime, precision: 9);
    }

    [Fact]
    public void Half_throttle_burns_less_propellant_than_full()
    {
        const double dt = 4.0;
        var full = DemoFreePlaySession.Create();
        var half = DemoFreePlaySession.Create();
        var mass0 = full.PrimaryInventory!.TotalMass;

        full.SetControls(full.CurrentControls with { Throttle = 1 });
        half.SetControls(half.CurrentControls with { Throttle = 0.5 });
        full.Step(dt);
        half.Step(dt);

        var burnedFull = mass0 - full.PrimaryInventory!.TotalMass;
        var burnedHalf = mass0 - half.PrimaryInventory!.TotalMass;
        Assert.True(burnedFull > 0, "full throttle should burn propellant");
        Assert.True(burnedHalf > 0, "half throttle should burn propellant");
        Assert.True(burnedHalf < burnedFull, $"half {burnedHalf} should be less than full {burnedFull}");
        Assert.Equal(0.5, burnedHalf / burnedFull, precision: 2);
    }

    [Fact]
    public void Rails_warp_does_not_run_the_engine()
    {
        var session = DemoFreePlaySession.Create();
        var sma0 = session.World.Vessels[0].Vessel.Elements.SemiMajorAxis;
        var mass0 = session.PrimaryInventory!.TotalMass;

        session.SetControls(session.CurrentControls with { Throttle = 1 });
        session.Step(10.0, warpRate: 10);

        Assert.Equal(FlightMode.Rails, session.FlightMode);
        Assert.Equal(10.0, session.UniversalTime, precision: 6);
        Assert.Equal(sma0, session.World.Vessels[0].Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(mass0, session.PrimaryInventory.TotalMass, precision: 9);
        Assert.Equal(1, session.CurrentControls.Throttle, precision: 12);
    }

    [Fact]
    public void Physics_then_rails_warp_drops_engine_and_coasts()
    {
        var session = DemoFreePlaySession.Create();
        session.SetControls(session.CurrentControls with { Throttle = 1 });
        session.Step(2.0, warpRate: 1);
        Assert.Equal(FlightMode.Physics, session.FlightMode);

        var smaBurn = session.World.Vessels[0].Vessel.Elements.SemiMajorAxis;
        var massBurn = session.PrimaryInventory!.TotalMass;

        session.Step(20.0, warpRate: 100);
        Assert.Equal(FlightMode.Rails, session.FlightMode);
        Assert.Equal(22.0, session.UniversalTime, precision: 6);
        Assert.Equal(smaBurn, session.World.Vessels[0].Vessel.Elements.SemiMajorAxis, precision: 3);
        Assert.Equal(massBurn, session.PrimaryInventory.TotalMass, precision: 9);
    }
}
