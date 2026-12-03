// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead;

/// <summary>
/// The keys the head's input reads (plan 273): every action of the shared <see cref="InputActionCatalog"/> resolved to a Godot <see cref="Key"/> through the
/// player's overrides in <see cref="ControlsSettings"/> (else the catalogue's default) and <see cref="KeyMap"/>. Built once from a settings snapshot;
/// <see cref="SettingsService"/> raises <c>Changed</c> and the owners build a new one, so no input code ever holds a key name.
/// </summary>
public sealed class KeyBindings
{
    private readonly Dictionary<string, Key> _keys = new();

    /// <summary>The bindings of a controls category (null means every default).</summary>
    public KeyBindings(ControlsSettings? controls)
    {
        foreach (var action in InputActionCatalog.All)
        {
            var name = ControlsRules.EffectiveKeyName(controls, action.Id);
            // A name no Godot key stands for (a hand-edited file) falls back to the action's default rather than leaving it unbound.
            var key = KeyMap.ToGodot(name) ?? KeyMap.ToGodot(action.DefaultKeyName);
            if (key is { } found)
            {
                _keys[action.Id] = found;
                _names[action.Id] = KeyNameCatalog.Canonical(name) ?? action.DefaultKeyName;
            }
        }
    }

    private readonly Dictionary<string, string> _names = new();

    /// <summary>
    /// Plan 2119: the neutral key name an action is on now (<c>Tab</c>, <c>Digit1</c>), or null for an id that is not in the catalogue. The head compares it with the
    /// keys a mod reads (<c>ExternalInputRules</c>) and sends the editor rotation actions' names to the mod's key bindings.
    /// </summary>
    public string? NameOf(string actionId) => _names.TryGetValue(actionId, out var name) ? name : null;

    /// <summary>The key of an action. <see cref="Key.None"/> for an id that is not in the catalogue.</summary>
    public Key Resolve(string actionId) => _keys.TryGetValue(actionId, out var key) ? key : Key.None;

    /// <summary>
    /// True while the action's key is held (plan 323). Bindings are key POSITIONS (the names of <see cref="KeyNameCatalog"/> are US-layout positions), so this reads
    /// the physical key: <c>;</c>, <c>/</c> and <c>[</c> are not single keys on a Nordic layout but their positions are.
    /// </summary>
    public bool IsHeld(string actionId) => Resolve(actionId) is var key && key != Key.None && !TextInputHasFocus() && Input.IsPhysicalKeyPressed(key);

    /// <summary>
    /// Plan 762: true while a LineEdit or TextEdit has the keyboard. The flight, EVA and map keys are polled (not events), so a typed W or space reached the
    /// controls as well as the field; every polled binding goes through <see cref="IsHeld"/>, so the guard is here once.
    /// </summary>
    public static bool TextInputHasFocus() => (Engine.GetMainLoop() as SceneTree)?.Root.GuiGetFocusOwner() is LineEdit or TextEdit;

    /// <summary>True when <paramref name="e"/> is a press of the action's key, by the physical key (plan 323); an event with no physical key falls back to its layout key.</summary>
    public bool Matches(string actionId, InputEventKey e)
    {
        var key = Resolve(actionId);
        if (key == Key.None)
            return false;
        return e.PhysicalKeycode != Key.None ? e.PhysicalKeycode == key : e.Keycode == key;
    }

    /// <summary>The label of the action's key on the player's own layout (the physical position's cap: <c>Ö</c> where the US layout has <c>;</c>), for a prompt. Falls back to the neutral key's name.</summary>
    public string Label(string actionId)
    {
        var key = Resolve(actionId);
        if (key == Key.None)
            return "";
        var label = DisplayServer.KeyboardGetLabelFromPhysical(key);
        return label == Key.None ? OS.GetKeycodeString(key) : OS.GetKeycodeString(label);
    }
}
