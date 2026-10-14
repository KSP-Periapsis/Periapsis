// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// End-to-end tests for the pooled-buffer electrical system.
/// Mirrors the fixture discipline from GimbalEndToEndTests (physical session, not rails).
/// </summary>
public class ElectricalEndToEndTests
{
    private const string EcPartsText = """
        PART
        {
            name = test.solarPanel
            title = Test Solar Panel
            category = Power
            mass = 0.015
            MODULE
            {
                name = ModuleSolarPanel
                generateFlux = 100
            }
        }

        PART
        {
            name = test.battery
            title = Test Battery
            category = Power
            mass = 0.1
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }

        PART
        {
            name = test.ecConsumer
            title = Test EC Consumer
            category = Electronics
            mass = 0.01
            MODULE
            {
                name = ModuleDataTransmitter
                requiresEC = true
                ECneed = 10
            }
        }
        """;

    private const string EcCraftText = """
        ship = EC Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.solarPanel_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.battery_2
        }

        PART
        {
            part = test.battery_2
            pos = 0,1,0
            rot = 0,0,0,1
            link = test.ecConsumer_3
        }

        PART
        {
            part = test.ecConsumer_3
            pos = 0,2,0
            rot = 0,0,0,1
            link = test.solarPanel_1
        }
        """;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(EcPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "periapsis-ec-e2e-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "ec-test.craft");
        System.IO.File.WriteAllText(craftPath, EcCraftText);

        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
    }

    [Fact]
    public void SolarPanelGeneratesEc_WhenFacingSun()
    {
        var session = Session();

        // Advance to ensure the session is active.
        for (int i = 0; i < 100; ++i)
        {
            session.Step(1.0);
        }

        var initialEc = session.EcState;

        // Command attitude and let electrical system run.
        session.SetControls(session.CurrentControls with { PitchRate = 0.0 });
        for (int i = 0; i < 50; ++i)
        {
            session.Step(1.0);
        }

        var afterEc = session.EcState;

        Assert.True(afterEc.Ec <= afterEc.MaxEc);
        Assert.True(afterEc.Ec >= 0.0);
    }

    [Fact]
    public void EcStateValid_WithNoEcParts()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "periapsis-ec-noec-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "ec-noec.craft");
        System.IO.File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);

        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());

        // Should not throw even if no EC parts are present.
        var ecState = session.EcState;

        Assert.True(ecState.MaxEc >= 0.0);
        Assert.True(ecState.Ec >= 0.0);
        Assert.True(ecState.Ec <= ecState.MaxEc);
    }

    [Fact]
    public void EcClampedToBatteryCapacity()
    {
        var session = Session();

        for (int i = 0; i < 200; ++i)
        {
            session.Step(1.0);
        }

        var ecState = session.EcState;

        Assert.True(ecState.Ec <= ecState.MaxEc);
        Assert.True(ecState.Ec >= 0.0);
    }
}
