// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1575: the hub's and the station's warp keys read the flight's actions as one press each and walk the flight's ladder.</summary>
public class WarpKeyEdgesTests
{
    private static Func<string, bool> Held(params string[] ids) => id => ids.Contains(id);

    [Fact]
    public void A_faster_press_climbs_the_ladder_once_while_the_key_stays_down()
    {
        var keys = new WarpKeyEdges();
        Assert.Null(keys.Step(Held(), 1.0, false));
        Assert.Equal(FlightInputRules.NextWarp(1.0, true, false, false, false), keys.Step(Held("flight.warp_faster"), 1.0, false));
        Assert.Null(keys.Step(Held("flight.warp_faster"), 10.0, false));
        Assert.Null(keys.Step(Held(), 10.0, false));
        Assert.Equal(20.0, keys.Step(Held("flight.warp_faster_alt"), 10.0, false));
    }

    [Fact]
    public void Slower_and_reset_keys_step_down_and_back_to_one()
    {
        var keys = new WarpKeyEdges();
        Assert.Equal(10.0, keys.Step(Held("flight.warp_slower"), 20.0, false));
        Assert.Null(keys.Step(Held(), 10.0, false));
        Assert.Equal(1.0, keys.Step(Held("flight.warp_reset"), 50.0, false));
    }

    [Fact]
    public void The_physics_modifier_walks_the_physics_rates()
    {
        var keys = new WarpKeyEdges();
        Assert.Equal(2.0, keys.Step(Held("flight.warp_faster"), 1.0, true));
    }

    [Fact]
    public void A_key_pressed_while_the_scene_does_not_own_the_keys_is_not_a_press_when_it_does()
    {
        var keys = new WarpKeyEdges();
        Assert.Null(keys.Step(Held("flight.warp_faster"), 1.0, false, active: false));
        Assert.Null(keys.Step(Held("flight.warp_faster"), 1.0, false));
        Assert.Null(keys.Step(Held(), 1.0, false));
        Assert.NotNull(keys.Step(Held("flight.warp_faster"), 1.0, false));
    }
}
