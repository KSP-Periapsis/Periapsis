// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1390: a part switcher whose module says <c>switchInFlight = True</c> changes its subtype on a launched vessel (the part window's action): the part's mass, its tanks, the inventory's dry mass and the
/// physics state's mass follow. A module without it refuses. Hand-written fixture (a tank with a fuel and a structural subtype); the numbers are worked out from the config values.
/// </summary>
public class B9InFlightSwitchTests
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

    private const string PartsText = """

        B9_TANK_TYPE
        {
            name = Fixture1390Fuel
            tankMass = 0.0001
            RESOURCE
            {
                name = LiquidFuel
                unitsPerVolume = 1
            }
        }
        PART
        {
            name = b9.flight.tank
            title = Flight Tank
            category = Pods
            mass = 0.5
            CrewCapacity = 1
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Tank
                switchInFlight = True
                baseVolume = 400
                SUBTYPE
                {
                    name = Fuel
                    tankType = Fixture1390Fuel
                }
                SUBTYPE
                {
                    name = Empty
                }
            }
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Look
                switchInFlight = False
                SUBTYPE
                {
                    name = Plain
                    transform = Plain
                }
                SUBTYPE
                {
                    name = Fancy
                    transform = Fancy
                }
            }
        }
        """;

    private const string CraftText = """
        ship = Flight Tank
        version = periapsis-test
        type = VAB
        description = Fixture for plan 1390.

        PART
        {
            part = b9.flight.tank_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession Fly()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-b9flight-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "tank.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        session.Step(0.02);
        return session;
    }

    private static double Units(DemoFreePlaySession s, string resource) => s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == resource).Sum(t => t.MaxAmount);

    [Fact]
    public void A_switch_in_flight_changes_the_part_s_mass_its_tanks_and_the_vessel_s_mass()
    {
        var s = Fly();
        var partId = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts![0].PartInstanceId;
        Assert.Equal(400.0, Units(s, "LiquidFuel"), 6);
        Assert.Equal(540.0, s.PrimaryInventory!.DryMassKg, 6); // 0.5 t plus 400 x 0.0001 t
        var fuelKg = s.PrimaryInventory.TotalMassKg - s.PrimaryInventory.DryMassKg;
        Assert.True(fuelKg > 0);

        Assert.Null(s.SwitchB9Subtype(partId, "Tank", "Empty"));
        Assert.Equal(0.0, Units(s, "LiquidFuel"), 6);
        Assert.Equal(500.0, s.PrimaryInventory!.DryMassKg, 6);
        Assert.Equal(500.0, s.PrimaryInventory.TotalMassKg, 6);
        var part = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts![0];
        Assert.Equal(500.0, part.MassKg!.Value, 3);
        Assert.Contains("Empty", B9PartSwitch.SavedChoices(part.KeptModules!).Values);

        Assert.Null(s.SwitchB9Subtype(partId, "Tank", "Fuel"));
        Assert.Equal(400.0, Units(s, "LiquidFuel"), 6);
        Assert.Equal(540.0, s.PrimaryInventory!.DryMassKg, 6);
        Assert.Equal(540.0 + fuelKg, s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts![0].MassKg!.Value, 3);
    }

    [Fact]
    public void A_module_without_switch_in_flight_refuses_and_the_part_window_lists_only_the_other_one()
    {
        var s = Fly();
        var partId = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts![0].PartInstanceId;
        Assert.Contains("cannot change in flight", s.SwitchB9Subtype(partId, "Look", "Fancy"));
        Assert.Contains("no subtype", s.SwitchB9Subtype(partId, "Tank", "Nowhere"));
        var actions = s.GetAvailableActions(DemoFreePlaySession.PrimaryVesselIndex, partId).Where(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionB9Prefix, System.StringComparison.Ordinal)).ToList();
        Assert.Equal(2, actions.Count); // Fuel and Empty of the Tank module
        Assert.Contains(actions, a => a.ActionId == PartWindowModel.B9Action("Tank", "Empty").Replace(PartWindowModel.EditorActionB9Prefix, DemoFreePlaySession.ActionB9Prefix) && a.Enabled);
        Assert.Contains(actions, a => a.Label.EndsWith("(set)") && !a.Enabled);
        Assert.Null(s.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, partId, PartWindowModel.B9Action("Tank", "Empty").Replace(PartWindowModel.EditorActionB9Prefix, DemoFreePlaySession.ActionB9Prefix)));
        Assert.Equal(0.0, Units(s, "LiquidFuel"), 6);
    }
}
