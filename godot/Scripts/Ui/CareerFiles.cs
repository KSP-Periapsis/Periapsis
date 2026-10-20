// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Career;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The one <see cref="CareerState"/> of the running game and its <c>career.json</c> (plan 402): <see cref="ScienceStore"/> and <see cref="TechStore"/> keep their text in it
/// (plans 406 and 407 first wrote <c>science.cfg</c> and <c>tech.cfg</c>; those are still read when <c>career.json</c> has no text yet). A game whose mode has no science (sandbox) has no
/// state: <see cref="Open"/> returns null and the stores behave as before.
/// </summary>
public static class CareerFiles
{
    private static string? _directory;

    /// <summary>The state in use, or null.</summary>
    public static CareerState? State { get; private set; }

    /// <summary>Loads the game's state when its mode has science (the same instance while the same game stays open; <see cref="Close"/> ends it); null for no game, a sandbox game or a folder that is gone.</summary>
    public static CareerState? Open(GameFolder? folder, string? slug)
    {
        if (folder is null || string.IsNullOrEmpty(slug) || !GameModeRules.HasScience(folder.ReadMode(slug)) || !Directory.Exists(folder.GameDirectoryPath(slug!)))
        {
            Close();
            return null;
        }
        var directory = folder.GameDirectoryPath(slug!);
        // One state per game: the science and tech stores both ask, and the ledger's balance is bound to this instance.
        if (State is null || !string.Equals(_directory, directory, System.StringComparison.Ordinal))
        {
            _directory = directory;
            State = CareerStore.Load(directory);
        }
        return State;
    }

    /// <summary>Forgets the open state (a new flight loads it again).</summary>
    public static void Close()
    {
        State = null;
        _directory = null;
    }

    /// <summary>Writes the state (nothing when none is open or the folder is gone).</summary>
    public static void Save()
    {
        if (State is not null && _directory is not null && Directory.Exists(_directory))
            CareerStore.Save(_directory, State);
    }

    /// <summary>The text of an old per-system file in the game's folder, or null.</summary>
    public static string? OldFileText(GameFolder folder, string slug, string fileName)
    {
        var path = Path.Combine(folder.GameDirectoryPath(slug), fileName);
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
