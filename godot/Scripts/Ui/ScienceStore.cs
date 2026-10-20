// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Sim.Save;
using Periapsis.Sim.Science;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Where the science ledger of the current game is kept (plan 406): <c>science.cfg</c> in the game's folder, beside <c>game.json</c>, like the message log (<see cref="MessageStore"/>). The flight
/// node calls <see cref="Use"/> when it starts: the ledger is loaded from the file, and every change after that is written at once, so a quit or a crash never loses points. The save points
/// carry the ledger too (a resume or quickload puts it back from the save), and the file follows. A run that belongs to no game keeps the ledger in memory.
/// </summary>
public static class ScienceStore
{
    private static ScienceLedger? _ledger;
    private static string? _path;
    private static bool _career;
    private static readonly Action Handler = Save;

    /// <summary>Starts using a game's file for <paramref name="ledger"/>: loads it, then writes every change. Null folder, slug or ledger: nothing is stored.</summary>
    public static void Use(GameFolder? folder, string? slug, ScienceLedger? ledger)
    {
        if (_ledger is not null)
            _ledger.Changed -= Handler;
        _ledger = null;
        _path = null;
        if (ledger is null)
            return;
        // Plan 402: in a science or career game the ledger lives in career.json (its points are CareerState.Science); the old science.cfg is read when that has no text yet.
        if (CareerFiles.Open(folder, slug) is { } career)
        {
            var start = career.Science;
            ledger.UseBalance(career);
            ledger.LoadFromFileText(career.ScienceArchiveText ?? CareerFiles.OldFileText(folder!, slug!, ScienceLedger.FileName));
            if (career.ScienceArchiveText is null)
                career.Science = start;
            _career = true;
            _ledger = ledger;
            ledger.Changed += Handler;
            return;
        }
        _career = false;
        string? path = folder is not null && !string.IsNullOrEmpty(slug) ? Path.Combine(folder.GameDirectoryPath(slug!), ScienceLedger.FileName) : null;
        if (path is not null)
        {
            try
            {
                ledger.LoadFromFileText(File.Exists(path) ? File.ReadAllText(path) : null);
            }
            catch (IOException)
            {
                ledger.LoadFromFileText(null);
            }
        }
        _path = path;
        _ledger = ledger;
        ledger.Changed += Handler;
    }

    /// <summary>The file in use, or null.</summary>
    public static string? FilePath => _path;

    /// <summary>Writes the ledger into the game's folder (nothing when the run belongs to no game or the folder is gone).</summary>
    public static void Save()
    {
        if (_career && _ledger is not null && CareerFiles.State is { } career)
        {
            career.ScienceArchiveText = _ledger.ToFileText();
            CareerFiles.Save();
            return;
        }
        if (_ledger is null || _path is null || !Directory.Exists(Path.GetDirectoryName(_path)))
            return;
        var temp = _path + ".tmp";
        File.WriteAllText(temp, _ledger.ToFileText());
        File.Move(temp, _path, true);
    }
}
