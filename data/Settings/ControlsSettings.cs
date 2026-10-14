// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// The player's keybinding overrides: action id → key name.
/// </summary>
/// <remarks>
/// <para>
/// Only <b>overrides</b> live here. The list of actions, their display names and their default keys is
/// the catalog's job; a binding that is absent from this collection means "use the default", not
/// "unbound". That keeps a saved file small and, more importantly, keeps it correct across versions:
/// when a future build adds an action, or changes an action's default key, existing players get the
/// new default automatically instead of a stale entry pinning the old one.
/// </para>
/// <para>
/// Key names are opaque strings here on purpose. The authoritative set of names is
/// <c>UnityEngine.InputSystem.Key</c>, and this assembly has no UnityEngine reference (ADR-002), so it
/// cannot validate them — a name is stored as the Unity side spelled it and parsed back there with
/// <c>Enum.TryParse&lt;Key&gt;</c>. The consequence is that a hand-edited file can contain a key name
/// that does not exist. Rejecting that and falling back to the action's default is the Unity side's
/// responsibility; silently binding an action to nothing would be worse than ignoring the bad entry.
/// </para>
/// <para>
/// Mouse buttons and scroll axes are deliberately not representable: plan 032d phase 1 remaps keyboard
/// keys only. A future phase that adds them should widen the value type rather than overload this one.
/// </para>
/// </remarks>
public sealed class ControlsSettings
{
    private readonly Dictionary<string, string> _bindings;

    /// <summary>No overrides: every action uses its catalog default.</summary>
    public static ControlsSettings Empty { get; } = new();

    public ControlsSettings()
        : this(null)
    {
    }

    private ControlsSettings(Dictionary<string, string>? bindings)
    {
        _bindings = bindings ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Creates settings from an existing map of overrides, copying it. Used when loading from disk.
    /// Null, empty and whitespace-only keys or values are dropped rather than stored, so a damaged
    /// file cannot install a binding that resolves to nothing.
    /// </summary>
    public static ControlsSettings FromBindings(IReadOnlyDictionary<string, string>? bindings)
    {
        if (bindings == null || bindings.Count == 0)
            return Empty;

        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in bindings)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
                continue;
            copy[pair.Key.Trim()] = pair.Value.Trim();
        }

        return copy.Count == 0 ? Empty : new ControlsSettings(copy);
    }

    /// <summary>The overrides as a read-only map. Absent action id means "use the default".</summary>
    public IReadOnlyDictionary<string, string> Bindings => _bindings;

    /// <summary>How many actions the player has overridden.</summary>
    public int Count => _bindings.Count;

    /// <summary>True when nothing is overridden and every action falls back to its default.</summary>
    public bool IsEmpty => _bindings.Count == 0;

    /// <summary>Look up an override. Returns false when the action uses its catalog default.</summary>
    public bool TryGetKeyName(string actionId, out string keyName)
    {
        if (string.IsNullOrWhiteSpace(actionId))
        {
            keyName = string.Empty;
            return false;
        }

        return _bindings.TryGetValue(actionId, out keyName!);
    }

    /// <summary>True when this action has been remapped away from its default.</summary>
    public bool IsRemapped(string actionId) => TryGetKeyName(actionId, out _);

    /// <summary>A copy with one action rebound. The original is unchanged.</summary>
    public ControlsSettings WithBinding(string actionId, string keyName)
    {
        Guard.ThrowIfNullOrWhiteSpace(actionId);
        Guard.ThrowIfNullOrWhiteSpace(keyName);

        var copy = new Dictionary<string, string>(_bindings, StringComparer.Ordinal)
        {
            [actionId.Trim()] = keyName.Trim()
        };
        return new ControlsSettings(copy);
    }

    /// <summary>
    /// A copy with one action restored to its default, by dropping its override. The original is
    /// unchanged. Dropping an action that was not overridden returns an equivalent empty-ish copy
    /// rather than throwing.
    /// </summary>
    public ControlsSettings WithoutBinding(string actionId)
    {
        Guard.ThrowIfNullOrWhiteSpace(actionId);

        var trimmed = actionId.Trim();
        if (!_bindings.ContainsKey(trimmed))
            return this;

        var copy = new Dictionary<string, string>(_bindings, StringComparer.Ordinal);
        copy.Remove(trimmed);
        return copy.Count == 0 ? Empty : new ControlsSettings(copy);
    }

    /// <summary>Discard every override, returning to catalog defaults throughout.</summary>
    public ControlsSettings ResetToDefaults() => Empty;
}
