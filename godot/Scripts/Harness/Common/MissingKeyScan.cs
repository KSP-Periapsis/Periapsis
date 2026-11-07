// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Localization;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1539: finds interface text that shows a raw key. <see cref="OwnText.Get"/> returns the key itself when a key is in no table, so a control whose
/// text, tooltip or placeholder still starts with <see cref="OwnText.Prefix"/> is a missing key on screen.
/// </summary>
public static class MissingKeyScan
{
    /// <summary>The path and text of every control under <paramref name="root"/> that shows a raw key.</summary>
    public static List<string> Find(Node root)
    {
        var found = new List<string>();
        Walk(root, root, found);
        return found;
    }

    /// <summary>
    /// Plan 1546: the distinct characters under <paramref name="root"/> that the control's own font (the theme font and the fallbacks the game bundles; a system
    /// fallback is not counted) has no glyph for, so a machine without system fonts for a script would draw them as boxes.
    /// </summary>
    public static List<string> MissingGlyphs(Node root)
    {
        var missing = new SortedSet<string>(System.StringComparer.Ordinal);
        WalkGlyphs(root, missing);
        return new List<string>(missing);
    }

    private static void WalkGlyphs(Node node, SortedSet<string> missing)
    {
        if (node is Control { Visible: true } control)
        {
            var text = control switch
            {
                Label label => label.Text,
                Button button => button.Text,
                LineEdit edit => edit.Text,
                RichTextLabel rich => rich.Text,
                _ => null,
            };
            if (!string.IsNullOrEmpty(text) && control.GetThemeFont("font") is { } font)
                foreach (var rune in text.EnumerateRunes())
                    if (rune.Value > 0x7F && !System.Text.Rune.IsWhiteSpace(rune) && !font.HasChar(rune.Value))
                        missing.Add(rune.ToString());
        }
        foreach (var child in node.GetChildren())
            WalkGlyphs(child, missing);
    }

    private static void Walk(Node root, Node node, List<string> found)
    {
        if (node is Control control)
        {
            Add(root, node, control.TooltipText, found);
            switch (control)
            {
                case Label label:
                    Add(root, node, label.Text, found);
                    break;
                case Button button:
                    Add(root, node, button.Text, found);
                    break;
                case LineEdit edit:
                    Add(root, node, edit.Text, found);
                    Add(root, node, edit.PlaceholderText, found);
                    break;
                case RichTextLabel rich:
                    Add(root, node, rich.Text, found);
                    break;
            }
        }
        foreach (var child in node.GetChildren())
            Walk(root, child, found);
    }

    private static void Add(Node root, Node node, string? text, List<string> found)
    {
        if (!string.IsNullOrEmpty(text) && text.Contains(OwnText.Prefix, System.StringComparison.Ordinal))
            found.Add(root.GetPathTo(node) + ": " + text);
    }
}
