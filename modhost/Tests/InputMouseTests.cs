// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1967: the stand-in Input reports a harness press as the engine's mouse button. A down is a down edge and held until its up; an up is an up edge.
/// Both last for one engine frame (until <see cref="Input.PeriapsisEndFrame"/>), so the Update that follows a release sees it (KIS releases an item in the
/// world on that Update).
/// </summary>
[Collection("NativeWorld")]
public sealed class InputMouseTests
{
    [Fact]
    public void A_press_is_a_down_edge_held_until_its_release_and_a_release_is_an_up_edge_for_one_frame()
    {
        Input.PeriapsisEndFrame();
        Input.PeriapsisMouse(0, true, 120f, 300f);
        Assert.True(Input.GetMouseButtonDown(0));
        Assert.True(Input.GetMouseButton(0));
        Assert.False(Input.GetMouseButtonUp(0));
        Assert.Equal(120f, Input.mousePosition.x, 3);
        Assert.Equal(300f, Input.mousePosition.y, 3);

        Input.PeriapsisEndFrame();
        Assert.False(Input.GetMouseButtonDown(0));
        Assert.True(Input.GetMouseButton(0));

        Input.PeriapsisMouse(0, false, 125f, 298f);
        Assert.True(Input.GetMouseButtonUp(0));
        Assert.False(Input.GetMouseButton(0));
        Assert.False(Input.GetMouseButtonDown(0));
        Assert.Equal(125f, Input.mousePosition.x, 3);

        Input.PeriapsisEndFrame();
        Assert.False(Input.GetMouseButtonUp(0));
        Assert.False(Input.GetMouseButton(0));
    }

    [Fact]
    public void Buttons_are_independent_and_a_button_outside_the_three_is_ignored()
    {
        Input.PeriapsisEndFrame();
        Input.PeriapsisMouse(1, true, 0f, 0f);
        Assert.True(Input.GetMouseButton(1));
        Assert.False(Input.GetMouseButton(0));
        Input.PeriapsisMouse(7, true, 0f, 0f);
        Assert.False(Input.GetMouseButtonDown(7));
        Assert.False(Input.GetMouseButton(7));
        Input.PeriapsisMouse(1, false, 0f, 0f);
        Assert.True(Input.GetMouseButtonUp(1));
        Input.PeriapsisEndFrame();
        Assert.False(Input.GetMouseButtonUp(1));
    }

    /// <summary>
    /// KIS's grab hint (KSPDev's HintOverlay) draws a GUI.Label at <c>Mouse.screenPos</c>, a top-left y, so moving the pointer up on screen must lower that y.
    /// It was given the engine's bottom-left y, and the hint text moved down as the pointer moved up. <c>Input.mousePosition</c> stays bottom-left.
    /// </summary>
    [Fact]
    public void Mouse_screen_pos_is_top_left_so_a_hint_follows_the_pointer_up_while_mouse_position_stays_bottom_left()
    {
        var savedPointer = Input.PeriapsisPointer;
        var savedScreenPos = Mouse.screenPos;
        try
        {
            NativeModuleProvider.PublishPointer(400.0, 500.0);
            var low = Mouse.screenPos;
            var lowEngine = Input.mousePosition;
            NativeModuleProvider.PublishPointer(400.0, 200.0); // the pointer moved up on screen
            var high = Mouse.screenPos;
            var highEngine = Input.mousePosition;

            Assert.Equal(500f, low.y, 3);
            Assert.Equal(200f, high.y, 3);
            Assert.True(high.y < low.y, "a hint placed at Mouse.screenPos must move up the screen with the pointer");
            Assert.Equal(400f, high.x, 3);
            Assert.True(highEngine.y > lowEngine.y, "Input.mousePosition grows upward");
            Assert.Equal(Screen.height - 500f, lowEngine.y, 3);
        }
        finally
        {
            Input.PeriapsisPointer = savedPointer;
            Mouse.screenPos = savedScreenPos;
        }
    }
}
