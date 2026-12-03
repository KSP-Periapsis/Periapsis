// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1624 goal 4: canvas windows draw images (a sprite's texture and its part of it), size an object by its content (content size fitter over a
/// layout group), clip a scroll rect's content to its rectangle and scroll it by the head's wheel answer; a destroyed object leaves its parent.
/// </summary>
[Collection("NativeWorld")]
public sealed class CanvasLayoutTests
{
    // Plan 1987: a pass takes the queued answers only as an input pass (the wheel answers a scroll view).
    private static GuiWindow Pass()
    {
        GuiRecorder.BeginPass(EventType.ScrollWheel);
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame.Single(w => w.Owner == "Canvas:Panel");
    }

    private static GameObject Ui(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent);
        return go;
    }

    private static GameObject Root()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Panel");
        root.AddComponent<Canvas>();
        ((RectTransform)root.transform).sizeDelta = new Vector2(400, 300);
        return root;
    }

    private static RectTransform TopStrip(GameObject go)
    {
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1);
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = Vector2.zero;
        return rt;
    }

    [Fact]
    public void A_sprite_image_is_a_picture_and_a_fitter_sizes_its_object_by_the_content()
    {
        var root = Root();
        var panel = Ui("Strip", root.transform);
        TopStrip(panel);
        panel.AddComponent<VerticalLayoutGroup>().spacing = 5;
        panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var texture = new Texture2D(64, 32) { name = "Mod/Icons/power" };
        panel.AddComponent<Image>().sprite = Sprite.Create(texture, new Rect(16, 0, 16, 32), new Vector2(0.5f, 0.5f));
        foreach (var name in new[] { "A", "B", "C" })
        {
            var label = Ui(name, panel.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(50, 20);
            label.AddComponent<Text>().text = name;
        }

        var w = Pass();
        var picture = w.Elements.Single(e => e.Kind == GuiElementKind.Texture);
        Assert.Equal("Mod/Icons/power", picture.TextureName);
        Assert.Equal(0.25f, picture.U, 4);
        Assert.Equal(0.25f, picture.UWidth, 4);
        Assert.Equal(1f, picture.VHeight, 4);
        Assert.Equal(3 * 20f + 2 * 5f, picture.Height, 3); // fitted: three rows and two gaps, not the strip's own 0
        Assert.Equal(24f, picture.Y, 3); // pinned to the window's top under the title bar
        Assert.Equal(24f + 25f, w.Elements.Single(e => e.Text == "B").Y, 3);
    }

    [Fact]
    public void A_scroll_rect_clips_its_content_and_the_wheel_scrolls_it()
    {
        var root = Root();
        var scrollGo = Ui("Scroll", root.transform);
        var srt = (RectTransform)scrollGo.transform;
        srt.anchorMin = Vector2.zero;
        srt.anchorMax = Vector2.one;
        srt.sizeDelta = Vector2.zero;
        srt.anchoredPosition = Vector2.zero;
        var scroll = scrollGo.AddComponent<ScrollRect>();
        var content = Ui("Content", scrollGo.transform);
        scroll.content = TopStrip(content);
        content.AddComponent<VerticalLayoutGroup>();
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        for (var i = 0; i < 20; i++)
        {
            var label = Ui("Row" + i, content.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(50, 20);
            label.AddComponent<Text>().text = "Row " + i;
        }

        var w = Pass();
        var viewIndex = w.Elements.FindIndex(e => e.Kind == GuiElementKind.ScrollView);
        var view = w.Elements[viewIndex];
        Assert.Equal(300f, view.Height, 3);
        Assert.Equal(400f, view.ContentHeight, 3);
        Assert.Equal(0f, view.ScrollY, 3);
        var row0 = w.Elements.Single(e => e.Text == "Row 0");
        Assert.Equal(24f, row0.Y, 3);
        Assert.Equal(viewIndex, row0.ClipIndex);
        Assert.All(w.Elements.Where(e => e.Kind == GuiElementKind.Label), e => Assert.Equal(viewIndex, e.ClipIndex));

        GuiRecorder.Scroll(view.Key, 0, 100);
        Pass(); // the answer is taken in this pass and moves the content from the next
        var after = Pass();
        Assert.Equal(0f, scroll.verticalNormalizedPosition, 3);
        Assert.Equal(100f, after.Elements.Single(e => e.Kind == GuiElementKind.ScrollView).ScrollY, 3);
        Assert.Equal(24f - 100f, after.Elements.Single(e => e.Text == "Row 0").Y, 3);
    }

    [Fact]
    public void A_destroyed_object_leaves_its_parent()
    {
        var root = Root();
        var a = Ui("A", root.transform);
        a.AddComponent<Text>().text = "A";
        Ui("B", root.transform).AddComponent<Text>().text = "B";
        Assert.Equal(2, root.transform.childCount);
        UnityEngine.Object.DestroyImmediate(a);
        Assert.Equal(1, root.transform.childCount);
        Assert.Equal(new[] { "B" }, Pass().Elements.Select(e => e.Text).ToArray());
    }

    /// <summary>
    /// Docs 2026-ugui-panel-size: SystemHeat's toolbar root is 200 x 0 with a size fitter and no layout group; its panel is placed 1,180 to the left and
    /// 810 up from the root (pivot bottom right). The window is the panel, not the root's zero-height rectangle plus the panel (1,580 x 1,181 before).
    /// </summary>
    [Fact]
    public void A_zero_height_root_with_a_fitter_is_a_window_as_big_as_the_panel_it_holds()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Panel");
        root.AddComponent<Canvas>();
        var rrt = (RectTransform)root.transform;
        rrt.anchorMin = new Vector2(0, 1);
        rrt.anchorMax = new Vector2(0, 1);
        rrt.pivot = new Vector2(1, 0);
        rrt.sizeDelta = new Vector2(200, 0);
        rrt.anchoredPosition = new Vector2(900, 480);
        root.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var panel = Ui("Panel body", root.transform);
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = new Vector2(0, 1);
        prt.anchorMax = new Vector2(0, 1);
        prt.pivot = new Vector2(1, 0);
        prt.sizeDelta = new Vector2(200, 0);
        prt.anchoredPosition = new Vector2(-1180, 810);
        panel.AddComponent<VerticalLayoutGroup>();
        panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        foreach (var name in new[] { "A", "B", "C" })
        {
            var label = Ui(name, panel.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(200, 30);
            label.AddComponent<Text>().text = name;
        }

        var w = Pass();
        Assert.Equal(200f, w.Width, 0);
        Assert.Equal(90f + 24f, w.Height, 0); // three rows of 30, under the title strip
        Assert.Equal(new[] { 24f, 54f, 84f }, w.Elements.Select(e => e.Y).ToArray());
    }

    /// <summary>Docs 2026-ugui-panel-size: a layout group's preferred height is its padding, its rows and its spacing between them.</summary>
    [Fact]
    public void A_layout_group_is_as_high_as_its_padding_rows_and_spacing()
    {
        var root = Root();
        var strip = Ui("Strip", root.transform);
        TopStrip(strip);
        var group = strip.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(0, 0, 4, 6);
        group.spacing = 5;
        strip.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        strip.AddComponent<Image>().sprite = Sprite.Create(new Texture2D(64, 32) { name = "Mod/Icons/box" }, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f));
        foreach (var name in new[] { "A", "B", "C" })
        {
            var label = Ui(name, strip.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(50, 20);
            label.AddComponent<Text>().text = name;
        }

        var w = Pass();
        var picture = w.Elements.Single(e => e.Kind == GuiElementKind.Texture);
        Assert.Equal(4 + 3 * 20 + 2 * 5 + 6, picture.Height, 3); // 80: padding, rows, gaps, padding
        Assert.Equal(24f + 4f, w.Elements.Single(e => e.Text == "A").Y, 3);
        Assert.Equal(24f + 4f + 25f, w.Elements.Single(e => e.Text == "B").Y, 3);
    }

    /// <summary>
    /// Plan 2042: a horizontal group the engine force-expands gives its controlled child the spare width of its inside. The DBS window's root is a row of one
    /// column: the column's preferred width (200) left the 320 window's heading bars 120 short, so the column is as wide as the row it sits in.
    /// </summary>
    [Fact]
    public void A_horizontal_group_gives_its_only_child_the_width_of_its_inside()
    {
        var root = Root();
        var row = root.AddComponent<HorizontalLayoutGroup>();
        row.childControlWidth = true;
        row.childForceExpandWidth = true;
        var body = Ui("Body", root.transform);
        body.AddComponent<LayoutElement>().preferredWidth = 200;
        body.AddComponent<VerticalLayoutGroup>().childControlWidth = true;
        var label = Ui("Heading", body.transform);
        label.AddComponent<Text>().text = "Vessel Situation";

        var w = Pass();
        var heading = w.Elements.Single(e => e.Text == "Vessel Situation");
        Assert.Equal(400f, heading.Width, 1);
        Assert.Equal(0f, heading.X, 1);
    }

    /// <summary>
    /// Plan 2042: a label in a row takes its one-line width, and the row's spare width is shared among its children in proportion (each one counts as 1 under
    /// force expand). "Power Generated" wrapped in a 100-wide guess, over the row below it (the DBS power rows).
    /// </summary>
    [Fact]
    public void A_label_in_a_row_is_as_wide_as_its_words_and_the_spare_is_shared_in_the_row()
    {
        var saved = CanvasUiRecorder.MeasureText;
        try
        {
            CanvasUiRecorder.MeasureText = (s, size) => s.Length * size * 0.6;
            var root = Root();
            var row = root.AddComponent<HorizontalLayoutGroup>();
            row.childControlWidth = true;
            row.childForceExpandWidth = true;
            row.spacing = 4;
            var title = Ui("Title", root.transform);
            var titleText = title.AddComponent<Text>();
            titleText.text = "Power Generated";
            titleText.fontSize = 12;
            var value = Ui("Value", root.transform);
            var valueText = value.AddComponent<Text>();
            valueText.text = "▲ 0.00 Ec/s";
            valueText.fontSize = 12;

            var w = Pass();
            // Words: 15 and 11 characters at 0.6 of 12 a character, plus 4 each: 112 and 83.2. With the gap of 4 they take 199.2 of 400, and the 200.8 spare splits in two.
            var t = w.Elements.Single(e => e.Text == "Power Generated");
            var v = w.Elements.Single(e => e.Text.StartsWith("▲", StringComparison.Ordinal));
            Assert.Equal(112f + 100.4f, t.Width, 1);
            Assert.Equal(83.2f + 100.4f, v.Width, 1);
            Assert.Equal(t.Width + 4f, v.X, 1);
            Assert.Equal(400f, v.X + v.Width, 1);
        }
        finally
        {
            CanvasUiRecorder.MeasureText = saved;
        }
    }

    /// <summary>
    /// Plan 2042 (plan 2040's rule on the uGUI path): a label whose one line is at most 15 % wider than its slot is drawn on one line at the size that fits
    /// ("Body Solar Altitude" in the DBS row: 114 in a 104 room is 10 px). Text far wider than its slot still wraps at its own size.
    /// </summary>
    [Fact]
    public void A_label_slightly_wider_than_its_slot_is_drawn_smaller_on_one_line_and_longer_text_still_wraps()
    {
        var saved = CanvasUiRecorder.MeasureText;
        try
        {
            CanvasUiRecorder.MeasureText = (s, size) => s.Length * size * 0.5;
            var root = Root();
            var near = Ui("Near", root.transform);
            ((RectTransform)near.transform).sizeDelta = new Vector2(108, 20);
            near.AddComponent<Text>().text = "Body Solar Altitude";
            near.GetComponent<Text>().fontSize = 12;
            var far = Ui("Far", root.transform);
            ((RectTransform)far.transform).sizeDelta = new Vector2(108, 20);
            far.AddComponent<Text>().text = "Vessel Orbital Altitude of the old craft";
            far.GetComponent<Text>().fontSize = 12;

            var w = Pass();
            var one = w.Elements.Single(e => e.Text == "Body Solar Altitude");
            Assert.Equal(10, one.FontSize);
            Assert.DoesNotContain('\n', one.Text);
            var wrapped = w.Elements.Single(e => e.Text.Contains('\n'));
            Assert.Equal(12, wrapped.FontSize);
        }
        finally
        {
            CanvasUiRecorder.MeasureText = saved;
        }
    }

    /// <summary>Docs 2026-ugui-panel-size: a layout element's minimum height is a floor under its group's preferred height, not a replacement for it.</summary>
    [Fact]
    public void A_minimum_height_on_a_layout_group_floors_its_preferred_height()
    {
        var root = Root();
        var strip = Ui("Strip", root.transform);
        TopStrip(strip);
        var group = strip.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(0, 0, 4, 6);
        group.spacing = 5;
        strip.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        strip.AddComponent<LayoutElement>().minHeight = 100;
        strip.AddComponent<Image>().sprite = Sprite.Create(new Texture2D(64, 32) { name = "Mod/Icons/box" }, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f));
        foreach (var name in new[] { "A", "B", "C" })
        {
            var label = Ui(name, strip.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(50, 20);
            label.AddComponent<Text>().text = name;
        }

        var w = Pass();
        Assert.Equal(100f, w.Elements.Single(e => e.Kind == GuiElementKind.Texture).Height, 3);
        Assert.Equal(24f + 4f, w.Elements.Single(e => e.Text == "A").Y, 3);
    }
}
