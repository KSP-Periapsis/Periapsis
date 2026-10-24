// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 626: a craft with no command part (pod, probe core) and nobody aboard is debris. Staging gives it the Debris type and
/// name, the vessel switcher refuses it, and resume never makes it the active vessel, whatever the save lists first.
/// </summary>
public class ResumeNeverDebris626Tests
{
    private const string BodyText = """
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

    private const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
            MODULE
            {
                name = ModuleCommand
            }
        }
        PART
        {
            name = test.decoupler
            title = Test Decoupler
            category = Coupling
            mass = 0.05
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 10
            }
        }
        PART
        {
            name = test.tank
            title = Test Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 100
                maxAmount = 100
            }
        }
        PART
        {
            name = test.engine
            title = Test Engine
            category = Engine
            mass = 0.1
            MODULE
            {
                name = demo.engine
                resource = LiquidFuel
                isp = 250
                massFlow = 0.059
            }
        }
        """;

    private const string Craft = """
        ship = Stack 626
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.decoupler_2
        }
        PART
        {
            part = test.decoupler_2
            pos = 0,-1,0
            rot = 0,0,0,1
            link = test.tank_3
        }
        PART
        {
            part = test.tank_3
            pos = 0,-2,0
            rot = 0,0,0,1
            link = test.engine_4
        }
        PART
        {
            part = test.engine_4
            pos = 0,-3,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession CreateSession()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-626-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "stack.craft");
        File.WriteAllText(craftPath, Craft);
        return DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText,
            spawnOnPad: false, elevationSampler: null, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static DemoFreePlaySession Staged()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, "test.decoupler_2", DemoFreePlaySession.ActionDecoupleHere));
        Assert.Equal(2, s.VesselCount);
        return s;
    }

    [Fact]
    public void A_piece_without_a_pod_is_typed_debris_and_cannot_be_switched_to()
    {
        var s = Staged();

        var piece = s.World.Vessels[1];
        Assert.Equal(VesselTypes.Debris, piece.TypeName);
        Assert.True(DemoFreePlaySession.IsDebrisName(piece.Vessel.Name));
        Assert.True(s.IsUncontrollableVessel(1));
        Assert.NotNull(s.SwitchRefusal(1));
        Assert.NotNull(s.SwitchControlTo(1));
        var row = s.VesselList().Single(r => r.Index == 1);
        Assert.False(row.CanSwitch);
        Assert.Equal(VesselTypes.Debris, row.TypeName);
        Assert.False(s.IsUncontrollableVessel(DemoFreePlaySession.PrimaryVesselIndex));
    }

    [Fact]
    public void Resume_after_staging_keeps_the_craft_with_the_pod()
    {
        var s = Staged();
        var text = s.World.ToFlightSaveText();
        var fresh = CreateSession();

        var result = FlightResume.Apply(fresh, text);

        Assert.False(result.HoldsNoVessel);
        Assert.False(fresh.IsUncontrollableVessel(DemoFreePlaySession.PrimaryVesselIndex));
        Assert.DoesNotContain("-debris", fresh.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name);
    }

    [Fact]
    public void Resume_of_a_save_whose_first_vessel_is_debris_picks_the_craft_with_the_pod()
    {
        var s = Staged();
        s.World.MoveToFront(1, out _); // the save now lists the debris first, as an active-vessel index pointing at it would
        var text = s.World.ToFlightSaveText();
        var fresh = CreateSession();

        var result = FlightResume.Apply(fresh, text);

        Assert.False(result.HoldsNoVessel);
        var primary = fresh.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        Assert.False(DemoFreePlaySession.IsDebrisName(primary.Vessel.Name));
        Assert.Contains(primary.AssemblyParts!, p => p.PartInstanceId == "test.pod_1");
    }

    [Fact]
    public void Resume_of_a_save_with_only_debris_goes_to_the_space_centre()
    {
        var s = Staged();
        s.World.RemoveVessel(0); // the craft that was flown is gone (recovered): only the debris is left
        var text = s.World.ToFlightSaveText();
        var fresh = CreateSession();

        var result = FlightResume.Apply(fresh, text);

        Assert.True(result.HoldsNoVessel);
    }
}
