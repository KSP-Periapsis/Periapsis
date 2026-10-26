// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 656: Alt is the physics-warp modifier and never changes the throttle (AltGr also reads as Ctrl, throttle down).</summary>
public class AltNotThrottle656Tests
{
    [Fact]
    public void A_solid_motors_power_ignores_the_throttle_the_plume_and_the_sound_both_read()
    {
        Assert.True(System.Math.Abs(SoundRules.EnginePower(true, true, 0.0) - 1.0) < 1e-9);
        Assert.True(System.Math.Abs(SoundRules.EnginePower(true, true, 0.5) - 1.0) < 1e-9);
        Assert.True(System.Math.Abs(SoundRules.EnginePower(true, false, 0.5) - 0.5) < 1e-9);
        Assert.True(System.Math.Abs(SoundRules.EnginePower(false, true, 1.0)) < 1e-9);
    }

    [Fact]
    public void Ctrl_with_the_Alt_modifier_down_leaves_the_throttle_and_the_warp_keys_walk_the_physics_rates()
    {
        var held = new FlightInputFrame { ThrottleDownHeld = true, WarpPhysicsModifierHeld = true, ModalWarp = true, DeltaTime = 0.1, PreviousThrottle = 0.6, CurrentWarp = 1.0 };
        Assert.True(System.Math.Abs(FlightInputRules.Evaluate(held).Throttle - 0.6) < 1e-9);

        var up = held with { ThrottleDownHeld = false, ThrottleUpHeld = true };
        Assert.True(System.Math.Abs(FlightInputRules.Evaluate(up).Throttle - 0.6) < 1e-9);

        // Without Alt the same keys still ramp.
        Assert.True(FlightInputRules.Evaluate(held with { WarpPhysicsModifierHeld = false }).Throttle < 0.6);

        // Alt + warp faster: a physics rate, throttle unchanged.
        var warp = FlightInputRules.Evaluate(new FlightInputFrame { WarpFasterPressed = true, WarpPhysicsModifierHeld = true, ModalWarp = true, DeltaTime = 0.1, PreviousThrottle = 0.6, CurrentWarp = 1.0 });
        Assert.True(warp.Warp > 1.0 && warp.Warp <= Periapsis.Sim.Time.TimeWarp.PhysicsMaxRate);
        Assert.True(System.Math.Abs(warp.Throttle - 0.6) < 1e-9);
    }
}
