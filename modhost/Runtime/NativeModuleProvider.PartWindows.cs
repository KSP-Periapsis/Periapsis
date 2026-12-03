// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2125: the game's "a part's window opened" and "closed" events. The original raises <c>GameEvents.onPartActionUICreate</c> when a part's window is made and
/// <c>onPartActionUIDismiss</c> when it goes; a mod adds buttons to another part's window in between (Kerbal Attachment System's person module adds "Attach
/// connector" to a target part for the cable connector the person carries). Our window is built from the part's events every frame it is shown, so a pull of
/// the part's events is the window being shown, and a part not pulled for a few steps has closed. Generic (ADR-019): nothing here names a mod.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>The steps a part's window may go unread before it counts as closed (the window reads every frame; a frame holds one step at most).</summary>
    private const int WindowClosedAfterSteps = 4;

    /// <summary>
    /// The real time a part's window may go unread before it counts as closed (ms). The head reads an open window 5 times a second but the physics runs 30 to 120
    /// steps a second, so steps alone closed a window between two reads and the next read opened it again: <c>onPartActionUICreate</c> fired every few reads and a mod
    /// that adds a button on it added one each time.
    /// </summary>
    private const long WindowClosedAfterMs = 750;

    private readonly Dictionary<Part, long> _shownWindows = new();
    private readonly Dictionary<Part, long> _shownWindowsAtMs = new();
    private long _windowSerial;

    /// <summary>The part's window is being shown now: raises <c>onPartActionUICreate</c> once when it was not shown before.</summary>
    internal void TouchPartWindow(Part part)
    {
        if (part == null)
            return;
        var wasShown = _shownWindows.ContainsKey(part);
        _shownWindows[part] = _windowSerial;
        _shownWindowsAtMs[part] = System.Environment.TickCount64;
        if (!wasShown)
            GameEvents.onPartActionUICreate.Fire(part);
    }

    /// <summary>Raises <c>onPartActionUIDismiss</c> for the windows nobody read for <see cref="WindowClosedAfterSteps"/> steps. Runs once a step.</summary>
    private void ExpirePartWindows()
    {
        _windowSerial++;
        if (_shownWindows.Count == 0)
            return;
        var now = System.Environment.TickCount64;
        foreach (var (part, serial) in _shownWindows.Where(w => w.Key == null
                     || _windowSerial - w.Value > WindowClosedAfterSteps && now - (_shownWindowsAtMs.TryGetValue(w.Key, out var at) ? at : 0) > WindowClosedAfterMs).ToList())
        {
            _shownWindows.Remove(part);
            if (part != null)
                _shownWindowsAtMs.Remove(part);
            if (part != null)
                GameEvents.onPartActionUIDismiss.Fire(part);
        }
    }
}
