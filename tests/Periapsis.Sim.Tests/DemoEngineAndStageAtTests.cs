using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Headless;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

public class DemoEngineAndStageAtTests
{
    private static string FindContent(string fileName)
    {
        foreach (var c in HeadlessSession.EnumerateContentCandidates(fileName))
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException($"content/{fileName} not found.");
    }

    [Fact]
    public void Demo_parts_engine_module_parses_defaults()
    {
        var cat = PartCatalogue.FromText(File.ReadAllText(FindContent("demo-parts.cfg")));
        Assert.True(cat.ByName.ContainsKey("demo.probeCore"));
        Assert.True(DemoEngineModule.TryFindOnPart(cat.ByName["demo.probeCore"], out var spec));
        Assert.Equal("LiquidFuel", spec.Resource);
        Assert.Equal(250, spec.IspSeconds, precision: 12);
        Assert.Equal(0.059, spec.MassFlowKgPerSec, precision: 12);

        var craft = CraftDocument.Parse(File.ReadAllText(FindContent("demo-craft.craft")));
        Assert.True(DemoEngineModule.TryFindFirst(craft, cat, out var fromCraft));
        Assert.Equal(spec, fromCraft);

        var thruster = DemoEngineModule.ToThruster(fromCraft);
        Assert.Equal("LiquidFuel", thruster.PropellantName);
        Assert.Equal(250, thruster.SpecificImpulseSeconds, precision: 12);
        Assert.Equal(0.059, thruster.PropellantMassFlowKgPerSec, precision: 12);
    }

    [Fact]
    public void Missing_engine_module_uses_fallback()
    {
        var craft = CraftDocument.Parse("""
            ship = X
            PART
            {
            	part = bare_1
            	pos = 0,0,0
            }
            """);
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = bare
            	mass = 1
            }
            """);

        Assert.False(DemoEngineModule.TryFindFirst(craft, cat, out _));
        var thruster = DemoEngineModule.CreateFallbackThruster();
        Assert.Equal(DemoEngineModule.DefaultResource, thruster.PropellantName);
        Assert.Equal(DemoEngineModule.DefaultIspSeconds, thruster.SpecificImpulseSeconds, precision: 12);
        Assert.Equal(DemoEngineModule.DefaultMassFlowKgPerSec, thruster.PropellantMassFlowKgPerSec, precision: 12);
    }

    [Fact]
    public void Headless_uses_demo_engine_module_and_burns()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 2.0,
            enableHandoff: false);

        Assert.True(session.ThrusterFromModule);
        Assert.NotNull(session.Thruster);
        Assert.Equal(250, session.Thruster!.SpecificImpulseSeconds, precision: 12);

        var prop0 = session.Inventory!.PropellantMass("LiquidFuel");
        session.Step(1.0);
        session.Step(1.0);
        Assert.True(session.Inventory.PropellantMass("LiquidFuel") < prop0);
    }

    [Fact]
    public void Activate_stage_at_ut_drops_stage1_tanks()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            activateStageAt: 2.0,
            stageDryDrop: 0);

        Assert.Equal(1, session.Inventory!.CurrentStage);
        Assert.Equal(2, session.Inventory.Tanks.Count);
        Assert.False(session.StageActivated);

        session.Step(1.0); // UT -> 1
        Assert.False(session.StageActivated);
        Assert.Equal(2, session.Inventory.Tanks.Count);

        session.Step(1.0); // UT -> 2 → activate after step
        Assert.True(session.StageActivated);
        Assert.Equal(0, session.Inventory.CurrentStage);
        Assert.Single(session.Inventory.Tanks);
        Assert.Equal(0, session.Inventory.Tanks[0].Stage);
        Assert.Equal(50, session.Inventory.Tanks[0].Amount, precision: 12);
        // wet: dry 5.5 + 50*0.005 = 5.75
        Assert.Equal(5.75, session.Inventory.TotalMass, precision: 12);
    }

    [Fact]
    public void Activate_stage_fires_once_only()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 0,
            enableHandoff: false,
            activateStageAt: 1.0);

        session.Step(1.0);
        Assert.True(session.StageActivated);
        var tanks = session.Inventory!.Tanks.Count;
        session.Step(1.0);
        session.Step(1.0);
        Assert.Equal(tanks, session.Inventory.Tanks.Count);
        Assert.Equal(0, session.Inventory.CurrentStage);
    }
}
