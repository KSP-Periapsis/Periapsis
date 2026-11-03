// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Plan 1449: the command line of a restart that loads another mod set and opens a game. The data of a boot is built once per process, so a game whose mods differ from the loaded ones
/// takes a restart (owner, 2026-11-03); this builds the arguments, the head starts the process.
/// </summary>
public static class ModRelaunch
{
    /// <summary>The user argument that names the mod folders to load (comma-joined; empty for none).</summary>
    public const string ModsArgument = "-mods";

    /// <summary>The user argument that opens a game (its slug) once the start menu is up.</summary>
    public const string OpenGameArgument = "-open-game";

    /// <summary>The user argument that names the save point of <see cref="OpenGameArgument"/> to load (without it the game's newest, or its space centre when it has none).</summary>
    public const string OpenPointArgument = "-open-point";

    /// <summary>
    /// <paramref name="current"/> (this process's command line, engine arguments and, after a <c>--</c>, user arguments) with <c>-mods</c>, <c>-open-game</c> and <c>-open-point</c> replaced by the
    /// new ones. The user arguments are appended after a <c>--</c> (added when the line has none).
    /// </summary>
    public static IReadOnlyList<string> Arguments(IReadOnlyList<string> current, ModSet mods, string? openGameSlug, string? openPoint)
    {
        var kept = new List<string>();
        for (var i = 0; i < current.Count; i++)
        {
            var a = current[i];
            if (IsOwn(a))
            {
                i++; // its value
                continue;
            }
            kept.Add(a);
        }
        if (!kept.Contains("--"))
            kept.Add("--");
        kept.Add(ModsArgument);
        kept.Add(mods.ToArgument());
        if (!string.IsNullOrEmpty(openGameSlug))
        {
            kept.Add(OpenGameArgument);
            kept.Add(openGameSlug);
            if (!string.IsNullOrEmpty(openPoint))
            {
                kept.Add(OpenPointArgument);
                kept.Add(openPoint);
            }
        }
        return kept;
    }

    private static bool IsOwn(string argument) =>
        string.Equals(argument, ModsArgument, StringComparison.OrdinalIgnoreCase)
        || string.Equals(argument, OpenGameArgument, StringComparison.OrdinalIgnoreCase)
        || string.Equals(argument, OpenPointArgument, StringComparison.OrdinalIgnoreCase);
}
