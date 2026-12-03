// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2080: a window a mod draws with a rectangle (<c>GUI.Window</c>) fits its content sideways as well as downwards: content that runs past its right edge
/// widens the window (nothing scrolls sideways, so it was clipped), and a window whose content fits keeps the size its mod gave it.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiWindowFitTests : IDisposable
{
    private static readonly (double Width, double Height) Screen = (1000, 600);

    public GuiWindowFitTests()
    {
        GuiRecorder.ScreenSizeProvider = () => Screen;
        GuiRecorder.ForgetWindowMemory();
    }

    public void Dispose()
    {
        GuiRecorder.ScreenSizeProvider = null;
        GuiRecorder.ForgetWindowMemory();
    }

    /// <summary>One pass of a window that draws one label at <paramref name="label"/>, returning the window's answer.</summary>
    private static Rect DrawWindow(string owner, Rect rect, Rect label)
    {
        GuiRecorder.BeginPass(EventType.Repaint);
        GuiRecorder.BeginBehaviour(owner);
        var answer = GUI.Window(1, rect, _ => GUI.Label(label, "Text"), "Window");
        GuiRecorder.EndPass();
        return answer;
    }

    [Fact]
    public void Content_past_the_right_edge_widens_the_window_to_hold_it()
    {
        // The label reaches x 268; the default padding keeps 8 px on the right, so the window is 276 wide (it was 200: the label was clipped).
        var answer = DrawWindow("Test.Fit.Wide", new Rect(0, 0, 200, 120), new Rect(8, 24, 260, 20));

        Assert.Equal(276, answer.width, 0.01);
    }

    [Fact]
    public void Content_that_fits_keeps_the_size_the_mod_gave()
    {
        var answer = DrawWindow("Test.Fit.Fits", new Rect(0, 0, 200, 120), new Rect(8, 24, 100, 20));

        Assert.Equal(200, answer.width, 0.01);
    }
}
