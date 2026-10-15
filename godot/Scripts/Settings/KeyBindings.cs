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
                _keys[action.Id] = found;
        }
    }

    /// <summary>The key of an action. <see cref="Key.None"/> for an id that is not in the catalogue.</summary>
    public Key Resolve(string actionId) => _keys.TryGetValue(actionId, out var key) ? key : Key.None;
}
