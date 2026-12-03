// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2034: a window's title strip. The title is drawn in the strip at the window's top (the style's top padding, at least 20 px); the content of a
/// GUILayout window starts below it, so no control of a titled window is drawn under its title. A GUI window keeps the rectangles the mod gave it. A
/// label that grows over the controls under its rectangle leaves them as a footer below the message's scroll view (KSPe's error box: the text ran under OK).
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiWindowTitleStripTests
{
    private const string Owner = "Test.TitleStrip";

    public GuiWindowTitleStripTests() => GuiTestIsolation.Begin();

    private static string LongText => string.Concat(Enumerable.Repeat("one two three four five six seven eight nine ten. ", 12));

    private static IReadOnlyList<GuiWindow> Pass(EventType type, Action body)
    {
        GuiRecorder.BeginPass(type);
        GuiRecorder.BeginBehaviour(Owner);
        body();
        GuiRecorder.EndPass();
        return GuiRecorder.LastFrame;
    }

    [Fact]
    public void A_layout_window_with_a_compact_top_padding_starts_its_content_below_the_title_strip()
    {
        // MechJeb's transparent and compact skins give a window a top padding of 5: its first row was drawn under the title ("Ascent Settings").
        var compact = new GUIStyle { padding = new RectOffset(5, 5, 5, 5) };
        var frame = Pass(EventType.Repaint, () => GUILayout.Window(1, new Rect(0, 0, 200, 200), _ => GUILayout.Label("first row", new GUIStyle()), "Ascent Settings", compact));
        var w = frame.Single(x => x.Id == 1);
        var label = w.Elements.Single(e => e.Kind == GuiElementKind.Label);
        Assert.Equal(20f, w.TitleStrip, 1);
        Assert.True(label.Y >= w.TitleStrip - 0.5f, $"the first row starts at {label.Y}, under the title strip {w.TitleStrip}");
    }

    [Fact]
    public void A_layout_window_with_a_taller_top_padding_keeps_that_padding_as_its_title_strip()
    {
        var tall = new GUIStyle { padding = new RectOffset(8, 8, 30, 8) };
        var frame = Pass(EventType.Repaint, () => GUILayout.Window(2, new Rect(0, 0, 200, 200), _ => GUILayout.Label("first row", new GUIStyle()), "Tall", tall));
        var w = frame.Single(x => x.Id == 2);
        var label = w.Elements.Single(e => e.Kind == GuiElementKind.Label);
        Assert.Equal(30f, w.TitleStrip, 1);
        Assert.True(label.Y >= 30f - 0.5f, $"the first row starts at {label.Y}");
    }

    [Fact]
    public void A_GUI_window_keeps_the_rectangles_the_mod_gave_its_controls()
    {
        // A GUI window's controls are placed by the mod in the window's own coordinates, title included: nothing moves them.
        var frame = Pass(EventType.Repaint, () => GUI.Window(3, new Rect(0, 0, 200, 200), _ => GUI.Label(new Rect(8, 6, 180, 20), "placed", new GUIStyle()), "Placed"));
        var w = frame.Single(x => x.Id == 3);
        var label = w.Elements.Single(e => e.Kind == GuiElementKind.Label);
        Assert.Equal(6f, label.Y, 1);
        Assert.Equal(20f, w.TitleStrip, 1);
    }

    [Fact]
    public void A_grown_message_label_leaves_the_buttons_under_its_rectangle_as_a_footer_below_the_scroll_view()
    {
        // KSPe's error box: the message label is shorter than its wrapped text, and OK and Cancel sit at the label's bottom edge. The text scrolls above
        // them; the buttons are not in the scroll view, so the text cannot run under them.
        var wrap = new GUIStyle { wordWrap = true };
        var frame = Pass(EventType.Repaint, () => GUI.Window(4, new Rect(40, 50, 300, 220), _ =>
        {
            GUI.Label(new Rect(8, 20, 280, 150), LongText, wrap);
            GUI.Button(new Rect(120, 180, 80, 25), "Cancel");
            GUI.Button(new Rect(210, 180, 80, 25), "OK");
        }, "Footer"));
        var w = frame.Single(x => x.Id == 4);
        var view = w.Elements.Single(e => e.Kind == GuiElementKind.ScrollView);
        var label = w.Elements.Single(e => e.Kind == GuiElementKind.Label);
        var ok = w.Elements.Single(e => e.Kind == GuiElementKind.Button && e.Text == "OK");
        var cancel = w.Elements.Single(e => e.Kind == GuiElementKind.Button && e.Text == "Cancel");

        Assert.True(label.Height > 150f, $"the label grew to {label.Height} for its lines");
        Assert.True(label.ClipIndex >= 0, "the message is in the scroll view");
        Assert.Equal(-1, ok.ClipIndex);
        Assert.Equal(-1, cancel.ClipIndex);
        Assert.Equal(180f, ok.Y, 1);
        Assert.Equal(180f, cancel.Y, 1);
        Assert.True(view.Y + view.Height <= ok.Y + 0.5f, $"the view ends at {view.Y + view.Height}, the buttons start at {ok.Y}");
        Assert.True(view.ContentHeight > view.Height, "the message is taller than the view, so it scrolls");
    }

    [Fact]
    public void A_wheel_answer_scrolls_the_message_above_a_footer_and_the_footer_stays_put()
    {
        var wrap = new GUIStyle { wordWrap = true };
        void Window() => GUI.Window(5, new Rect(40, 50, 300, 220), _ =>
        {
            GUI.Label(new Rect(8, 20, 280, 150), LongText, wrap);
            GUI.Button(new Rect(210, 180, 80, 25), "OK");
        }, "Footer wheel");
        var first = Pass(EventType.Repaint, Window).Single(x => x.Id == 5);
        var view = first.Elements.Single(e => e.Kind == GuiElementKind.ScrollView);

        GuiRecorder.Scroll(view.Key, 0f, 40f);
        var after = Pass(EventType.ScrollWheel, Window).Single(x => x.Id == 5);
        var moved = after.Elements.Single(e => e.Kind == GuiElementKind.ScrollView);
        var ok = after.Elements.Single(e => e.Kind == GuiElementKind.Button);
        Assert.Equal(40f, moved.ScrollY, 1);
        Assert.Equal(180f, ok.Y, 1);
        Assert.Equal(-1, ok.ClipIndex);
    }
}
