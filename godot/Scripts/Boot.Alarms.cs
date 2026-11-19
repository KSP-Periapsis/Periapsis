// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.GodotHead.Mods;
using Periapsis.Mod.AlarmClock.Head;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1808 pass A: the head's side of the mods' requests. The head no longer knows what an alarm is: it drains the session's request queue through the generic
/// dispatch (<see cref="ModUi.Dispatch"/>), which hands each mod's requests to that mod's head, and it opens a mod's tool on the screen the player is on. The alarm
/// clock's own handling (the sound, the window, the counts) lives in its head (<c>mods/AlarmClock/Head</c>, <see cref="AlarmClockHead"/>).
/// </summary>
public partial class Boot
{
    /// <summary>The alarm clock's head, or null when it is not installed (the harness reads its counts through the forwarders below).</summary>
    private AlarmClockHead? AlarmHead => ModUi.Heads.OfType<AlarmClockHead>().FirstOrDefault();

    /// <summary>How many alarms have fired since the game started (harness; forwarded from the alarm clock's head).</summary>
    public int AlarmsFired => AlarmHead?.AlarmsFired ?? 0;

    /// <summary>The title of the last alarm that fired (harness; forwarded from the alarm clock's head), or null.</summary>
    public string? LastAlarmTitle => AlarmHead?.LastAlarmTitle;

    /// <summary>How many times the alarm sound was started (harness; forwarded from the alarm clock's head, each repeat counts).</summary>
    public int AlarmSoundsStarted => AlarmHead?.AlarmSoundsStarted ?? 0;

    /// <summary>The host the mods' heads are handed while they handle requests; made once, on first use.</summary>
    private BootModUiHost? _modUiHost;

    /// <summary>
    /// Hands the session's posted requests to the mods' heads (the generic dispatch, plan 1808). Called after each step of the session that ran ticks, in the flight and
    /// the space centre alike, so a fired alarm is shown in the frame it fired. Does nothing without a session.
    /// </summary>
    private void DispatchModRequests()
    {
        // Step 1: no session, no requests to drain (the menus and the editor have none).
        if (_session is null)
            return;
        // Step 2: the host is the head's one object for the mods; it is made on the first request and kept (no allocation per frame).
        _modUiHost ??= new BootModUiHost(this);
        // Step 3: the dispatch takes the requests and hands each mod's own to its head.
        ModUi.Dispatch(_modUiHost);
    }

    /// <summary>
    /// Opens a mod's tool (by its key, <c>&lt;mod&gt;/&lt;tool&gt;</c>) on the screen the player is on: the tracking station if it is shown, else the space centre's
    /// hub, else the flight. A tool the screen does not show is ignored.
    /// </summary>
    /// <param name="toolKey">The tool's key (<see cref="ModToolContribution.Key"/>).</param>
    private void OpenModTool(string toolKey)
    {
        if (_trackingActive && _tracking is not null)
            _tracking.View.OpenModTool(toolKey);
        else if (_hubActive)
            _hub?.View.OpenModTool(toolKey);
        else
            _hud?.OpenModTool(toolKey);
    }

    /// <summary>
    /// The head's implementation of <see cref="IModUiHost"/>: it gives a mod's head the session, the flight sound (when the scene has one) and the way to open a
    /// tool on the current screen. It holds the <see cref="Boot"/> and reads its state at each call, so the screen the player is on is always the current one.
    /// </summary>
    private sealed class BootModUiHost : IModUiHost
    {
        /// <summary>The boot whose screens and session this host forwards to.</summary>
        private readonly Boot _boot;

        /// <summary>Makes the host for one boot.</summary>
        public BootModUiHost(Boot boot) => _boot = boot;

        /// <summary>The flight session the requests came from (the boot's session; the dispatch is never called without one).</summary>
        public DemoFreePlaySession Session => _boot._session!;

        /// <summary>The flight sound, which plays a mod's sound through the hook it implements; null when the scene has no flight sound.</summary>
        public IModSoundHost? Sound => _boot._sound;

        /// <summary>Opens the tool's window on the screen the player is on (see <see cref="OpenModTool"/>).</summary>
        public void OpenTool(string toolKey) => _boot.OpenModTool(toolKey);
    }
}
