// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1471: the card a part's hover shows (a catalogue tile's tooltip and the info beside a placed part): the title, the mod the part comes from as a dim line under it,
/// a thin rule, the facts as label and value rows (labels left and dim, values right), and any notes (what unlocks a locked part, a contract test, the right-click hint)
/// under a second rule. Built from <see cref="PartInfoCard"/> through the kit's sizes and colours, so it changes with the rest of the interface.
/// </summary>
public static class PartInfoCardView
{
    /// <summary>The card's width at 100 % scale; long values and notes wrap inside it.</summary>
    public const float Width = 320f;

    /// <summary>A note under the facts and the colour it is drawn in (null: the dim caption colour).</summary>
    public readonly record struct Note(string Text, Color? Colour = null);

    /// <summary>The card's content: put it in a tooltip (the engine draws the panel) or in <see cref="UiKit.Panel"/>.</summary>
    public static VBoxContainer Build(PartInfoCard card, IReadOnlyList<Note>? notes = null)
    {
        var root = new VBoxContainer { Name = "PartInfoCard", MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0) };
        root.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));

        var title = UiKit.Text(card.Title, UiTheme.FontHeading);
        title.Name = "Title";
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0); // an autowrapped label asks for a height at its width: without one it asks for a line per word
        root.AddChild(title);
        if (!string.IsNullOrWhiteSpace(card.Origin))
        {
            var origin = UiKit.Text(card.Origin, UiTheme.FontChip, UiTheme.TextDim);
            origin.Name = "Origin";
            origin.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            origin.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            origin.CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);
            root.AddChild(origin);
        }

        if (!string.IsNullOrWhiteSpace(card.Description))
        {
            // Plan 1517: the part's description under the title, as the original's part tooltip shows it.
            var description = UiKit.Text(card.Description, UiTheme.FontChip);
            description.Name = "Description";
            description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            description.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            description.CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);
            root.AddChild(Rule());
            root.AddChild(description);
        }

        if (card.Rows.Count > 0)
        {
            root.AddChild(Rule());
            var rows = new VBoxContainer { Name = "Rows", MouseFilter = Control.MouseFilterEnum.Ignore };
            rows.AddThemeConstantOverride("separation", UiTheme.PxI(3));
            foreach (var row in card.Rows)
                rows.AddChild(Row(row));
            root.AddChild(rows);
        }

        if (notes is { Count: > 0 })
        {
            root.AddChild(Rule());
            foreach (var note in notes)
            {
                var label = UiKit.Text(note.Text, UiTheme.FontChip, note.Colour ?? UiTheme.TextDim);
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                label.CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);
                root.AddChild(label);
            }
        }
        return root;
    }

    /// <summary>The card as plain text (the placed-part info's text, read by the harness).</summary>
    public static string PlainText(PartInfoCard card, IReadOnlyList<Note>? notes = null)
    {
        var lines = new List<string> { card.Title };
        if (!string.IsNullOrWhiteSpace(card.Origin))
            lines.Add(card.Origin);
        if (!string.IsNullOrWhiteSpace(card.Description))
            lines.Add(card.Description);
        foreach (var row in card.Rows)
            lines.Add(row.Label.Length == 0 ? row.Value : row.Label + " " + row.Value);
        if (notes is not null)
            foreach (var note in notes)
                lines.Add(note.Text);
        return string.Join("\n", lines);
    }

    private static Control Rule()
    {
        var line = new ColorRect { Color = new Color(UiTheme.Outline.R, UiTheme.Outline.G, UiTheme.Outline.B, 0.3f), CustomMinimumSize = new Vector2(0, Math.Max(1f, UiTheme.Px(1))), MouseFilter = Control.MouseFilterEnum.Ignore };
        line.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return line;
    }

    private static Control Row(PartInfoRow row)
    {
        var box = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        if (row.Label.Length == 0)
        {
            // A plain note inside the facts ("Can act as a relay"): one text over the whole row.
            var note = UiKit.Text(row.Value, UiTheme.FontChip, UiTheme.TextDim);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            note.CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);
            box.AddChild(note);
            return box;
        }
        var label = UiKit.Text(row.Label, UiTheme.FontChip, UiTheme.TextDim);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var value = UiKit.Text(row.Value, UiTheme.FontBody);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        value.CustomMinimumSize = new Vector2(UiTheme.Px(150), 0);
        value.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        value.SizeFlagsStretchRatio = 1.4f;
        value.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        box.AddChild(label);
        box.AddChild(value);
        return box;
    }
}
