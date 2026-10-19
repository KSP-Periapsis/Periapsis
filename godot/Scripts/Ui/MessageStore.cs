// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Messages;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The message log of the current game (plan 364) and where it is written (<c>messages.cfg</c> in the game's folder). Static, like <see cref="WindowLayoutStore"/>, because the flight's
/// tool rail, the space centre and the session all use the one log. The flight node calls <see cref="Use"/> when it starts and gives <see cref="Log"/> to its session
/// (<c>UseMessageLog</c>); every change is written at once, so a quit, a crash or a quickload never loses a message. A run that belongs to no game keeps the log in memory.
/// </summary>
public static class MessageStore
{
    private static GameFolder? _folder;
    private static string? _slug;

    /// <summary>The log in force.</summary>
    public static MessageLog Log { get; } = new();

    static MessageStore() => Log.Changed += Save;

    /// <summary>Starts using a game's log (read from its folder). A null folder or slug: an empty log that is not written anywhere.</summary>
    public static void Use(GameFolder? folder, string? slug)
    {
        _folder = null;
        _slug = null;
        Log.ReplaceWith(folder is not null && !string.IsNullOrEmpty(slug) ? folder.ReadMessages(slug) : new MessageLog());
        _folder = folder;
        _slug = slug;
    }

    /// <summary>Writes the log into the game's folder (nothing when the run belongs to no game).</summary>
    public static void Save()
    {
        if (_folder is not null && !string.IsNullOrEmpty(_slug))
            _folder.WriteMessages(_slug!, Log);
    }
}
