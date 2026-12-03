// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2139: a mod's Update reads the mouse buttons' edges (<c>Input.GetMouseButtonDown</c> and <c>GetMouseButtonUp</c>). A press that begins over one of the head's
/// own windows is the engine's press all the same, so KIS's Update sees its release and clears its pick-up. The head's world mask leaves such a press out, so the
/// provider reads the physical buttons (<see cref="ExternalKeyState.PressedMouseButtons"/>); the negative control is the world mask alone.
/// </summary>
[Collection("NativeWorld")]
public sealed class MouseEdgesOverWindowTests
{
    [Fact]
    public void A_press_and_release_over_a_window_reach_the_mods_update_as_edges()
    {
        try
        {
            // The world mask is 0 for a press over a window; the physical buttons carry it.
            var down = new ExternalKeyState(System.Array.Empty<string>(), 855, 420, 0) { PressedMouseButtons = 1 };
            NativeModuleProvider.ApplyButtonEdges(0, NativeModuleProvider.PressedButtonsOf(down), 855, 420);
            Assert.True(UnityEngine.Input.GetMouseButtonDown(0));
            UnityEngine.Input.PeriapsisEndFrame();
            var up = new ExternalKeyState(System.Array.Empty<string>(), 855, 420, 0) { PressedMouseButtons = 0 };
            NativeModuleProvider.ApplyButtonEdges(NativeModuleProvider.PressedButtonsOf(down), NativeModuleProvider.PressedButtonsOf(up), 855, 420);
            Assert.True(UnityEngine.Input.GetMouseButtonUp(0));
            Assert.False(UnityEngine.Input.GetMouseButton(0));
        }
        finally
        {
            NativeModuleProvider.ApplyButtonEdges(1, 0, 0, 0);
            UnityEngine.Input.PeriapsisEndFrame();
        }
    }

    [Fact]
    public void Negative_control_the_world_mask_alone_hides_a_press_that_began_over_a_window()
    {
        try
        {
            // Without the physical buttons the state carries only the world's mask, which is 0 for a press over a window: no edge, no release seen.
            var worldOnly = new ExternalKeyState(System.Array.Empty<string>(), 855, 420, 0);
            NativeModuleProvider.ApplyButtonEdges(0, NativeModuleProvider.PressedButtonsOf(worldOnly), 855, 420);
            Assert.False(UnityEngine.Input.GetMouseButtonDown(0));
            NativeModuleProvider.ApplyButtonEdges(0, NativeModuleProvider.PressedButtonsOf(worldOnly), 855, 420);
            Assert.False(UnityEngine.Input.GetMouseButtonUp(0));
        }
        finally
        {
            UnityEngine.Input.PeriapsisEndFrame();
        }
    }
}
