// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// The engine-neutral key names a binding is stored under (plan 273). The names are the ones the settings file has always held (the Unity head's
/// input-system key names: <c>W</c>, <c>LeftShift</c>, <c>Digit0</c>, <c>NumpadPeriod</c>); each head maps them to its own key type, and a name this
/// catalogue does not list is one no head can promise to read. The catalogue is the keyboard keys a player can sensibly bind: no mouse buttons
/// (<see cref="ControlsSettings"/>), no media keys.
/// </summary>
public static class KeyNameCatalog
{
    /// <summary>The key a rebinding never takes: it cancels the rebinding itself (<see cref="InputActionCatalog.ReasonEscapeProtocol"/>).</summary>
    public const string Escape = "Escape";

    private static readonly string[] Names = BuildNames();
    private static readonly HashSet<string> NameSet = new(Names, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every neutral key name: letters, digits, function keys, editing and navigation keys, punctuation, modifiers and the numeric pad.</summary>
    public static IReadOnlyList<string> All => Names;

    /// <summary>True when <paramref name="name"/> is one of <see cref="All"/> (case-insensitive).</summary>
    public static bool IsKnown(string? name) => !string.IsNullOrWhiteSpace(name) && NameSet.Contains(name!.Trim());

    /// <summary>The catalogue's own spelling of a known name (<c>leftshift</c> gives <c>LeftShift</c>), or null for an unknown one.</summary>
    public static string? Canonical(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var trimmed = name!.Trim();
        foreach (var candidate in Names)
        {
            if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    /// <summary>True for the modifier keys (a binding may use one, but while capturing a key press of anything else wins when both are down).</summary>
    public static bool IsModifier(string? name) =>
        name is "LeftShift" or "RightShift" or "LeftCtrl" or "RightCtrl" or "LeftAlt" or "RightAlt";

    private static string[] BuildNames()
    {
        var list = new List<string>();
        for (var c = 'A'; c <= 'Z'; c++)
            list.Add(c.ToString());
        for (var d = 0; d <= 9; d++)
            list.Add("Digit" + d);
        for (var f = 1; f <= 12; f++)
            list.Add("F" + f);
        list.AddRange(new[]
        {
            "Space", "Enter", "Tab", "Backspace", "Escape", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
            "UpArrow", "DownArrow", "LeftArrow", "RightArrow",
            "Comma", "Period", "Slash", "Backslash", "Semicolon", "Quote", "Minus", "Equals", "Backquote", "LeftBracket", "RightBracket",
            "LeftShift", "RightShift", "LeftCtrl", "RightCtrl", "LeftAlt", "RightAlt",
        });
        for (var n = 0; n <= 9; n++)
            list.Add("Numpad" + n);
        list.AddRange(new[] { "NumpadPeriod", "NumpadDivide", "NumpadMultiply", "NumpadMinus", "NumpadPlus", "NumpadEnter" });
        return list.ToArray();
    }
}
