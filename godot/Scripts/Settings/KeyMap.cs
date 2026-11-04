// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead;

/// <summary>
/// The Godot head's side of the engine-neutral key names (plan 273): <see cref="KeyNameCatalog"/> names to Godot's <see cref="Key"/> and back. The file
/// stores the neutral names, so a key rebound here is read by the Unity head, and the other way round. Godot has one key for both Shift (and Ctrl, Alt)
/// keys, so <c>LeftShift</c> and <c>RightShift</c> read the same held key; a pressed event's <see cref="InputEventKey.Location"/> tells which side
/// a captured modifier was.
/// </summary>
public static class KeyMap
{
    private static readonly Dictionary<string, Key> ToGodotMap = Build();
    private static readonly Dictionary<Key, string> ToNeutralMap = BuildReverse();

    /// <summary>The Godot key of a neutral name (case-insensitive), or null when the name has no Godot key.</summary>
    public static Key? ToGodot(string? neutralName)
    {
        var canonical = KeyNameCatalog.Canonical(neutralName);
        return canonical is not null && ToGodotMap.TryGetValue(canonical, out var key) ? key : null;
    }

    /// <summary>The neutral name a Godot key is stored as (the left one for the modifiers), or null for a key the catalogue does not list.</summary>
    public static string? ToNeutral(Key key) => ToNeutralMap.TryGetValue(key, out var name) ? name : null;

    /// <summary>
    /// The neutral name of a captured key event: the physical key when the layout key is unknown, and the side of a modifier from the event's location.
    /// Null for a key the catalogue does not list.
    /// </summary>
    public static string? NeutralNameOf(InputEventKey e)
    {
        // Plan 323: a binding is a key position, so the physical key is what is stored (a Nordic ";" is the key at the US position of Semicolon, whatever it types).
        var key = e.PhysicalKeycode != Key.None ? e.PhysicalKeycode : e.Keycode;
        var name = ToNeutral(key);
        if (name is null)
            return null;
        if (e.Location == KeyLocation.Right)
        {
            return name switch
            {
                "LeftShift" => "RightShift",
                "LeftCtrl" => "RightCtrl",
                "LeftAlt" => "RightAlt",
                _ => name,
            };
        }
        return name;
    }

    /// <summary>A key's name as the settings screen shows it: the neutral name split into words (<c>LeftShift</c> is <c>Left Shift</c>).</summary>
    public static string Display(string neutralName)
    {
        var text = neutralName;
        if (text.StartsWith("Digit", StringComparison.Ordinal) && text.Length == 6)
            return text.Substring(5);
        if (text.StartsWith("Numpad", StringComparison.Ordinal) && text.Length > 6)
            return Txt.Get("#PERI_key_num_x", text.Substring(6));
        switch (text)
        {
            case "Space": return Txt.Get("#PERI_key_space");
            case "Enter": return Txt.Get("#PERI_key_enter");
            case "Backspace": return Txt.Get("#PERI_key_backspace");
            case "Escape": return Txt.Get("#PERI_key_escape");
            case "Insert": return Txt.Get("#PERI_key_insert");
            case "Delete": return Txt.Get("#PERI_key_delete");
            case "PageUp": return Txt.Get("#PERI_key_page_up");
            case "PageDown": return Txt.Get("#PERI_key_page_down");
            case "UpArrow": return Txt.Get("#PERI_key_up_arrow");
            case "DownArrow": return Txt.Get("#PERI_key_down_arrow");
            case "LeftArrow": return Txt.Get("#PERI_key_left_arrow");
            case "RightArrow": return Txt.Get("#PERI_key_right_arrow");
            case "LeftShift": return Txt.Get("#PERI_key_left_shift");
            case "RightShift": return Txt.Get("#PERI_key_right_shift");
            case "LeftCtrl": return Txt.Get("#PERI_key_left_ctrl");
            case "RightCtrl": return Txt.Get("#PERI_key_right_ctrl");
            case "LeftAlt": return Txt.Get("#PERI_key_left_alt");
            case "RightAlt": return Txt.Get("#PERI_key_right_alt");
        }
        var chars = new List<char>();
        for (var i = 0; i < text.Length; i++)
        {
            if (i > 0 && char.IsUpper(text[i]) && !char.IsUpper(text[i - 1]))
                chars.Add(' ');
            chars.Add(text[i]);
        }
        return new string(chars.ToArray());
    }

    private static Dictionary<string, Key> Build()
    {
        var map = new Dictionary<string, Key>(StringComparer.Ordinal);
        for (var c = 'A'; c <= 'Z'; c++)
            map[c.ToString()] = (Key)((int)Key.A + (c - 'A'));
        for (var d = 0; d <= 9; d++)
        {
            map["Digit" + d] = (Key)((int)Key.Key0 + d);
            map["Numpad" + d] = (Key)((int)Key.Kp0 + d);
        }
        for (var f = 1; f <= 12; f++)
            map["F" + f] = (Key)((int)Key.F1 + (f - 1));
        map["Space"] = Key.Space;
        map["Enter"] = Key.Enter;
        map["Tab"] = Key.Tab;
        map["Backspace"] = Key.Backspace;
        map["Escape"] = Key.Escape;
        map["Insert"] = Key.Insert;
        map["Delete"] = Key.Delete;
        map["Home"] = Key.Home;
        map["End"] = Key.End;
        map["PageUp"] = Key.Pageup;
        map["PageDown"] = Key.Pagedown;
        map["UpArrow"] = Key.Up;
        map["DownArrow"] = Key.Down;
        map["LeftArrow"] = Key.Left;
        map["RightArrow"] = Key.Right;
        map["Comma"] = Key.Comma;
        map["Period"] = Key.Period;
        map["Slash"] = Key.Slash;
        map["Backslash"] = Key.Backslash;
        map["Semicolon"] = Key.Semicolon;
        map["Quote"] = Key.Apostrophe;
        map["Minus"] = Key.Minus;
        map["Equals"] = Key.Equal;
        map["Backquote"] = Key.Quoteleft;
        map["LeftBracket"] = Key.Bracketleft;
        map["RightBracket"] = Key.Bracketright;
        map["LeftShift"] = Key.Shift;
        map["RightShift"] = Key.Shift;
        map["LeftCtrl"] = Key.Ctrl;
        map["RightCtrl"] = Key.Ctrl;
        map["LeftAlt"] = Key.Alt;
        map["RightAlt"] = Key.Alt;
        map["NumpadPeriod"] = Key.KpPeriod;
        map["NumpadDivide"] = Key.KpDivide;
        map["NumpadMultiply"] = Key.KpMultiply;
        map["NumpadMinus"] = Key.KpSubtract;
        map["NumpadPlus"] = Key.KpAdd;
        map["NumpadEnter"] = Key.KpEnter;
        return map;
    }

    private static Dictionary<Key, string> BuildReverse()
    {
        var reverse = new Dictionary<Key, string>();
        // The left modifier is the canonical neutral name of Godot's one key; every other name has its own key.
        foreach (var pair in ToGodotMap)
        {
            if (pair.Key is "RightShift" or "RightCtrl" or "RightAlt")
                continue;
            reverse[pair.Value] = pair.Key;
        }
        return reverse;
    }

    /// <summary>Neutral names of the catalogue that have no Godot key (the harness reports it; it is empty when the two lists agree).</summary>
    public static IReadOnlyList<string> Unmapped()
    {
        var list = new List<string>();
        foreach (var name in KeyNameCatalog.All)
        {
            if (!ToGodotMap.ContainsKey(name))
                list.Add(name);
        }
        return list;
    }
}
