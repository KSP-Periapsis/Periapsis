// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 1459: a docking port that latches or lets go makes a sound; the session records the event and the head plays it (<see cref="DockingSoundRules"/>).</summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Queue<DockingSoundEvent> _dockingSounds = new();

    /// <summary>The most events kept waiting for the head (a run with no audio never takes them).</summary>
    private const int MaxPendingDockingSounds = 8;

    /// <summary>How many ports have latched since the session began (harness).</summary>
    public int DockLatchCount { get; private set; }

    /// <summary>How many docked joints have been cut at a port since the session began (harness).</summary>
    public int UndockCount { get; private set; }

    private void NoteDockingSound(DockingSoundKind kind, string? portPartId)
    {
        if (kind == DockingSoundKind.Latch)
            DockLatchCount++;
        else
            UndockCount++;
        if (_dockingSounds.Count >= MaxPendingDockingSounds)
            _dockingSounds.Dequeue();
        _dockingSounds.Enqueue(new DockingSoundEvent(kind, portPartId));
    }

    /// <summary>The docking sounds since the last call, oldest first; the queue is emptied.</summary>
    public IReadOnlyList<DockingSoundEvent> TakeDockingSounds()
    {
        if (_dockingSounds.Count == 0)
            return System.Array.Empty<DockingSoundEvent>();
        var list = new List<DockingSoundEvent>(_dockingSounds);
        _dockingSounds.Clear();
        return list;
    }
}
