// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Which action of which module (plan 375): the module's name, its position among the part's modules of that name, and the action's
/// name. Both names are the original's ids, byte-match literals.
/// </summary>
public readonly record struct ActionKey(string Module, int Ordinal, string Action)
{
    /// <inheritdoc />
    public override string ToString() => Module + "#" + Ordinal.ToString(CultureInfo.InvariantCulture) + "." + Action;
}

/// <summary>
/// One part's action-group assignments as <i>overrides</i> over the defaults of <see cref="ActionCatalogue"/> (plan 375): an action
/// absent here has its default groups; one present holds exactly the stated set, so removing a default is a stored
/// <see cref="ActionGroupFlags.None"/>. Immutable, equal by value. Actions the catalogue does not offer are kept here verbatim.
/// </summary>
public sealed class ActionAssignments : IEquatable<ActionAssignments>
{
    /// <summary>No override.</summary>
    public static readonly ActionAssignments Empty = new(new Dictionary<ActionKey, ActionGroupFlags>());

    private readonly Dictionary<ActionKey, ActionGroupFlags> _map;

    private ActionAssignments(Dictionary<ActionKey, ActionGroupFlags> map) => _map = map;

    /// <summary>The overrides.</summary>
    public IReadOnlyDictionary<ActionKey, ActionGroupFlags> Overrides => _map;

    /// <summary>True when nothing is overridden.</summary>
    public bool IsEmpty => _map.Count == 0;

    /// <summary>The stated groups, else <paramref name="fallback"/>.</summary>
    public ActionGroupFlags GetOr(ActionKey key, ActionGroupFlags fallback) => _map.TryGetValue(key, out var f) ? f : fallback;

    /// <summary>A copy with <paramref name="key"/> holding <paramref name="flags"/>. When <paramref name="flags"/> equals <paramref name="defaultFlags"/> the override is dropped.</summary>
    public ActionAssignments With(ActionKey key, ActionGroupFlags flags, ActionGroupFlags defaultFlags)
    {
        var map = new Dictionary<ActionKey, ActionGroupFlags>(_map);
        if (flags == defaultFlags)
            map.Remove(key);
        else
            map[key] = flags;
        return map.Count == 0 ? Empty : new ActionAssignments(map);
    }

    /// <summary>A copy built from <paramref name="map"/>.</summary>
    public static ActionAssignments From(IEnumerable<KeyValuePair<ActionKey, ActionGroupFlags>> map)
    {
        var d = new Dictionary<ActionKey, ActionGroupFlags>();
        foreach (var kv in map)
            d[kv.Key] = kv.Value;
        return d.Count == 0 ? Empty : new ActionAssignments(d);
    }

    /// <inheritdoc />
    public bool Equals(ActionAssignments? other)
    {
        if (other is null || other._map.Count != _map.Count)
            return false;
        foreach (var kv in _map)
            if (!other._map.TryGetValue(kv.Key, out var v) || v != kv.Value)
                return false;
        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ActionAssignments);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var h = _map.Count;
        foreach (var kv in _map)
            h ^= HashCode.Combine(kv.Key, kv.Value);
        return h;
    }

    /// <summary>
    /// The save's text form (plan 375): <c>Module#0.Action=Custom01, Custom02</c> entries joined by a semicolon, in a stable order.
    /// The caller escapes the whole string (<c>DockedNamesCodec</c>).
    /// </summary>
    public string Format()
    {
        var sb = new StringBuilder();
        foreach (var kv in _map.OrderBy(k => k.Key.Module, StringComparer.Ordinal).ThenBy(k => k.Key.Ordinal).ThenBy(k => k.Key.Action, StringComparer.Ordinal))
        {
            if (sb.Length > 0)
                sb.Append(';');
            sb.Append(kv.Key).Append('=').Append(ActionGroups.Format(kv.Value));
        }
        return sb.ToString();
    }

    /// <summary>Parse <see cref="Format"/>'s text; a malformed entry is skipped. Null for an empty result.</summary>
    public static ActionAssignments? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        var d = new Dictionary<ActionKey, ActionGroupFlags>();
        foreach (var entry in text.Split(';'))
        {
            var eq = entry.IndexOf('=');
            if (eq <= 0)
                continue;
            var left = entry.Substring(0, eq);
            var hash = left.IndexOf('#');
            var dot = hash < 0 ? -1 : left.IndexOf('.', hash);
            if (hash <= 0 || dot < 0 || !int.TryParse(left.AsSpan(hash + 1, dot - hash - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal))
                continue;
            d[new ActionKey(left.Substring(0, hash), ordinal, left.Substring(dot + 1))] = ActionGroups.Parse(entry.Substring(eq + 1));
        }
        return d.Count == 0 ? null : new ActionAssignments(d);
    }
}
