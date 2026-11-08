// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>Plan 1391: what the head does when an alarm of the alarm clock fires, in the flight, the space centre and the tracking station alike.</summary>
public partial class Boot
{
    /// <summary>How many alarms have fired since the game started (harness).</summary>
    public int AlarmsFired { get; private set; }

    /// <summary>The title of the last alarm that fired (harness), or null.</summary>
    public string? LastAlarmTitle { get; private set; }

    /// <summary>
    /// Takes the alarms the session fired this step: plays the alarm sound (the clock's sound name, repeated as often as its settings say, once however many fired together) when any of them asks for it, and
    /// opens the alarm window so the Switch and Dismiss buttons are at hand (the message and its toast were posted by the session). The warp itself was put back to 1x by the caller.
    /// </summary>
    private void HandleFiredAlarms()
    {
        if (_session is null)
            return;
        var fired = _session.TakeFiredAlarms();
        if (fired.Count == 0)
            return;
        AlarmsFired += fired.Count;
        LastAlarmTitle = fired[^1].Title;
        var settings = _session.Alarms.Settings;
        var sound = false;
        foreach (var alarm in fired)
            sound |= alarm.ActionSound;
        if (sound && settings.SoundRepeats > 0)
            _sound?.PlayAlarm(settings.SoundName, settings.SoundRepeats);
        if (_trackingActive && _tracking is not null)
            _tracking.View.ShowAlarmClock();
        else if (_hubActive)
            _hub?.View.ToggleAlarms(true);
        else
            _hud?.ShowAlarmClock();
    }
}
