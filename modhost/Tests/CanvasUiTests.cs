// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1621 goal 2: the canvas UI stand-in (<c>UnityEngine.UI</c>, <c>UnityEngine.UIModule</c>) recorded into the same GUI model as the immediate-mode
/// GUI: a canvas built from code (as a mod builds one around a prefab) becomes a window; its button, toggle, slider and input field answer the head.
/// </summary>
[Collection("NativeWorld")]
public sealed class CanvasUiTests
{
    // Plan 1987: a pass takes the queued answers only as an input pass (a click's mouse up).
    private static GuiWindow Pass()
    {
        GuiRecorder.BeginPass(EventType.MouseUp);
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame.Single(w => w.Owner == "Canvas:Systems");
    }

    private static GameObject Ui(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent);
        return go;
    }

    [Fact]
    public void A_canvas_is_a_window_and_its_controls_answer()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Systems");
        root.AddComponent<Canvas>();
        Assert.IsType<RectTransform>(root.transform);
        ((RectTransform)root.transform).sizeDelta = new Vector2(320, 200);
        Ui("Title", root.transform).AddComponent<Text>().text = "Power";
        var buttonGo = Ui("Close", root.transform);
        var button = buttonGo.AddComponent<Button>();
        Ui("Label", buttonGo.transform).AddComponent<Text>().text = "Close";
        var clicks = 0;
        button.onClick.AddListener(() => clicks++);
        var toggle = Ui("Show", root.transform).AddComponent<Toggle>();
        var toggled = new List<bool>();
        toggle.onValueChanged.AddListener(toggled.Add);
        var slider = Ui("Rate", root.transform).AddComponent<Slider>();
        slider.minValue = 0;
        slider.maxValue = 10;
        var field = Ui("Name", root.transform).AddComponent<InputField>();

        var w = Pass();
        Assert.Equal(new[] { GuiElementKind.Label, GuiElementKind.Button, GuiElementKind.Toggle, GuiElementKind.Slider, GuiElementKind.TextField },
            w.Elements.Select(e => e.Kind).ToArray());
        Assert.Equal("Close", w.Elements[1].Text);
        Assert.Equal(320, w.Width);

        GuiRecorder.Click(w.Elements[1].Key);
        GuiRecorder.SetValue(w.Elements[2].Key, 1);
        GuiRecorder.SetValue(w.Elements[3].Key, 7.5f);
        GuiRecorder.SetText(w.Elements[4].Key, "main bus");
        GuiRecorder.Move(w.Owner, w.Id, 30, -10);
        var x = w.X;
        var after = Pass();
        Assert.Equal(1, clicks);
        Assert.Equal(new[] { true }, toggled);
        Assert.Equal(7.5f, slider.value, 3);
        Assert.Equal("main bus", field.text);
        Assert.Equal(x + 30, after.X, 3);
        Assert.Equal(1f, after.Elements[2].Value, 3);

        // A copy (Instantiate) is a second window whose button reaches the copy's own listener list, not the original's.
        root.SetActive(false);
        var copy = UnityEngine.Object.Instantiate(root);
        copy.SetActive(true);
        copy.GetComponentInChildren<Button>().onClick.AddListener(() => clicks += 10);
        Assert.IsType<RectTransform>(copy.transform);
        Assert.Equal(new Vector2(320, 200), ((RectTransform)copy.transform).sizeDelta);
        Assert.Equal(5, copy.transform.childCount);
        var copyWindow = PassAll().Single(x => x.Owner == "Canvas:Systems");
        GuiRecorder.Click(copyWindow.Elements[1].Key);
        PassAll();
        Assert.Equal(11, clicks); // the copy's listener only: the original is hidden and its list was not shared
    }

    /// <summary>Plan 1622 goal 4: controls are placed by their anchors, and a vertical layout group stacks its children by their preferred height.</summary>
    [Fact]
    public void Controls_are_placed_by_their_anchors_and_layout_groups()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Systems");
        root.AddComponent<Canvas>();
        ((RectTransform)root.transform).sizeDelta = new Vector2(400, 300);
        // A button pinned to the top-right corner, 100 x 40.
        var close = Ui("Close", root.transform);
        var rt = (RectTransform)close.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
        rt.sizeDelta = new Vector2(100, 40);
        rt.anchoredPosition = Vector2.zero;
        close.AddComponent<Button>();
        // A column stretched over the left half, with padding 10 and spacing 5, of two labels 30 high.
        var column = Ui("Column", root.transform);
        var crt = (RectTransform)column.transform;
        crt.anchorMin = new Vector2(0, 0);
        crt.anchorMax = new Vector2(0.5f, 1);
        crt.sizeDelta = Vector2.zero;
        crt.anchoredPosition = Vector2.zero;
        var group = column.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(10, 10, 10, 10);
        group.spacing = 5;
        foreach (var name in new[] { "A", "B" })
        {
            var label = Ui(name, column.transform);
            ((RectTransform)label.transform).sizeDelta = new Vector2(50, 30);
            label.AddComponent<Text>().text = name;
        }
        var w = Pass();
        Assert.Equal(400, w.Width);
        var button = w.Elements.Single(e => e.Kind == GuiElementKind.Button);
        Assert.Equal(300f, button.X, 3);
        Assert.Equal(24f, button.Y, 3); // under the title bar
        Assert.Equal(100f, button.Width, 3);
        var a = w.Elements.Single(e => e.Text == "A");
        var b = w.Elements.Single(e => e.Text == "B");
        Assert.Equal(10f, a.X, 3);
        Assert.Equal(24f + 10f, a.Y, 3);
        Assert.Equal(24f + 10f + 30f + 5f, b.Y, 3);
        Assert.Equal(180f, a.Width, 3); // child force-expand width: 200 - 20
        root.SetActive(false);
    }

    /// <summary>Plan 1622 goal 2: a popup dialog is canvas UI under the dialog canvas: its own window with title, message and buttons; a button runs its callback and closes it.</summary>
    [Fact]
    public void A_popup_dialog_is_a_window_whose_button_runs_and_dismisses_it()
    {
        var world = new NativeWorld(null, null, null);
        var chosen = 0;
        PopupDialog.SpawnPopupDialog(new MultiOptionDialog("confirm", "Delete the loop?", "Loops", UISkinManager.defaultSkin,
            new DialogGUILabel(() => "live " + chosen), new DialogGUIButton("Yes", () => chosen++), new DialogGUIButton("No", () => { }, false)), false, UISkinManager.defaultSkin);
        world.Tick(0.02);
        var w = PassAll().Single(x => x.Owner == "Canvas:confirm");
        Assert.Equal(new[] { "Loops", "Delete the loop?", "live 0" }, w.Elements.Where(e => e.Kind == GuiElementKind.Label).Select(e => e.Text).ToArray());
        Assert.Equal(new[] { "Yes", "No" }, w.Elements.Where(e => e.Kind == GuiElementKind.Button).Select(e => e.Text).ToArray());
        GuiRecorder.Click(w.Elements.First(e => e.Text == "Yes").Key);
        PassAll();
        world.Tick(0.02);
        Assert.Equal(1, chosen);
        Assert.Empty(PopupDialog.PeriapsisOpen);
        Assert.DoesNotContain(PassAll(), x => x.Owner == "Canvas:confirm");
    }

    /// <summary>
    /// Plan 1789: a long dialog message wraps at the window's width (its lines are the label's own, one per line) and the window grows to hold them,
    /// instead of the line being cut at the box edge.
    /// </summary>
    [Fact]
    public void A_long_dialog_message_wraps_inside_the_window_and_grows_it()
    {
        var world = new NativeWorld(null, null, null);
        var text = string.Concat(System.Linq.Enumerable.Repeat("The part was rescaled to two and a half times its size, and its mass follows. ", 6));
        PopupDialog.SpawnPopupDialog(new MultiOptionDialog("wrapped", text, "Scale", UISkinManager.defaultSkin,
            new DialogGUIButton("OK", () => { })), false, UISkinManager.defaultSkin);
        world.Tick(0.02);
        var w = PassAll().Single(x => x.Owner == "Canvas:wrapped");
        var message = w.Elements.Single(e => e.Kind == GuiElementKind.Label && e.Text.Contains("rescaled", System.StringComparison.Ordinal));
        Assert.Contains('\n', message.Text);
        Assert.True(message.Text.Split('\n').All(line => line.Length < text.Length / 2), "the lines are shorter than the message");
        Assert.True(w.Height > 224f, $"the window grows for its lines: {w.Height}");
    }

    // Plan 1987: an input pass (a click's mouse up), the one that takes the queued answers.
    private static IReadOnlyList<GuiWindow> PassAll()
    {
        GuiRecorder.BeginPass(EventType.MouseUp);
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame;
    }

    /// <summary>
    /// Plan 1684: a control's children are its own parts, except one holding controls of its own: a list a mod opens under the toggle pressed (SCANsat's
    /// drop-downs) is drawn and its buttons answer.
    /// </summary>
    [Fact]
    public void A_list_opened_under_a_toggle_is_drawn_and_answers()
    {
        _ = new NativeWorld(null, null, null);
        var root = new GameObject("Systems");
        root.AddComponent<Canvas>();
        ((RectTransform)root.transform).sizeDelta = new Vector2(400, 300);
        var toggleGo = Ui("Map Type", root.transform);
        var toggle = toggleGo.AddComponent<Toggle>();
        Ui("Caption", toggleGo.transform).AddComponent<Text>().text = "Map Type";
        var picked = new List<string>();
        toggle.onValueChanged.AddListener(on =>
        {
            if (!on)
                return;
            var list = Ui("List", toggleGo.transform);
            foreach (var name in new[] { "Altimetry", "Slope" })
            {
                var item = Ui(name, list.transform);
                item.AddComponent<Button>().onClick.AddListener(() => picked.Add(name));
                Ui("Text", item.transform).AddComponent<Text>().text = name;
            }
        });
        var w = Pass();
        Assert.Equal("Map Type", w.Elements.Single(e => e.Kind == GuiElementKind.Toggle).Text);
        Assert.DoesNotContain(w.Elements, e => e.Kind == GuiElementKind.Button);
        GuiRecorder.Click(w.Elements.Single(e => e.Kind == GuiElementKind.Toggle).Key);
        Pass();
        var items = Pass().Elements.Where(e => e.Kind == GuiElementKind.Button).ToList();
        Assert.Equal(new[] { "Altimetry", "Slope" }, items.Select(e => e.Text).ToArray());
        Assert.All(items, e => Assert.StartsWith(w.Elements.Single(x => x.Kind == GuiElementKind.Toggle).Key + "/", e.Key));
        GuiRecorder.Click(items[1].Key);
        Pass();
        Assert.Equal(new[] { "Slope" }, picked);
    }

    /// <summary>Plan 1684: rich-text tags leave a caption before the head draws it; typed text and a bare '&lt;' are kept.</summary>
    [Theory]
    [InlineData("<size=14>Altimetry", "Altimetry")]
    [InlineData("<b>Orbit</b> <color=#FF0000>Info</color>", "Orbit Info")]
    [InlineData("a < b and <none>", "a < b and <none>")]
    [InlineData("", "")]
    public void Rich_text_tags_are_stripped_from_captions(string text, string shown) => Assert.Equal(shown, RichTextMarkup.Strip(text));
}