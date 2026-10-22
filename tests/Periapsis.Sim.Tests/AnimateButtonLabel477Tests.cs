// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 477: the part window's button for a <c>ModuleAnimateGeneric</c> says what a press does (the start event name while closed, the end event name while open), never the action-group
/// name ("Toggle Cover"), which only the action-group editor shows. Hand-written modules: a named one, one closed at position 1, and one that names nothing.
/// </summary>
public class AnimateButtonLabel477Tests
{
    private static PartDefinition Part(string closedPosition, params (string Key, string Value)[] names)
    {
        var elements = new System.Collections.Generic.List<ConfigElement> { new ConfigPair("name", "ModuleAnimateGeneric") };
        if (closedPosition.Length > 0)
            elements.Add(new ConfigPair("closedPosition", closedPosition));
        foreach (var (key, value) in names)
            elements.Add(new ConfigPair(key, value));
        return new PartDefinition("test.part", 1.0, "test.part", "Parts", null,
            new ConfigNode("PART", new ConfigElement[] { new ConfigPair("name", "test.part"), new ConfigNode("MODULE", elements.ToArray()) }));
    }

    [Fact]
    public void A_closed_part_offers_its_start_event_and_an_open_one_its_end_event()
    {
        var goo = Part("", ("startEventGUIName", "Deploy"), ("endEventGUIName", "Close"), ("actionGUIName", "Toggle Cover"));
        Assert.Equal("Deploy", AnimateGenericDeploy.ButtonLabel(goo, atFullTime: false));
        Assert.Equal("Close", AnimateGenericDeploy.ButtonLabel(goo, atFullTime: true));
    }

    [Fact]
    public void A_part_closed_at_position_one_swaps_the_two()
    {
        var bay = Part("1", ("startEventGUIName", "Open Bay"), ("endEventGUIName", "Close Bay"));
        Assert.Equal("Open Bay", AnimateGenericDeploy.ButtonLabel(bay, atFullTime: true));
        Assert.Equal("Close Bay", AnimateGenericDeploy.ButtonLabel(bay, atFullTime: false));
    }

    [Fact]
    public void A_module_that_names_nothing_gets_the_neutral_words()
    {
        var plain = Part("");
        Assert.Equal("Open", AnimateGenericDeploy.ButtonLabel(plain, atFullTime: false));
        Assert.Equal("Close", AnimateGenericDeploy.ButtonLabel(plain, atFullTime: true));
    }

    [Fact]
    public void The_action_group_editor_keeps_the_action_name_and_falls_back_to_Toggle()
    {
        var goo = Part("", ("startEventGUIName", "Deploy"), ("actionGUIName", "Toggle Cover"));
        Assert.Equal("Toggle Cover", AnimateGenericDeploy.ActionLabel(goo, "Toggle"));
        Assert.Equal("Toggle", AnimateGenericDeploy.ActionLabel(Part(""), "Toggle"));
        Assert.Equal("Toggle Cover", ActionCatalogue.For(goo).Single(a => a.Kind == PartActionKind.AnimationToggle).Label);
    }
}
