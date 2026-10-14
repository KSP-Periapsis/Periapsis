// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 074 follow-up: gear and legs launch in the state the craft saved.</summary>
public class CraftDeployStatesTests
{
    private const string Craft = """
        ship = Gear Test
        version = periapsis-test
        type = SPH
        PART
        {
            part = test.gearUp_1
            MODULE
            {
                name = ModuleWheelDeployment
                stateString = Retracted
                position = 0
            }
        }
        PART
        {
            part = test.gearDown_2
            MODULE
            {
                name = ModuleWheelDeployment
                stateString = Deployed
                position = 1
            }
        }
        PART
        {
            part = test.gearBlank_3
            MODULE
            {
                name = ModuleWheelDeployment
                stateString =
                position = 1
            }
        }
        PART
        {
            part = test.tank_4
            MODULE
            {
                name = ModuleFuelTank
            }
        }
        """;

    private const string WheelParts = """
        PART
        {
            name = test.leg
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = LEG
                radius = 0.1
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        PART
        {
            name = test.gear
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = FREE
                radius = 0.2
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        """;

    [Theory]
    [InlineData("test.leg", "Retracted", "0")]
    [InlineData("test.gear", "Deployed", "1")]
    public void Editor_writer_saves_leg_retracted_and_gear_deployed(string partName, string state, string position)
    {
        var catalogue = Periapsis.Data.Parts.PartCatalogue.FromText(WheelParts);
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(partName, massTonnes: 0.05);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "GearShip");
        var module = Assert.Single(doc.Parts[0].ChildNodes);
        Assert.Equal("ModuleWheelDeployment", module.GetValues("name")[0]);
        Assert.Equal(state, module.GetValues("stateString")[0]);
        Assert.Equal(position, module.GetValues("position")[0]);

        // And it reads back as the same launch state after a text round trip.
        var text = Periapsis.Data.Config.ConfigWriter.WriteToString(doc.ToConfigFile());
        var back = CraftDeployStates.Read(CraftDocument.Parse(text));
        Assert.Equal(state == "Deployed", Assert.Single(back.Values).IsExtended);
    }

    [Fact]
    public void ForLaunch_fills_unsaved_legs_retracted_and_gear_extended()
    {
        var catalogue = Periapsis.Data.Parts.PartCatalogue.FromText(WheelParts);
        var craft = CraftDocument.Parse("""
            ship = Unsaved
            PART
            {
                part = test.leg_1
                pos = 0,0,0
                rot = 0,0,0,1
                link = test.gear_2
            }
            PART
            {
                part = test.gear_2
                pos = 1,0,0
                rot = 0,0,0,1
            }
            """);
        var assembly = CraftAssembly.Build(craft, catalogue);
        var states = CraftDeployStates.ForLaunch(craft, assembly.Parts, catalogue.ByName);
        Assert.Equal(DeployPhase.Retracted, states["test.leg_1"].Phase);
        Assert.Equal(DeployPhase.Extended, states["test.gear_2"].Phase);
    }

    [Fact]
    public void Reads_saved_wheel_deployment_per_part()
    {
        var states = CraftDeployStates.Read(CraftDocument.Parse(Craft));
        Assert.Equal(3, states.Count);
        Assert.Equal(DeployPhase.Retracted, states["test.gearUp_1"].Phase);
        Assert.Equal(DeployPhase.Extended, states["test.gearDown_2"].Phase);
        Assert.Equal(DeployPhase.Extended, states["test.gearBlank_3"].Phase); // empty stateString → position
        Assert.False(states.ContainsKey("test.tank_4"));
    }
}
