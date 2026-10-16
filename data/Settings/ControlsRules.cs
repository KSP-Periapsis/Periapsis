// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>Why a rebinding was or was not applied.</summary>
public enum RebindStatus
{
    /// <summary>The binding changed (an override was stored, or removed because the key is the default).</summary>
    Applied,

    /// <summary>No such action in the catalogue.</summary>
    UnknownAction,

    /// <summary>The action is frozen (<see cref="InputActionDefinition.Remappable"/>).</summary>
    NotRemappable,

    /// <summary>The key is not in the <see cref="KeyNameCatalog"/>.</summary>
    UnknownKey,

    /// <summary>The key is the one that cancels a rebinding (<see cref="KeyNameCatalog.Escape"/>).</summary>
    ReservedKey,
}

/// <summary>The outcome of <see cref="ControlsRules.Rebind"/>.</summary>
/// <param name="Status">Whether the binding changed.</param>
/// <param name="Controls">The settings after the call (the same instance when nothing changed).</param>
/// <param name="Conflict">The other action of the same context that is now on the same key, or null. Reported, not resolved: the binding still applies.</param>
/// <param name="KeyName">The key in the catalogue's own spelling (null when it is unknown).</param>
public sealed record RebindResult(RebindStatus Status, ControlsSettings Controls, InputActionDefinition? Conflict, string? KeyName);

/// <summary>
/// The rules of rebinding a key (plan 273), shared by every head's settings screen: which key an action is on now, what a rebinding may be to,
/// and which other action of the same context it lands on. A key may serve several contexts (<c>G</c> is the landing gear in flight and the shroud toggle
/// in the part viewer), so a conflict is only another action of the <em>same</em> context.
/// </summary>
public static class ControlsRules
{
    /// <summary>The key an action is on: the player's override, else the catalogue's default. Null for an unknown action.</summary>
    public static string? EffectiveKeyName(ControlsSettings? controls, string actionId)
    {
        var definition = InputActionCatalog.Find(actionId);
        if (definition is null)
            return null;
        return controls is not null && controls.TryGetKeyName(actionId, out var overridden) ? overridden : definition.DefaultKeyName;
    }

    /// <summary>
    /// The other action of <paramref name="actionId"/>'s context that is on <paramref name="keyName"/> in <paramref name="controls"/> (the first, in catalogue
    /// order), or null. The action itself is never its own conflict.
    /// </summary>
    public static InputActionDefinition? FindConflict(ControlsSettings? controls, string actionId, string keyName)
    {
        var definition = InputActionCatalog.Find(actionId);
        if (definition is null || string.IsNullOrWhiteSpace(keyName))
            return null;
        foreach (var other in InputActionCatalog.All)
        {
            if (string.Equals(other.Id, actionId, StringComparison.Ordinal) || !InputActionCatalog.AreSimultaneous(definition, other))
                continue;
            var key = EffectiveKeyName(controls, other.Id);
            if (key is not null && string.Equals(key, keyName.Trim(), StringComparison.OrdinalIgnoreCase))
                return other;
        }
        return null;
    }

    /// <summary>
    /// Rebinds <paramref name="actionId"/> to <paramref name="keyName"/>. Refused for an unknown or frozen action, a key outside the
    /// <see cref="KeyNameCatalog"/>, and <see cref="KeyNameCatalog.Escape"/>. Binding an action to its own default key drops the override, so the file
    /// only ever holds real differences. A conflict is reported in the result and does not stop the binding.
    /// </summary>
    public static RebindResult Rebind(ControlsSettings? controls, string actionId, string keyName)
    {
        var current = controls ?? ControlsSettings.Empty;
        var definition = InputActionCatalog.Find(actionId);
        if (definition is null)
            return new RebindResult(RebindStatus.UnknownAction, current, null, null);
        if (!definition.Remappable)
            return new RebindResult(RebindStatus.NotRemappable, current, null, null);
        var canonical = KeyNameCatalog.Canonical(keyName);
        if (canonical is null)
            return new RebindResult(RebindStatus.UnknownKey, current, null, null);
        if (string.Equals(canonical, KeyNameCatalog.Escape, StringComparison.Ordinal))
            return new RebindResult(RebindStatus.ReservedKey, current, null, canonical);

        var updated = string.Equals(canonical, definition.DefaultKeyName, StringComparison.OrdinalIgnoreCase)
            ? current.WithoutBinding(actionId)
            : current.WithBinding(actionId, canonical);
        return new RebindResult(RebindStatus.Applied, updated, FindConflict(updated, actionId, canonical), canonical);
    }

    /// <summary>The line a head shows beside a rebinding that landed on another action's key (null when there is no conflict).</summary>
    public static string? ConflictMessage(RebindResult result, string keyDisplayName) =>
        result.Conflict is null ? null : $"{keyDisplayName} is also bound to {result.Conflict.DisplayName}.";
}
