// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1519: the flight TWR readout counts every burning engine. With the liquid engine shut down (throttle 0) and a
/// throttle-locked solid booster firing it read 0.0, because it scaled the rated thrust by the throttle.
/// </summary>
public class TwrWithSolidBoosters1519Tests
{
    private const string Parts = """
        PART { name = test.pod
          title = Pod
          mass = 0.8 }
        PART
        {
            name = test.liquid
            title = Liquid
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 100
                PROPELLANT { name = LiquidFuel
                    ratio = 1.0 }
                atmosphereCurve { key = 0 300 }
            }
            RESOURCE { name = LiquidFuel
                amount = 100000
                maxAmount = 100000
                flowMode = ALL_VESSEL
                stage = 0 }
        }
        PART
        {
            name = test.srb
            title = Solid
            mass = 0.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
                throttleLocked = True
                allowShutdown = False
                PROPELLANT { name = SolidFuel
                    ratio = 1.0 }
                atmosphereCurve { key = 0 300 }
            }
        }
        PART
        {
            name = test.srbCase
            title = Solid case
            mass = 0.3
            RESOURCE { name = SolidFuel
                amount = 400000
                maxAmount = 400000
                flowMode = ALL_VESSEL
                stage = 0 }
        }
        """;

    private const string Resources = TestCraftHelper.TestResourcesText + """

        RESOURCE_DEFINITION
        {
            name = SolidFuel
            density = 0.0000075
        }
        """;

    private const string CraftText = """
        ship = Twr Solid
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.liquid_2
            link = test.srbCase_4
        }
        PART
        {
            part = test.srbCase_4
            pos = 2,-2,0
            rot = 0,0,0,1
            link = test.pod_1
            link = test.srb_3
        }
        PART
        {
            part = test.liquid_2
            pos = 0,-4,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        PART
        {
            part = test.srb_3
            pos = 2,-4,0
            rot = 0,0,0,1
            link = test.srbCase_4
        }
        """;

    [Fact]
    public void Throttle_zero_with_a_solid_burning_reads_the_solid_thrust_over_weight()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(Resources));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-twr1519-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, "t.craft");
        System.IO.File.WriteAllText(path, CraftText);

        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true, elevationSampler: null, externalCraftPath: path,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());

        // Both engines run at full throttle first; then the liquid engine is shut down and the throttle cut.
        var entry = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        var liquid = entry.AssemblyParts!.First(p => p.PartName.Contains("liquid"));
        var srb = entry.AssemblyParts!.First(p => p.PartName.EndsWith("srb"));
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, srb.PartInstanceId, DemoFreePlaySession.ActionActivatePart));
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        for (var i = 0; i < 5; i++)
            session.Step(0.05);
        Assert.True(session.AppliedThrustNewtons > 250000, "full throttle applied " + session.AppliedThrustNewtons);
        Assert.Null(session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, liquid.PartInstanceId, DemoFreePlaySession.ActionShutdownEngine));
        session.SetControls(session.CurrentControls with { Throttle = 0.0 });
        for (var i = 0; i < 10; i++)
            session.Step(0.05);

        var hud = session.BuildFlightHudSnapshot()!.Value;
        var mass = session.PrimaryInventory!.TotalMassKg;
        Assert.True(session.AppliedThrustNewtons > 150000, "the solid is not burning: applied " + session.AppliedThrustNewtons);
        Assert.True(hud.ThrustToWeightRatio > 0, "TWR reads zero with a solid burning");
        // thrust / (mass * g) at the last step's mass, against the thrust the step applied (200 kN rated).
        var g = hud.ThrustToWeightRatio > 0 ? session.AppliedThrustNewtons / (mass * hud.ThrustToWeightRatio) : 0;
        Assert.InRange(g, 8.0, 10.0);
        Assert.InRange(session.AppliedThrustNewtons, 190000.0, 210000.0);
    }
}
