// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1932: the canvas recorder's word wrap is kept by (text, size, width) and dropped when the head's measure changes. The same inputs must give the same
/// lines (the layout asks every GUI pass), and a new measure must give the lines of that measure, not the earlier ones.
/// </summary>
[Collection("NativeWorld")]
public sealed class WrapCacheTests
{
    private static Text WrappingText(string text, int size)
    {
        var go = new GameObject("WrapCacheText", typeof(RectTransform));
        var t = go.AddComponent<Text>();
        t.text = text;
        t.fontSize = size;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        return t;
    }

    [Fact]
    public void RepeatedWrapGivesTheSameLinesAndANewMeasureGivesItsOwn()
    {
        var sentence = string.Join(" ", Enumerable.Repeat("measured words wrap", 12));
        var text = WrappingText(sentence, 12);
        var saved = CanvasUiRecorder.MeasureText;
        try
        {
            // Each character is half an em wide: a 200-wide box holds about 33 characters a line.
            CanvasUiRecorder.MeasureText = (s, size) => s.Length * size * 0.5;
            var first = CanvasUiRecorder.WrappedLines(text, 200f).ToList();
            var again = CanvasUiRecorder.WrappedLines(text, 200f).ToList();
            Assert.Equal(first, again);
            Assert.True(first.Count > 1, "the sentence wraps at 200");
            Assert.Equal(sentence.Replace(" ", ""), string.Concat(first).Replace(" ", ""));

            // A wider glyph measure wraps the same text into more lines: the cached lines of the first measure are not served.
            CanvasUiRecorder.MeasureText = (s, size) => s.Length * size * 1.0;
            var wider = CanvasUiRecorder.WrappedLines(text, 200f).ToList();
            Assert.True(wider.Count > first.Count, $"wider glyphs wrap to more lines ({wider.Count} against {first.Count})");
        }
        finally
        {
            CanvasUiRecorder.MeasureText = saved;
        }
    }

    [Fact]
    public void ADifferentWidthOrSizeIsItsOwnEntry()
    {
        var text = WrappingText(string.Join(" ", Enumerable.Repeat("entry", 30)), 12);
        var saved = CanvasUiRecorder.MeasureText;
        try
        {
            CanvasUiRecorder.MeasureText = (s, size) => s.Length * size * 0.5;
            var narrow = CanvasUiRecorder.WrappedLines(text, 100f).Count;
            var wide = CanvasUiRecorder.WrappedLines(text, 400f).Count;
            Assert.True(narrow > wide, $"a narrower box wraps to more lines ({narrow} against {wide})");
            text.fontSize = 24;
            var bigger = CanvasUiRecorder.WrappedLines(text, 400f).Count;
            Assert.True(bigger > wide, $"a larger font wraps to more lines ({bigger} against {wide})");
        }
        finally
        {
            CanvasUiRecorder.MeasureText = saved;
        }
    }
}
