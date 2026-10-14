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
/// Plan 163: the gimbal mounts' total thrust and the set of engines that carry a gimbal share come from the live
/// thruster groups, so a burned-out (dry) gimbaled engine still on the craft adds no control torque.
/// </summary>
public class GimbalLiveThrust163Tests
{
    private const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }
        PART
        {
            name = test.engine
            title = Test Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                atmosphereCurve
                {
                    key = 0 300
                }
            }
            MODULE
            {
                name = ModuleGimbal
                gimbalTransformName = gimbal
                gimbalRange = 5
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 4000
                maxAmount = 4000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        PART
        {
            name = test.dryMotor
            title = Test Dry
            category = Engine
            mass = 0.001
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
                PROPELLANT
                {
                    name = SolidFuel
                    ratio = 1.0
                }
                atmosphereCurve
                {
                    key = 0 300
                }
            }
            MODULE
            {
                name = ModuleGimbal
                gimbalTransformName = gimbal
                gimbalRange = 5
            }
            RESOURCE
            {
                name = SolidFuel
                amount = 0
                maxAmount = 10
                flowMode = NO_FLOW
                stage = 0
            }
        }
        """;

    private const string Resources = TestCraftHelper.TestResourcesText + """

        RESOURCE_DEFINITION
        {
            name = SolidFuel
            density = 0.0000075
        }
        """;

    private static string Craft(bool withDryMotor) => """
        ship = Gimbal Live
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.engine_2
        """ + (withDryMotor ? "\n    link = test.dryMotor_3" : "") + """

        }
        PART
        {
            part = test.engine_2
            pos = 0,-4,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        """ + (withDryMotor ? """

        PART
        {
            part = test.dryMotor_3
            pos = 0,-4,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        """ : "");

    private static double PitchDeflection(bool withDryMotor)
    {
        var catalogue = PartCatalogue.FromText(Parts); 
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(Resources));
        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "periapsis-gimbal163-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, "g.craft");
        System.IO.File.WriteAllText(path, Craft(withDryMotor)); 

        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true, elevationSampler: null, externalCraftPath: path,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        session.SetControls(session.CurrentControls with { Throttle = 1.0, PitchRate = 0.1 });
        
        for (var i = 0; i < 2; i++)
            session.Step(0.05);
        
        Assert.True(session.AttitudeDynamicsActive);
        return System.Math.Abs(session.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].GimbalPitchRadians);
    }

    [Fact]
    public void A_dry_gimbaled_engine_adds_no_control_torque()
    {
        var alone = PitchDeflection(withDryMotor: false);
        var withDry = PitchDeflection(withDryMotor: true);

        Assert.True(alone > 1e-6, "the live engine alone produced no deflection");
        // Old code: the dry motor's nameplate thrust and gimbal share doubled the capacity, halving the deflection.
        Assert.True(
            System.Math.Abs(withDry - alone) < 0.05 * alone,
            $"deflection with a dry gimbaled motor ({withDry:E4}) differs from the live engine alone ({alone:E4})");
    }
}
