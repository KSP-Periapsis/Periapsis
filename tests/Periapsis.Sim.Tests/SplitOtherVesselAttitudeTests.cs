// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2149: cutting a part off a vessel that is not the controlled one (a mod's detach on a landed craft while a person on foot is controlled) must
/// leave that vessel, and the piece that leaves, at the vessel's own attitude. The split used to write the controlled vessel's attitude into the vessel
/// it cut, so the craft turned to the person's attitude (89.7 degrees, measured in the harness).
/// </summary>
public class SplitOtherVesselAttitudeTests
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
        }
        PART
        {
            name = test.strut
            title = Test Strut
            category = Structural
            mass = 0.05
        }
        """;

    private const string Craft = """
        ship = Stack 2149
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
            link = test.strut_4
        }
        PART
        {
            part = test.strut_4
            pos = 0,-3,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession CreateSession()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-2149-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "stack.craft");
        File.WriteAllText(craftPath, Craft);
        return DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText,
            spawnOnPad: false, elevationSampler: null, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static double DegreesBetween(Quat a, Quat b)
    {
        var d = System.Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W);
        return 2.0 * System.Math.Acos(System.Math.Min(1.0, d)) * 180.0 / System.Math.PI;
    }

    [Fact]
    public void A_split_of_another_vessel_keeps_that_vessels_attitude_and_gives_the_piece_the_same()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, "test.decoupler_2", DemoFreePlaySession.ActionDecoupleHere));
        Assert.Equal(2, s.VesselCount);
        // Vessel 1 (tank + strut) lies on its side; the controlled vessel (index 0) stands at its own, different attitude.
        var onItsSide = Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);
        s.World.SetAttitude(1, onItsSide);
        Assert.True(DegreesBetween(s.EffectiveAttitude, onItsSide) > 30.0, "the fixture needs the controlled vessel at another attitude than the one cut");

        // The actions menu answers only for the controlled vessel; a mod's decoupling (a KIS detach) reaches the same split by the internal call.
        var split = typeof(DemoFreePlaySession).GetMethod("SplitAtParts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.Null(split.Invoke(s, new object?[] { 1, new[] { "test.strut_4" }, false, null }));

        Assert.Equal(3, s.VesselCount);
        Assert.True(DegreesBetween(s.World.Vessels[1].Attitude ?? Quat.Identity, onItsSide) < 1.0, "the cut vessel kept its own attitude");
        Assert.True(DegreesBetween(s.World.Vessels[2].Attitude ?? Quat.Identity, onItsSide) < 1.0, "the piece that left has the cut vessel's attitude");
    }

    [Fact]
    public void NegativeControl_a_split_of_the_controlled_vessel_still_uses_its_live_attitude()
    {
        var s = CreateSession();
        var live = s.EffectiveAttitude;
        Assert.Null(s.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, "test.decoupler_2", DemoFreePlaySession.ActionDecoupleHere));
        Assert.True(DegreesBetween(s.World.Vessels[0].Attitude ?? Quat.Identity, live) < 1.0);
    }
}
