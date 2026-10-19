// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Where the movable windows of the current game are (plan 363): the game's <see cref="WindowLayout"/> and the place it is written to (<c>windows.cfg</c> in the game's folder).
/// Static because every <see cref="DraggablePanel"/>, wherever it is built (flight, editor, debug), reads and writes the same one. The flight node calls <see cref="Use"/> when it
/// starts; a run that belongs to no game keeps the layout in memory only. A panel saves the moment a drag ends, so a save, quit or crash never loses a position.
/// </summary>
public static class WindowLayoutStore
{
    private static GameFolder? _folder;
    private static string? _slug;

    /// <summary>The layout in force.</summary>
    public static WindowLayout Layout { get; private set; } = new();

    /// <summary>Raised when the layout was replaced (a game loaded) or cleared (reset): every panel then re-reads its own place.</summary>
    public static event Action? Changed;

    /// <summary>Starts using a game's layout (read from its folder). A null folder or slug: an empty layout that is not written anywhere.</summary>
    public static void Use(GameFolder? folder, string? slug)
    {
        _folder = folder;
        _slug = slug;
        Layout = folder is not null && !string.IsNullOrEmpty(slug) ? folder.ReadWindowLayout(slug) : new WindowLayout();
        Changed?.Invoke();
    }

    /// <summary>Stores a window's anchor and writes the file.</summary>
    public static void Set(string key, (double X, double Y) anchor)
    {
        Layout.Set(key, anchor.X, anchor.Y);
        Save();
    }

    /// <summary>"Reset window positions": forgets every place, writes the file, and tells the panels to go back to their own default places.</summary>
    public static void ResetAll()
    {
        Layout.Clear();
        Save();
        Changed?.Invoke();
    }

    /// <summary>Writes the layout into the game's folder (nothing when the run belongs to no game).</summary>
    public static void Save()
    {
        if (_folder is not null && !string.IsNullOrEmpty(_slug))
            _folder.WriteWindowLayout(_slug!, Layout);
    }
}
