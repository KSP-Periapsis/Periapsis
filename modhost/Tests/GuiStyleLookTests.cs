// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2050: a mod's style paints. A texture the mod painted keeps its pixels and says whether any shows; a control or window whose style has a visible
/// background records it per state with the state's text colour and the border; the stand-in skin's clear backgrounds record nothing. The layout follows
/// IMGUI's fixedHeight (the height a control calculates is overridden) and stretchHeight (a control in a row takes the row's height).
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiStyleLookTests
{
    private const string Owner = "Test.StyleLook";

    // Plan 2032: the layout is measured against the engine's defaults, not a skin or canvases an earlier test in this process left.
    public GuiStyleLookTests() => GuiTestIsolation.Begin();

    private static IReadOnlyList<GuiWindow> Pass(Action body)
    {
        GuiRecorder.BeginPass(EventType.Repaint);
        GuiRecorder.BeginBehaviour(Owner);
        body();
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame;
    }

    private static Texture2D Painted(string name, Color color)
    {
        var tex = new Texture2D(4, 4) { name = name };
        var pixels = new Color[16];
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = color;
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    [Fact]
    public void A_texture_keeps_the_pixels_a_mod_sets_and_knows_whether_any_shows()
    {
        var tex = new Texture2D(2, 2);
        Assert.False(tex.PeriapsisHasVisiblePixels);
        tex.SetPixel(1, 0, new Color(1f, 0f, 0f, 1f));
        Assert.True(tex.PeriapsisHasVisiblePixels);
        Assert.Equal(1f, tex.GetPixel(1, 0).r, 3);
        // The engine keeps rows bottom first, the published picture is top row first: the pixel at (1, 0) is in row 1 (the bottom one), column 1.
        var rgba = tex.PeriapsisRgbaTopDown();
        Assert.Equal((byte)255, rgba[(1 * 2 + 1) * 4]);
        Assert.Equal((byte)0, rgba[(0 * 2 + 1) * 4]);
    }

    [Fact]
    public void A_write_after_a_check_is_seen_by_the_next_check()
    {
        var tex = new Texture2D(2, 2);
        Assert.False(tex.PeriapsisHasVisiblePixels);
        tex.SetPixels32(new Color32[] { new(0, 0, 0, 0), new(0, 0, 0, 0), new(0, 0, 0, 0), new(9, 9, 9, 255) });
        Assert.True(tex.PeriapsisHasVisiblePixels);
        tex.SetPixels(new Color[] { new(0, 0, 0, 0), new(0, 0, 0, 0), new(0, 0, 0, 0), new(0, 0, 0, 0) });
        Assert.False(tex.PeriapsisHasVisiblePixels);
    }

    [Fact]
    public void A_button_whose_style_paints_a_background_records_it_with_its_state_colours_and_border()
    {
        var normal = Painted("Mod/Skin/normal", new Color(0.2f, 0.4f, 0.6f, 1f));
        var hover = Painted("Mod/Skin/hover", new Color(0.9f, 0.9f, 0.1f, 1f));
        var style = new GUIStyle(GUI.skin.button) { name = "mod-button", border = new RectOffset(3, 3, 4, 5) };
        style.normal = new GUIStyleState { background = normal, textColor = new Color(0.1f, 0.2f, 0.3f, 1f) };
        style.hover = new GUIStyleState { background = hover, textColor = Color.white };
        var frame = Pass(() => GUI.Window(20, new Rect(0, 0, 200, 200), _ => GUI.Button(new Rect(10, 10, 90, 24), "Go", style), "w"));
        var button = frame.Single(x => x.Id == 20).Elements.Single(e => e.Kind == GuiElementKind.Button);
        Assert.NotNull(button.Look);
        Assert.Same(normal, button.Look.Backgrounds[GuiStyleLook.Normal]);
        Assert.Same(hover, button.Look.Backgrounds[GuiStyleLook.Hover]);
        Assert.Null(button.Look.Backgrounds[GuiStyleLook.Active]);
        Assert.Null(button.Look.Backgrounds[GuiStyleLook.On]);
        Assert.Equal(0.1f, button.Look.Text[GuiStyleLook.Normal].R, 3);
        Assert.Equal((3, 3, 4, 5), button.Look.Border);
    }

    [Fact]
    public void A_control_with_a_skin_style_or_a_clear_background_records_no_look()
    {
        var clear = new GUIStyle { name = "clear", normal = new GUIStyleState { background = new Texture2D(1, 1) } };
        var frame = Pass(() => GUI.Window(21, new Rect(0, 0, 200, 200), _ =>
        {
            GUI.Button(new Rect(10, 10, 90, 24), "Skin");
            GUI.Box(new Rect(10, 40, 90, 24), "Clear", clear);
        }, "w"));
        var window = frame.Single(x => x.Id == 21);
        Assert.All(window.Elements, e => Assert.Null(e.Look));
        Assert.Null(window.Look);
    }

    [Fact]
    public void A_window_whose_style_paints_a_background_records_it_and_its_title_colour()
    {
        var back = Painted("Mod/Window/back", new Color(0.3f, 0.3f, 0.3f, 1f));
        var style = new GUIStyle(GUI.skin.window) { name = "mod-window", border = new RectOffset(6, 6, 20, 6) };
        style.normal = new GUIStyleState { background = back, textColor = new Color(1f, 0.8f, 0.2f, 1f) };
        var frame = Pass(() => GUI.Window(22, new Rect(0, 0, 200, 200), _ => { }, "Titled", style));
        var window = frame.Single(x => x.Id == 22);
        Assert.NotNull(window.Look);
        Assert.Same(back, window.Look.Backgrounds[GuiStyleLook.Normal]);
        Assert.Equal(0.8f, window.Look.Text[GuiStyleLook.Normal].G, 3);
    }

    [Fact]
    public void A_style_fixed_height_overrides_the_height_a_button_calculates()
    {
        var style = new GUIStyle(GUI.skin.button) { fixedHeight = 17f };
        var frame = Pass(() => GUI.Window(23, new Rect(0, 0, 200, 200), _ => GUILayout.Button("Go", style), "w"));
        var button = frame.Single(x => x.Id == 23).Elements.Single(e => e.Kind == GuiElementKind.Button);
        Assert.Equal(17f, button.Height, 1);
    }

    [Fact]
    public void A_control_whose_style_stretches_takes_the_height_of_its_row_and_one_that_does_not_keeps_its_own()
    {
        var tall = new GUIStyle(GUI.skin.toggle) { fixedHeight = 40f };
        var stretch = new GUIStyle(GUI.skin.button) { stretchHeight = true };
        var keep = new GUIStyle(GUI.skin.button);
        var icon = new Texture2D(4, 4) { name = "Mod/Icons/row" };
        var frame = Pass(() => GUI.Window(24, new Rect(0, 0, 300, 200), _ =>
        {
            GUILayout.BeginHorizontal();
            GUILayout.Toggle(true, "Plus", tall);
            GUILayout.Button(icon, stretch);
            GUILayout.Button(icon, keep);
            GUILayout.EndHorizontal();
        }, "w"));
        var elements = frame.Single(x => x.Id == 24).Elements;
        var toggle = elements.Single(e => e.Kind == GuiElementKind.Toggle);
        var buttons = elements.Where(e => e.Kind == GuiElementKind.Button).ToList();
        Assert.Equal(40f, toggle.Height, 1);
        Assert.Equal(40f, buttons[0].Height, 1);
        Assert.Equal(32f, buttons[1].Height, 1);
    }

    [Fact]
    public void A_painted_texture_is_published_under_a_key_the_head_can_read()
    {
        var tex = Painted("Mod/Publish", new Color(0.5f, 0.5f, 0.5f, 1f));
        var key = NativeModuleProvider.PublishedTexture(tex);
        Assert.NotNull(key);
        Assert.True(Periapsis.Sim.World.ExternalTextures.TryGet(key!, out var picture));
        Assert.Equal(4, picture.Width);
        Assert.Equal(4 * 4 * 4, picture.Rgba.Length);
    }
}
