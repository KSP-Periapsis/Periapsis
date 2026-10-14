// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Shared test helper providing inline craft/parts/resources content and
/// convenience factory methods for creating sessions with real craft data.
/// </summary>
public static class TestCraftHelper
{
    public const string TestBodiesText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
        }
        """;

    public const string TestCraftText = """
        ship = Demo Probe
        version = periapsis-demo
        type = VAB
        description = Synthetic two-part craft for Headless smoke (not stock).

        PART
        {
            part = demo.probeCore_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = demo.fuelTank_2
        }

        PART
        {
            part = demo.fuelTank_2
            pos = 0,2,0
            rot = 0,0,0,1
            link = demo.probeCore_1
        }
        """;

    // Part masses are in stock KSP tonnes; CraftAssembly.Build converts to kg at the boundary.
    // 0.0015 t → 1.5 kg, 0.004 t → 4.0 kg. Dry mass = 5.5 kg.
    public const string TestPartsText = """
        PART
        {
            name = demo.probeCore
            title = Demo Probe Core
            category = Pods
            mass = 0.0015
            MODULE
            {
                name = demo.engine
                resource = LiquidFuel
                isp = 250
                massFlow = 0.059
            }
        }

        PART
        {
            name = demo.fuelTank
            title = Demo Fuel Tank
            category = FuelTank
            mass = 0.004
            RESOURCE
            {
                name = LiquidFuel
                amount = 30
                maxAmount = 30
                flowMode = ALL_VESSEL
                stage = 1
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 50
                maxAmount = 50
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    // Densities are tonnes/unit like the config they mimic, parsed to kg/unit. These toy craft were
    // tuned against 5 / 5 / 4 grams per unit (the old parser passed the number through as kg), so the
    // fixture states those values in tonnes to keep every flight expectation unchanged (plan 053).
    public const string TestResourcesText = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.000005
        }

        RESOURCE_DEFINITION
        {
            name = Oxidizer
            density = 0.000005
        }

        RESOURCE_DEFINITION
        {
            name = MonoPropellant
            density = 0.000004
        }

        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    /// <summary>
    /// Writes craft, parts, and resources content to temp files.
    /// Returns (craftPath, partsPath, resourcesPath).
    /// </summary>
    public static (string CraftPath, string PartsPath, string ResourcesPath) WriteTempCraftFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);

        var craftPath = Path.Combine(dir, "test-craft.craft");
        var partsPath = Path.Combine(dir, "test-parts.cfg");
        var resourcesPath = Path.Combine(dir, "test-resources.cfg");

        File.WriteAllText(craftPath, TestCraftText);
        File.WriteAllText(partsPath, TestPartsText);
        File.WriteAllText(resourcesPath, TestResourcesText);

        return (craftPath, partsPath, resourcesPath);
    }

    /// <summary>
    /// Creates a DemoFreePlaySession with inline craft data (no file I/O).
    /// </summary>
    public static DemoFreePlaySession CreateSession(
        bool spawnOnPad = false,
        int bodyId = 2,
        double altitudeAboveSurface = DemoFreePlaySession.DefaultAltitudeMetres,
        BodyElevationSampler? elevationSampler = null,
        string? bodiesConfigText = null,
        Periapsis.Data.Physics.PhysicsConfig? physicsConfig = null)
    {
        var catalogue = PartCatalogue.FromText(TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestResourcesText));

        // Write craft to temp file so DemoFreePlaySession can load it
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "test-craft.craft");
        File.WriteAllText(craftPath, TestCraftText);

        return DemoFreePlaySession.Create(
            bodyId: bodyId,
            altitudeAboveSurface: altitudeAboveSurface,
            bodiesConfigText: bodiesConfigText ?? TestBodiesText,
            spawnOnPad: spawnOnPad,
            elevationSampler: elevationSampler,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: physicsConfig);
    }

    /// <summary>
    /// Creates a HeadlessSession with temp craft files on disk.
    /// </summary>
    public static Periapsis.Headless.HeadlessSession CreateHeadlessSession(
        bool physicsMode = false,
        double burnSeconds = 0,
        bool enableHandoff = true,
        double altitudeAboveSurface = 200_000,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
        int currentStage = 1,
        bool useThermal = false,
        bool useAtmosphere = false,
        double? hohmannToAlt = null,
        string? bodiesConfigText = null)
    {
        var (craftPath, partsPath, resourcesPath) = WriteTempCraftFiles();

        return Periapsis.Headless.HeadlessSession.Create(
            bodiesConfigText: bodiesConfigText ?? TestBodiesText,
            bodyId: 2,
            altitudeAboveSurface: altitudeAboveSurface,
            craftPath: craftPath,
            partsPath: partsPath,
            resourcesPath: resourcesPath,
            preferDemoCraft: false,
            physicsMode: physicsMode,
            burnSeconds: burnSeconds,
            enableHandoff: enableHandoff,
            flowMode: flowMode,
            currentStage: currentStage,
            useThermal: useThermal,
            useAtmosphere: useAtmosphere,
            hohmannToAlt: hohmannToAlt);
    }
}
