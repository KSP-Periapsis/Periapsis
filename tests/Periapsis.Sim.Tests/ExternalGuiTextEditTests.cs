// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1619: the cursor editing a head applies to an external (mod IMGUI) text field.</summary>
public sealed class ExternalGuiTextEditTests
{
    [Fact]
    public void Typing_goes_in_at_the_cursor_and_moves_it()
    {
        Assert.Equal(("aXbc", 2), ExternalGuiTextEdit.Type("abc", 1, 'X'));
        Assert.Equal(("abcX", 4), ExternalGuiTextEdit.Type("abc", 3, 'X'));
        Assert.Equal(("abc", 1), ExternalGuiTextEdit.Type("abc", 1, 'X', maxLength: 3)); // full
    }

    [Fact]
    public void Edit_keys_change_the_text_and_cursor()
    {
        Assert.Equal(("ac", 1), ExternalGuiTextEdit.Apply("abc", 2, ExternalGuiTextEdit.EditKey.Backspace));
        Assert.Equal(("abc", 0), ExternalGuiTextEdit.Apply("abc", 0, ExternalGuiTextEdit.EditKey.Backspace));
        Assert.Equal(("ab", 2), ExternalGuiTextEdit.Apply("abc", 2, ExternalGuiTextEdit.EditKey.Delete));
        Assert.Equal(("abc", 3), ExternalGuiTextEdit.Apply("abc", 3, ExternalGuiTextEdit.EditKey.Delete));
        Assert.Equal(("abc", 0), ExternalGuiTextEdit.Apply("abc", 0, ExternalGuiTextEdit.EditKey.Left));
        Assert.Equal(("abc", 3), ExternalGuiTextEdit.Apply("abc", 3, ExternalGuiTextEdit.EditKey.Right));
        Assert.Equal(("abc", 0), ExternalGuiTextEdit.Apply("abc", 2, ExternalGuiTextEdit.EditKey.Home));
        Assert.Equal(("abc", 3), ExternalGuiTextEdit.Apply("abc", 1, ExternalGuiTextEdit.EditKey.End));
        Assert.Equal(("abc", 3), ExternalGuiTextEdit.Apply("abc", 9, ExternalGuiTextEdit.EditKey.Right)); // a cursor past the end is clamped
    }

    [Fact]
    public void A_selection_is_replaced_copied_and_cut()
    {
        Assert.Equal((1, 2), ExternalGuiTextEdit.Selection("abcd", 3, 1));
        Assert.Equal((1, 2), ExternalGuiTextEdit.Selection("abcd", 1, 3));
        Assert.Equal("bc", ExternalGuiTextEdit.Selected("abcd", 3, 1));
        Assert.Equal("", ExternalGuiTextEdit.Selected("abcd", 3, -1));
        Assert.Equal(("aXd", 2), ExternalGuiTextEdit.Replace("abcd", 3, 1, "X", false)); // typing over a selection
        Assert.Equal(("ad", 1), ExternalGuiTextEdit.Replace("abcd", 1, 3, "", false)); // cut
        Assert.Equal(("ab x yc", 6), ExternalGuiTextEdit.Replace("abc", 2, -1, " x\ny", false)); // a one-line field takes a break as a space
        Assert.Equal(("ab x\nyc", 6), ExternalGuiTextEdit.Replace("abc", 2, -1, " x\r\ny", true));
        Assert.Equal(("abXYc", 4), ExternalGuiTextEdit.Replace("abc", 2, -1, "XYZ", false, maxLength: 5)); // what fits
    }

    [Fact]
    public void A_text_area_wraps_at_spaces_and_keeps_its_line_breaks()
    {
        static double Width(string s) => s.Length; // one unit a character
        Assert.Equal(new[] { (0, 6), (6, 5) }, ExternalGuiTextEdit.Wrap("hello world", 6, Width));
        Assert.Equal(new[] { (0, 2), (3, 5) }, ExternalGuiTextEdit.Wrap("ab\ncdefg", 10, Width));
        Assert.Equal(new[] { (0, 4), (4, 4), (8, 1) }, ExternalGuiTextEdit.Wrap("abcdefghi", 4, Width)); // one long word breaks mid-word
        Assert.Equal(new[] { (0, 0) }, ExternalGuiTextEdit.Wrap("", 4, Width));
    }
}
