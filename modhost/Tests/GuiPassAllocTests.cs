// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1960: the immediate-mode GUI stand-in's own allocation in a pass. A control's key is the same string in every pass, the elements of a pass are
/// reused by the next (a reset element draws what a fresh one would), a click still answers the control, and a warm pass allocates little.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiPassAllocTests
{
    private static readonly GUI.WindowFunction DrawWindowFunction = DrawWindow;

    private readonly ITestOutputHelper _out;

    public GuiPassAllocTests(ITestOutputHelper o) => _out = o;

    private static void DrawWindow(int id)
    {
        GUI.Toggle(new Rect(4, 4, 120, 20), true, "On");
        GUI.Label(new Rect(4, 28, 120, 20), "Inside");
        GUILayout.Label("Row", GUILayout.Width(60));
    }

    /// <summary>One pass of a behaviour that draws a label, a button, a layout button and a window; returns whether the button was clicked.</summary>
    private static bool Pass(string buttonText = "Go", EventType type = EventType.Repaint)
    {
        GuiRecorder.BeginPass(type);
        GuiRecorder.BeginBehaviour("Test.GuiOwner");
        GUI.Label(new Rect(0, 0, 120, 20), "Status");
        var clicked = GUI.Button(new Rect(0, 24, 120, 20), buttonText);
        GUILayout.Button("Layout", GUILayout.Width(80));
        GUI.Window(7, new Rect(10, 40, 260, 140), DrawWindowFunction, "Window");
        GuiRecorder.EndPass();
        return clicked;
    }

    private static List<GuiElement> ElementsOf(string title)
    {
        foreach (var w in GuiRecorder.LastFrame)
            if (w.Title == title)
                return w.Elements;
        throw new InvalidOperationException($"no window '{title}' in the last pass");
    }

    private static string? KeyOfButton(string text)
    {
        foreach (var w in GuiRecorder.LastFrame)
            foreach (var e in w.Elements)
                if (e.Kind == GuiElementKind.Button && e.Text == text)
                    return e.Key;
        return null;
    }

    [Fact]
    public void A_control_key_is_the_same_string_in_every_pass()
    {
        Pass();
        var first = KeyOfButton("Go");
        Pass();
        var second = KeyOfButton("Go");
        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.True(ReferenceEquals(first, second), "the key is made once and kept, not made again each pass");
    }

    [Fact]
    public void A_reused_element_draws_what_a_fresh_one_would()
    {
        Pass("Go");
        Pass("Stop");
        var screen = GuiRecorder.LastFrame[0];
        Assert.Equal(3, screen.Elements.Count);
        var button = screen.Elements[1];
        Assert.Equal(GuiElementKind.Button, button.Kind);
        Assert.Equal("Stop", button.Text);
        Assert.Equal(24f, button.Y);
        Assert.True(button.Enabled);
        Assert.Equal(-1, button.ClipIndex);
        Assert.Equal(1f, button.A);
        Assert.Equal("", button.TextureName);
        var window = GuiRecorder.LastFrame[1];
        Assert.Equal("Window", window.Title);
        Assert.Equal(3, window.Elements.Count);
        Assert.Equal(GuiElementKind.Toggle, window.Elements[0].Kind);
        Assert.Equal(1f, window.Elements[0].Value);
        Assert.NotEqual("", window.Elements[0].Key);
    }

    [Fact]
    public void A_click_on_a_button_still_answers_it_after_pooling()
    {
        Pass();
        var key = KeyOfButton("Go");
        Assert.NotNull(key);
        GuiRecorder.Click(key!);
        Assert.True(Pass("Go", EventType.MouseUp), "the queued click answers the button in the next input pass");
        Assert.False(Pass(), "and the click is taken once");
    }

    [Fact]
    public void A_warm_pass_allocates_little()
    {
        for (var i = 0; i < 50; i++)
            Pass();
        const int passes = 200;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < passes; i++)
            Pass();
        var perPass = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)passes;
        _out.WriteLine($"warm GUI pass: {perPass:F0} bytes a pass (test's own params arrays included)");
        Assert.True(perPass < 4096, $"a warm pass allocated {perPass:F0} bytes");
    }

    [Fact]
    public void Elements_of_the_last_pass_are_the_only_ones_listed()
    {
        Pass();
        Pass();
        var elements = ElementsOf("Window");
        Assert.Equal(3, elements.Count);
        Assert.Equal(GuiElementKind.Label, elements[1].Kind);
        Assert.Equal("Inside", elements[1].Text);
    }

    [Fact]
    public void A_window_drawn_the_same_keeps_its_model_and_a_changed_window_gets_a_new_one()
    {
        var models = new GuiWindowModels();
        Pass("Go");
        var first = models.Convert(GuiRecorder.LastFrame);
        Pass("Go");
        var second = models.Convert(GuiRecorder.LastFrame);
        Assert.Equal(2, second.Count);
        for (var i = 0; i < first.Count; i++)
            Assert.True(ReferenceEquals(first[i], second[i]), $"window {i} drawn the same keeps its model");
        Pass("Stop");
        var third = models.Convert(GuiRecorder.LastFrame);
        Assert.False(ReferenceEquals(second[0], third[0]), "the screen window changed its button's text");
        Assert.Equal("Stop", third[0].Elements[1].Text);
        Assert.True(ReferenceEquals(second[1], third[1]), "the window that did not change keeps its model");
        Assert.Equal("Go", second[0].Elements[1].Text);
    }
}
