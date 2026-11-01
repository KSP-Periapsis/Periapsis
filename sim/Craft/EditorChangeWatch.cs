// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1270: notices that a stamped value (the editor's crew assignment <c>Version</c>) changed since it was last looked at, so a crew choice alone counts as an unsaved
/// editor change for the periodic autosave.
/// </summary>
public sealed class EditorChangeWatch
{
    private int _seen = int.MinValue;

    /// <summary>True when <paramref name="stamp"/> differs from the one seen last (the first look after creation counts as a change).</summary>
    public bool Changed(int stamp)
    {
        if (stamp == _seen)
            return false;
        _seen = stamp;
        return true;
    }
}
