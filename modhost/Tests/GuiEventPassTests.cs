// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1987: the engine's OnGUI passes. A frame is a Layout pass and then a Repaint pass (only the repaint pass's windows are shown); an input is its
/// own pass with <c>Event.current</c> of the input's type, and a control takes its queued answer in that input pass only.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiEventPassTests
{
    private const string Owner = "Test.EventPasses";

    private static bool DrawButton()
    {
        GuiRecorder.BeginBehaviour(Owner);
        return GUI.Button(new Rect(0, 0, 80, 20), "Go");
    }

    private static string? ButtonKey()
    {
        foreach (var w in GuiRecorder.LastFrame)
            foreach (var e in w.Elements)
                if (e.Kind == GuiElementKind.Button)
                    return e.Key;
        return null;
    }

    [Fact]
    public void A_layout_pass_is_not_shown_and_the_repaint_pass_is()
    {
        GuiRecorder.BeginPass(EventType.Repaint);
        DrawButton();
        GuiRecorder.EndPass();
        Assert.NotNull(ButtonKey());

        GuiRecorder.BeginPass(EventType.Layout);
        GuiRecorder.BeginBehaviour(Owner);
        GUI.Label(new Rect(0, 0, 10, 10), "layout only");
        GuiRecorder.EndPass();

        foreach (var w in GuiRecorder.LastFrame)
            foreach (var e in w.Elements)
                Assert.NotEqual("layout only", e.Text);
        Assert.NotNull(ButtonKey());
    }

    [Fact]
    public void Each_pass_shows_its_event_type_to_every_window()
    {
        var seen = new System.Collections.Generic.List<(string Window, EventType Type)>();
        void Draw(string name) => GUI.Window(1, new Rect(0, 0, 50, 50), _ => seen.Add((name, Event.current.type)), name);

        GuiRecorder.BeginPass(EventType.Layout);
        GuiRecorder.BeginBehaviour(Owner);
        Draw("a");
        GuiRecorder.EndPass();

        GuiRecorder.BeginPass(EventType.Repaint);
        GuiRecorder.BeginBehaviour(Owner);
        Draw("a");
        GuiRecorder.EndPass();

        GuiRecorder.BeginPass(EventType.MouseUp);
        GuiRecorder.BeginBehaviour(Owner);
        Draw("a");
        Draw("b");
        GuiRecorder.EndPass();

        Assert.Equal(new[] { ("a", EventType.Layout), ("a", EventType.Repaint), ("a", EventType.MouseUp), ("b", EventType.MouseUp) }, seen);
    }

    [Fact]
    public void A_queued_click_is_taken_by_the_input_pass_and_not_by_the_layout_pass()
    {
        GuiRecorder.BeginPass(EventType.Repaint);
        DrawButton();
        GuiRecorder.EndPass();
        var key = ButtonKey();
        Assert.NotNull(key);

        GuiRecorder.Click(key!);
        GuiRecorder.BeginPass(EventType.Layout);
        var inLayout = DrawButton();
        GuiRecorder.EndPass();
        Assert.False(inLayout);

        GuiRecorder.BeginPass(EventType.MouseUp);
        var inInput = DrawButton();
        GuiRecorder.EndPass();
        Assert.True(inInput);
        Assert.Contains(key!, GuiRecorder.LastTaken);
    }

    [Fact]
    public void A_click_no_control_took_is_dropped_at_the_end_of_its_input_pass()
    {
        GuiRecorder.Click("Test.EventPasses/none/0");
        GuiRecorder.BeginPass(EventType.Layout);
        GuiRecorder.EndPass();
        GuiRecorder.BeginPass(EventType.MouseUp);
        GuiRecorder.EndPass();
        Assert.Contains("Test.EventPasses/none/0", GuiRecorder.LastDropped);
    }
}
