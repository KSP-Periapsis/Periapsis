// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>A vessel's connected state changed (commnet step 05): the event contracts and the flight messages read.</summary>
/// <param name="NodeId">The node id in the solution.</param>
/// <param name="Name">The vessel's name.</param>
/// <param name="Connected">The new state: true when a home connection came (back), false when it was lost.</param>
public readonly record struct ConnectionChange(string NodeId, string Name, bool Connected);

/// <summary>
/// Turns the raw connected flag of each solve into a stable one (commnet step 05): a vessel's state flips only after the new value held for <c>holdSolves</c> solves in a row, so a vessel at
/// the edge of its range, or one grazing the limb, does not flicker between locked and free (and does not post a message every second). The first solve that sees a vessel sets its state
/// without an event. A vessel that is not a node (no active antenna) is unknown and reads as not connected. The memory is the state of one game: <see cref="Clear"/> on a revert or a load.
/// </summary>
public sealed class ConnectionWatcher
{
    private sealed class Entry
    {
        public bool Stable;
        public int Differing;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly List<string> _gone = new();

    /// <summary>True when the vessel has a stable home connection; false for a vessel that is not connected or not known.</summary>
    public bool IsConnected(string nodeId) => _entries.TryGetValue(nodeId, out var e) && e.Stable;

    /// <summary>Forgets every vessel.</summary>
    public void Clear() => _entries.Clear();

    /// <summary>Takes one solve: returns the states that flipped (empty most of the time).</summary>
    public IReadOnlyList<ConnectionChange> Update(CommNetSolution solution, int holdSolves)
    {
        var changes = new List<ConnectionChange>();
        var hold = System.Math.Max(1, holdSolves);
        _gone.Clear();
        foreach (var id in _entries.Keys)
        {
            if (solution.Of(id) is null)
                _gone.Add(id);
        }
        foreach (var id in _gone)
            _entries.Remove(id);
        foreach (var connection in solution.Connections)
        {
            if (!_entries.TryGetValue(connection.NodeId, out var entry))
            {
                _entries[connection.NodeId] = new Entry { Stable = connection.Connected };
                continue;
            }
            if (connection.Connected == entry.Stable)
            {
                entry.Differing = 0;
                continue;
            }
            if (++entry.Differing < hold)
                continue;
            entry.Stable = connection.Connected;
            entry.Differing = 0;
            changes.Add(new ConnectionChange(connection.NodeId, solution.NameOf(connection.NodeId), connection.Connected));
        }
        return changes;
    }
}
