// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2046: a control's picture is kept by the recorder. A toggle given a picture (GUI.Toggle, GUILayout.Toggle, the GUIContent forms) records it as a
/// button does; a button with text and a picture keeps both. (Kerbal Alarm Clock's blank toggles: the picture was dropped, so the toggle drew nothing.)
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiPictureControlTests
{
    private const string Owner = "Test.Pictures";

    // Plan 2032: the layout is measured against the engine's defaults, not a skin or canvases an earlier test in this process left.
    public GuiPictureControlTests() => GuiTestIsolation.Begin();

    private static IReadOnlyList<GuiWindow> Pass(Action body)
    {
        GuiRecorder.BeginPass(EventType.Repaint);
        GuiRecorder.BeginBehaviour(Owner);
        body();
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame;
    }

    [Fact]
    public void A_toggle_given_a_picture_records_the_picture()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/toggle" };
        var frame = Pass(() => GUI.Window(5, new Rect(0, 0, 200, 200), _ => GUI.Toggle(new Rect(10, 10, 30, 30), true, icon), "w"));
        var toggle = frame.Single(x => x.Id == 5).Elements.Single(e => e.Kind == GuiElementKind.Toggle);
        Assert.Equal("Mod/Icons/toggle", toggle.TextureName);
        Assert.Same(icon, toggle.TextureObject);
        Assert.Equal(1f, toggle.Value);
        Assert.Equal(string.Empty, toggle.Text);
    }

    [Fact]
    public void A_toggle_given_GUIContent_with_a_picture_and_text_records_both()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/content" };
        var frame = Pass(() => GUI.Window(6, new Rect(0, 0, 200, 200), _ => GUI.Toggle(new Rect(10, 10, 80, 20), false, new GUIContent("Armed", icon), GUI.skin.button), "w"));
        var toggle = frame.Single(x => x.Id == 6).Elements.Single(e => e.Kind == GuiElementKind.Toggle);
        Assert.Equal("Armed", toggle.Text);
        Assert.Equal("Mod/Icons/content", toggle.TextureName);
    }

    [Fact]
    public void A_layout_toggle_with_a_picture_and_no_text_is_a_32_pixel_square_that_keeps_the_picture()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/layout" };
        var frame = Pass(() => GUILayout.Window(7, new Rect(0, 0, 200, 200), _ => GUILayout.Toggle(false, icon, GUI.skin.toggle), "w"));
        var toggle = frame.Single(x => x.Id == 7).Elements.Single(e => e.Kind == GuiElementKind.Toggle);
        Assert.Equal(32f, toggle.Width, 1);
        Assert.Equal(32f, toggle.Height, 1);
        Assert.Equal("Mod/Icons/layout", toggle.TextureName);
    }

    [Fact]
    public void A_button_with_text_and_a_picture_keeps_both()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/go" };
        var frame = Pass(() => GUI.Window(8, new Rect(0, 0, 200, 200), _ => GUI.Button(new Rect(10, 10, 90, 24), new GUIContent("Go", icon)), "w"));
        var button = frame.Single(x => x.Id == 8).Elements.Single(e => e.Kind == GuiElementKind.Button);
        Assert.Equal("Go", button.Text);
        Assert.Equal("Mod/Icons/go", button.TextureName);
        Assert.Same(icon, button.TextureObject);
    }

    /// <summary>
    /// Plan 2052: a layout button with a picture and text is its text's width plus the picture's square (the control's height, the head's picture side
    /// plus its 6 px gap), so the head draws the picture beside the text and not over it. Measured against the same text without a picture.
    /// </summary>
    [Fact]
    public void A_layout_button_with_text_and_a_picture_is_its_text_plus_the_picture_square()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/alarm" };
        var frame = Pass(() => GUILayout.Window(10, new Rect(0, 0, 400, 200), _ =>
        {
            GUILayout.Button("Raw Alarm");
            GUILayout.Button(new GUIContent("Raw Alarm", icon), GUI.skin.button);
        }, "w"));
        var buttons = frame.Single(x => x.Id == 10).Elements.Where(e => e.Kind == GuiElementKind.Button).ToList();
        var plain = buttons[0];
        var pictured = buttons[1];
        Assert.Equal(plain.Height, pictured.Height, 1);
        Assert.Equal(plain.Width + pictured.Height, pictured.Width, 1);
        Assert.Equal("Mod/Icons/alarm", pictured.TextureName);
    }

    /// <summary>Plan 2052: a layout toggle with a picture and text takes the text's width plus the picture's square, not the text's width plus the box.</summary>
    [Fact]
    public void A_layout_toggle_with_text_and_a_picture_is_its_text_plus_the_picture_square_not_its_box()
    {
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/toggle-text" };
        var frame = Pass(() => GUILayout.Window(11, new Rect(0, 0, 400, 200), _ =>
        {
            GUILayout.Toggle(false, "Armed", GUI.skin.button);
            GUILayout.Toggle(false, new GUIContent("Armed", icon), GUI.skin.button);
        }, "w"));
        var toggles = frame.Single(x => x.Id == 11).Elements.Where(e => e.Kind == GuiElementKind.Toggle).ToList();
        // The text-only toggle keeps its 20 px box; the pictured one is drawn as a button and takes the picture's square instead.
        Assert.Equal(toggles[0].Width - 20 + toggles[1].Height, toggles[1].Width, 1);
        Assert.Equal("Mod/Icons/toggle-text", toggles[1].TextureName);
    }
}
