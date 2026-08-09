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
        Assert.Equal(5.5, session.Mass!.Value, precision: 12);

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
}
