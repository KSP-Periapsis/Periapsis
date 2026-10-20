// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Science;
using Periapsis.Sim.Career;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Where the researched technologies of the current game are kept (plan 407): <c>tech.cfg</c> in the game's folder, beside <c>game.json</c> and <c>science.cfg</c> (<see cref="ScienceStore"/>). The flight
/// node calls <see cref="Use"/> when it starts: the state is loaded from the file (a game with no file begins with the tree's start nodes), and every change after that is written at once, so a quit or a
/// crash never loses research. The save points carry the state too (a resume or quickload puts it back from the save, with the points), and the file follows. A run that belongs to no game keeps it in memory.
/// </summary>
public static class TechStore
{
    private static TechState? _state;
    private static string? _path;
    private static bool _career;
    private static readonly Action Handler = Save;

    /// <summary>Starts using a game's file for <paramref name="state"/>: loads it, then writes every change. Null folder, slug or state: nothing is stored.</summary>
    public static void Use(GameFolder? folder, string? slug, TechState? state, TechTreeCatalogue? tree)
    {
        if (_state is not null)
            _state.Changed -= Handler;
        _state = null;
        _path = null;
        if (state is null)
            return;
        // Plan 402: in a science or career game the tech state lives in career.json; the old tech.cfg is read when that has no text yet.
        if (CareerFiles.Open(folder, slug) is { } career)
        {
            state.LoadFromFileText(career.TechStateText ?? CareerFiles.OldFileText(folder!, slug!, TechState.FileName), tree);
            _career = true;
            _state = state;
            state.Changed += Handler;
            return;
        }
        _career = false;
        string? path = folder is not null && !string.IsNullOrEmpty(slug) ? Path.Combine(folder.GameDirectoryPath(slug!), TechState.FileName) : null;
        if (path is not null)
        {
            try
            {
                state.LoadFromFileText(File.Exists(path) ? File.ReadAllText(path) : null, tree);
            }
            catch (IOException)
            {
                state.LoadFromFileText(null, tree);
            }
        }
        _path = path;
        _state = state;
        state.Changed += Handler;
    }

    /// <summary>The file in use, or null.</summary>
    public static string? FilePath => _path;

    /// <summary>Writes the state into the game's folder (nothing when the run belongs to no game or the folder is gone).</summary>
    public static void Save()
    {
        if (_career && _state is not null && CareerFiles.State is { } career)
        {
            career.TechStateText = _state.ToFileText();
            CareerFiles.Save();
            return;
        }
        if (_state is null || _path is null || !Directory.Exists(Path.GetDirectoryName(_path)))
            return;
        var temp = _path + ".tmp";
        File.WriteAllText(temp, _state.ToFileText());
        File.Move(temp, _path, true);
    }
}
