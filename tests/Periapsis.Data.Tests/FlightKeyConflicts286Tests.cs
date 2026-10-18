// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 286, made context-aware by plan 323: two actions of the flight scene (flight, camera and crew contexts; the debug toggles are the part viewer's and may share a letter)
/// must not share a default key when they can apply at once. A craft and a person outside are controlled one at a time, so an action read only for the craft
/// (the brake on B) and one read only for the person (boarding on B) do not conflict.
/// </summary>
public sealed class FlightKeyConflicts286Tests
{
    [Fact]
    public void No_two_simultaneously_active_flight_scene_actions_share_a_default_key()
    {
        var scene = InputActionCatalog.All.Where(a => InputActionCatalog.FlightSceneContexts.Contains(a.Context)).ToList();
        var clashes = new List<string>();
        for (var i = 0; i < scene.Count; i++)
        {
            for (var j = i + 1; j < scene.Count; j++)
            {
                if (string.Equals(scene[i].DefaultKeyName, scene[j].DefaultKeyName, StringComparison.OrdinalIgnoreCase) && InputActionCatalog.AreSimultaneous(scene[i], scene[j]))
                    clashes.Add($"{scene[i].DefaultKeyName}: {scene[i].Id} and {scene[j].Id}");
            }
        }
        Assert.True(clashes.Count == 0, "shared default keys: " + string.Join("; ", clashes));
    }

    [Fact]
    public void The_brake_and_boarding_share_B_because_they_are_never_active_together()
    {
        var brake = InputActionCatalog.Find("flight.brake")!;
        var board = InputActionCatalog.Find("crew.board")!;
        Assert.Equal("B", brake.DefaultKeyName);
        Assert.Equal("B", board.DefaultKeyName);
        Assert.Equal(ControlState.Craft, brake.ActiveWhile);
        Assert.Equal(ControlState.Eva, board.ActiveWhile);
        Assert.False(InputActionCatalog.AreSimultaneous(brake, board));
    }

    [Fact]
    public void A_craft_only_action_and_a_both_state_action_on_one_key_do_conflict()
    {
        // The parachute (person only) and taking control (both states) are active together while a person is controlled.
        var chute = InputActionCatalog.Find("crew.eva_chute")!;
        var take = InputActionCatalog.Find("crew.take_control")!;
        Assert.True(InputActionCatalog.AreSimultaneous(chute, take));
        Assert.NotEqual(chute.DefaultKeyName, take.DefaultKeyName);
        // Boarding onto B (the brake's key) is no conflict; going outside (craft only) onto B is.
        Assert.Null(ControlsRules.FindConflict(null, "crew.board", "B"));
        Assert.Equal("flight.brake", ControlsRules.FindConflict(null, "crew.go_outside", "B")?.Id);
    }

    [Fact]
    public void Plan_340_lights_key_is_U_in_the_craft_and_does_not_clash_with_the_flag_key()
    {
        var lights = InputActionCatalog.Find("flight.lights")!;
        var flag = InputActionCatalog.Find("crew.plant_flag")!;
        Assert.Equal("U", lights.DefaultKeyName);
        Assert.Equal(ControlState.Craft, lights.ActiveWhile);
        Assert.False(InputActionCatalog.AreSimultaneous(lights, flag));
    }
}
