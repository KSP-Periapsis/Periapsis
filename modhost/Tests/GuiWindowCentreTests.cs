// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.ModHost.Native.Gui;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2022: a mod window first shown at the top left (its rectangle at 0,0, or a zero rectangle sized by its layout) is centred on the drawing area
/// at its first show, with the size it has then. After that the window keeps the position the mod gives it (the rectangle it is answered with, or its
/// own) and the player's moves. Each test uses its own owner, as the recorder's state is per window.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiWindowCentreTests : IDisposable
{
    private static readonly (double Width, double Height) Screen = (1000, 600);

    public GuiWindowCentreTests()
    {
        GuiRecorder.ScreenSizeProvider = () => Screen;
        GuiRecorder.ForgetWindowMemory(); // plan 2078: the windows of an earlier test are not obstacles here
    }

    public void Dispose()
    {
        GuiRecorder.ScreenSizeProvider = null;
        GuiRecorder.ForgetWindowMemory();
    }

    /// <summary>One pass of a window the mod draws (<c>GUI.Window</c>, or <c>GUILayout.Window</c> with a zero rectangle), returning its answer.</summary>
    private static Rect DrawWindow(string owner, EventType type, int id, Rect rect, bool layout = false)
    {
        var answer = default(Rect);
        GuiRecorder.BeginPass(type);
        GuiRecorder.BeginBehaviour(owner);
        if (layout)
            answer = GUILayout.Window(id, rect, _ => GUILayout.Label("Laid out by its content, not by a rectangle"), "Layout");
        else
            answer = GUI.Window(id, rect, _ => GUI.Label(new Rect(8, 24, 200, 20), "Text"), "Window");
        GuiRecorder.EndPass();
        return answer;
    }

    [Fact]
    public void A_window_at_the_top_left_is_centred_on_its_first_show()
    {
        var answer = DrawWindow("Test.Centre.First", EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        Assert.Equal(350, answer.x, 0.01);
        Assert.Equal(200, answer.y, 0.01);
        Assert.Equal(300, answer.width, 0.01);
        Assert.Equal(200, answer.height, 0.01);
    }

    [Fact]
    public void A_zero_rectangle_window_is_centred_on_the_size_its_layout_gives()
    {
        var answer = DrawWindow("Test.Centre.Zero", EventType.Repaint, 1, new Rect(0, 0, 0, 0), layout: true);

        Assert.True(answer.width > 0 && answer.height > 0, $"laid out to {answer.width}x{answer.height}");
        Assert.Equal((Screen.Width - answer.width) / 2, answer.x, 0.01);
        Assert.Equal((Screen.Height - answer.height) / 2, answer.y, 0.01);
    }

    [Fact]
    public void A_window_placed_away_from_the_top_left_is_not_moved()
    {
        var answer = DrawWindow("Test.Centre.Placed", EventType.Repaint, 1, new Rect(200, 120, 300, 200));

        Assert.Equal(200, answer.x, 0.01);
        Assert.Equal(120, answer.y, 0.01);
    }

    [Fact]
    public void Without_a_screen_size_a_top_left_window_stays_where_the_mod_put_it()
    {
        GuiRecorder.ScreenSizeProvider = null;

        var answer = DrawWindow("Test.Centre.NoScreen", EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        Assert.Equal(0, answer.x, 0.01);
        Assert.Equal(0, answer.y, 0.01);
    }

    [Fact]
    public void A_mod_that_passes_its_answer_back_keeps_the_centred_window()
    {
        const string owner = "Test.Centre.Kept";
        var first = DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        var second = DrawWindow(owner, EventType.Repaint, 1, first);

        Assert.Equal(first.x, second.x, 0.01);
        Assert.Equal(first.y, second.y, 0.01);
    }

    [Fact]
    public void A_mod_that_ignores_its_answer_is_answered_with_the_centred_window_again()
    {
        const string owner = "Test.Centre.Ignored";
        var first = DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        var second = DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        Assert.Equal(first.x, second.x, 0.01);
        Assert.Equal(first.y, second.y, 0.01);
    }

    [Fact]
    public void A_player_move_after_the_centring_moves_the_window_from_there()
    {
        const string owner = "Test.Centre.Moved";
        var first = DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 300, 200));

        GuiRecorder.Move(owner, 1, 30, 20);
        var moved = DrawWindow(owner, EventType.MouseDrag, 1, first);
        var next = DrawWindow(owner, EventType.Repaint, 1, moved);

        Assert.Equal(first.x + 30, moved.x, 0.01);
        Assert.Equal(first.y + 20, moved.y, 0.01);
        Assert.Equal(moved.x, next.x, 0.01);
        Assert.Equal(moved.y, next.y, 0.01);
    }

    [Fact]
    public void A_window_closed_and_shown_again_at_the_top_left_is_centred_again_at_its_new_size()
    {
        const string owner = "Test.Centre.Again";
        DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 300, 200));
        GuiRecorder.BeginPass(EventType.Repaint); // a pass that does not show the window
        GuiRecorder.BeginBehaviour(owner);
        GuiRecorder.EndPass();

        var again = DrawWindow(owner, EventType.Repaint, 1, new Rect(0, 0, 240, 160));

        Assert.Equal((Screen.Width - 240) / 2, again.x, 0.01);
        Assert.Equal((Screen.Height - 160) / 2, again.y, 0.01);
    }
}
