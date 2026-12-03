// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2054: a uGUI drop-down is a caption that shows its chosen option and a list that opens under it (a click on an option sets the value and fires
/// onValueChanged), and a simple image with preserveAspect keeps its sprite's shape inside its rectangle, centred. SystemHeat's body selector was one
/// toolbar row of 32 cells (no caption, a 4 px cell each), and the owner's systems monitor icons were drawn stretched.
/// </summary>
[Collection("NativeWorld")]
public sealed class CanvasControlTests
{
    // Plan 1987: a pass takes the queued answers only as an input pass (a click or a wheel answers a control).
    private static GuiWindow Pass()
    {
        GuiRecorder.BeginPass(EventType.ScrollWheel);
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame.Single(w => w.Owner == "Canvas:Panel");
    }

    private static GameObject Root()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Panel");
        root.AddComponent<Canvas>();
        ((RectTransform)root.transform).sizeDelta = new Vector2(400, 300);
        return root;
    }

    private static GameObject Ui(string name, Transform parent, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent);
        ((RectTransform)go.transform).sizeDelta = size;
        return go;
    }

    [Theory]
    [InlineData(true, GuiElementKind.Texture, 100f, 50f)]   // simple, preserveAspect: the 2:1 sprite fits the 100 square as 100 x 50
    [InlineData(false, GuiElementKind.Texture, 100f, 100f)] // without preserveAspect the sprite is stretched to the rectangle
    public void A_simple_image_with_preserve_aspect_keeps_its_sprite_shape_and_is_centred(bool preserveAspect, GuiElementKind kind, float width, float height)
    {
        var root = Root();
        var icon = Ui("Icon", root.transform, new Vector2(100, 100));
        var image = icon.AddComponent<Image>();
        image.sprite = Sprite.Create(new Texture2D(64, 32) { name = "Mod/Icons/systems" }, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f));
        image.preserveAspect = preserveAspect;

        var w = Pass();
        var picture = w.Elements.Single(e => e.Kind == kind);
        Assert.Equal(width, picture.Width, 2);
        Assert.Equal(height, picture.Height, 2);
        // Centred in the square, which is centred in the 400 x 300 root: the picture's centre is the root's (x 200 and, below the 24-unit title strip, y 174).
        Assert.Equal(200f, picture.X + picture.Width / 2f, 2);
        Assert.Equal(24f + 150f, picture.Y + picture.Height / 2f, 2);
    }

    [Fact]
    public void A_sliced_image_keeps_its_rectangle_even_with_preserve_aspect()
    {
        var root = Root();
        var panel = Ui("Panel9", root.transform, new Vector2(100, 100));
        var image = panel.AddComponent<Image>();
        image.sprite = Sprite.Create(new Texture2D(64, 32) { name = "Mod/Icons/frame" }, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f));
        image.type = Image.Type.Sliced;
        image.preserveAspect = true;

        var picture = Pass().Elements.Single(e => e.Kind == GuiElementKind.Texture);
        Assert.Equal(100f, picture.Width, 2);
        Assert.Equal(100f, picture.Height, 2);
    }

    [Fact]
    public void A_drop_down_shows_its_chosen_option_and_its_list_opens_and_a_click_picks_an_option()
    {
        var root = Root();
        var body = Ui("Body", root.transform, new Vector2(132, 31));
        var dropdown = body.AddComponent<Dropdown>();
        dropdown.AddOptions(new List<string> { "Kerbin", "Mun", "Minmus" });
        dropdown.value = 1;
        var picked = new List<int>();
        dropdown.onValueChanged.AddListener(picked.Add);

        // Closed: a caption that shows the chosen option, and no toolbar of cells.
        var closed = Pass();
        Assert.DoesNotContain(closed.Elements, e => e.Kind == GuiElementKind.Toolbar);
        var caption = closed.Elements.Single(e => e.Kind == GuiElementKind.Button && e.Text.EndsWith("▼", System.StringComparison.Ordinal));
        Assert.Equal("Mun ▼", caption.Text);
        Assert.DoesNotContain(closed.Elements, e => e.Kind == GuiElementKind.ScrollView);

        // A click on the caption opens the list: one button per option, under the caption.
        GuiRecorder.Click(caption.Key);
        var open = Pass();
        var list = open.Elements.Single(e => e.Kind == GuiElementKind.ScrollView);
        Assert.Equal(3 * caption.Height, list.Height, 2);
        Assert.Equal(new[] { "Kerbin", "Mun", "Minmus" }, open.Elements.Where(e => e.Kind == GuiElementKind.Button && e.Key.StartsWith(caption.Key + "#", System.StringComparison.Ordinal)).Select(e => e.Text).ToArray());

        // A click on an option sets the value (onValueChanged runs), the caption shows it and the list closes.
        GuiRecorder.Click(caption.Key + "#2");
        var after = Pass();
        Assert.Equal(new[] { 2 }, picked.ToArray());
        Assert.Equal(2, dropdown.value);
        Assert.Equal("Minmus ▼", after.Elements.Single(e => e.Kind == GuiElementKind.Button && e.Key == caption.Key).Text);
        Assert.DoesNotContain(after.Elements, e => e.Kind == GuiElementKind.ScrollView);
    }

    [Fact]
    public void A_long_drop_down_list_shows_eight_rows_and_a_pick_past_them_still_sets_the_value()
    {
        var root = Root();
        var body = Ui("Body", root.transform, new Vector2(132, 31));
        var dropdown = body.AddComponent<Dropdown>();
        dropdown.AddOptions(Enumerable.Range(0, 32).Select(i => "Body " + i).ToList());

        var caption = Pass().Elements.Single(e => e.Kind == GuiElementKind.Button && e.Text.EndsWith("▼", System.StringComparison.Ordinal));
        GuiRecorder.Click(caption.Key);
        var open = Pass();
        var list = open.Elements.Single(e => e.Kind == GuiElementKind.ScrollView);
        Assert.Equal(8 * caption.Height, list.Height, 2);
        Assert.Equal(32 * caption.Height, list.ContentHeight, 2);
        Assert.Equal(32, open.Elements.Count(e => e.Kind == GuiElementKind.Button && e.Key.StartsWith(caption.Key + "#", System.StringComparison.Ordinal)));

        // Scrolled to the bottom, the last option is in view; a click on it sets the value.
        GuiRecorder.Click(caption.Key + "#31");
        Pass();
        Assert.Equal(31, dropdown.value);
    }
}
