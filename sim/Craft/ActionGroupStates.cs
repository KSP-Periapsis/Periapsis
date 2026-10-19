// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Craft;

/// <summary>
/// A vessel's state of the seventeen action groups (plan 375): on or off and the time of the last change, each. Immutable and equal by
/// value. In a save it is the original's <c>ACTIONGROUPS</c> node, 17 lines <c>Name = &lt;bool&gt;, &lt;time&gt;</c> in
/// <see cref="ActionGroups.All"/> order (938 vessels of the install's saves carry it filled, 259 empty).
/// </summary>
public sealed class ActionGroupStates : IEquatable<ActionGroupStates>
{
    /// <summary>The node's name in a vessel.</summary>
    public const string NodeName = "ACTIONGROUPS";

    /// <summary>Every group off, time zero.</summary>
    public static readonly ActionGroupStates AllOff = new(new bool[17], new double[17]);

    private readonly bool[] _on;
    private readonly double[] _time;

    private ActionGroupStates(bool[] on, double[] time)
    {
        _on = on;
        _time = time;
    }

    /// <summary>Whether a single group is on.</summary>
    public bool IsOn(ActionGroupFlags group)
    {
        var i = ActionGroups.IndexOf(group);
        return i >= 0 && _on[i];
    }

    /// <summary>The time a single group last changed (seconds of universal time), 0 when never.</summary>
    public double TimeOf(ActionGroupFlags group)
    {
        var i = ActionGroups.IndexOf(group);
        return i >= 0 ? _time[i] : 0;
    }

    /// <summary>A copy with <paramref name="group"/> set to <paramref name="on"/> at <paramref name="time"/>.</summary>
    public ActionGroupStates With(ActionGroupFlags group, bool on, double time)
    {
        var i = ActionGroups.IndexOf(group);
        if (i < 0)
            return this;
        var o = (bool[])_on.Clone();
        var t = (double[])_time.Clone();
        o[i] = on;
        t[i] = time;
        return new ActionGroupStates(o, t);
    }

    /// <summary>True when every group is off and no time was recorded.</summary>
    public bool IsEmpty => !_on.Any(x => x) && _time.All(x => x == 0);

    /// <inheritdoc />
    public bool Equals(ActionGroupStates? other)
    {
        if (other is null)
            return false;
        for (var i = 0; i < 17; i++)
            if (_on[i] != other._on[i] || System.Math.Abs(_time[i] - other._time[i]) > 1e-9)
                return false;
        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ActionGroupStates);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_on.Count(x => x), _time.Sum());

    /// <summary>The save node: one <c>Name = True, 12.5</c> pair per group.</summary>
    public ConfigNode ToNode()
    {
        var node = new ConfigNode(NodeName);
        for (var i = 0; i < 17; i++)
            node.Add(new ConfigPair(ActionGroups.All[i].ToString(),
                (_on[i] ? "True" : "False") + ", " + _time[i].ToString("R", CultureInfo.InvariantCulture)));
        return node;
    }

    /// <summary>Read a save's <c>ACTIONGROUPS</c> node; null for an empty node (259 of the install's vessels) or one with no known line.</summary>
    public static ActionGroupStates? FromNode(ConfigNode node)
    {
        var on = new bool[17];
        var time = new double[17];
        var any = false;
        foreach (var pair in node.Pairs)
        {
            var i = -1;
            for (var k = 0; k < 17; k++)
                if (string.Equals(ActionGroups.All[k].ToString(), pair.Key.Trim(), StringComparison.Ordinal))
                    i = k;
            if (i < 0)
                continue;
            var parts = pair.Value.Split(',');
            on[i] = parts.Length > 0 && string.Equals(parts[0].Trim(), "True", StringComparison.OrdinalIgnoreCase);
            if (parts.Length > 1 && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                time[i] = t;
            any = true;
        }
        return any ? new ActionGroupStates(on, time) : null;
    }
}
