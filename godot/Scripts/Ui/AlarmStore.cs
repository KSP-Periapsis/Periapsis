// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Alarms;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The alarm clock of the current game (plan 1391) and where it is written (<c>alarms.cfg</c> in the game's folder, the original's <c>AlarmClockScenario</c> node). Static, like
/// <see cref="MessageStore"/>: the flight's tool rail, the tracking station and the session use the one clock. The boot node calls <see cref="Use"/> when a game starts and gives <see cref="Clock"/> to its
/// session (<c>UseAlarmClock</c>); every change is written at once. A run that belongs to no game keeps the clock in memory.
/// </summary>
public static class AlarmStore
{
    private static GameFolder? _folder;
    private static string? _slug;

    /// <summary>The clock in force.</summary>
    public static AlarmClock Clock { get; } = new();

    static AlarmStore() => Clock.Changed += Save;

    /// <summary>Starts using a game's clock (read from its folder). A null folder or slug: an empty clock that is not written anywhere.</summary>
    public static void Use(GameFolder? folder, string? slug)
    {
        _folder = null;
        _slug = null;
        Clock.ReplaceWith(folder is not null && !string.IsNullOrEmpty(slug) ? folder.ReadAlarms(slug) : new AlarmClock());
        _folder = folder;
        _slug = slug;
    }

    /// <summary>Writes the clock into the game's folder (nothing when the run belongs to no game).</summary>
    public static void Save()
    {
        if (_folder is not null && !string.IsNullOrEmpty(_slug))
            _folder.WriteAlarms(_slug!, Clock);
    }
}
