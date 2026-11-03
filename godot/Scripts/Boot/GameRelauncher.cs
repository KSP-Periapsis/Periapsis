// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1449: starts this game again with other arguments (a restart that loads another mod set and opens a game). Started like the updater starts the new build (plan 718): no shell, the
/// executable's own folder as the working directory. A scripted run starts nothing: the command line is only recorded (<see cref="Launched"/>), like <see cref="ExternalOpen"/>.
/// </summary>
public static class GameRelauncher
{
    /// <summary>True in a scripted run: nothing is started, the line is only recorded.</summary>
    public static bool Stub { get; set; }

    /// <summary>The argument lists started (or that would have been, under <see cref="Stub"/>), oldest first.</summary>
    public static List<IReadOnlyList<string>> Launched { get; } = new();

    /// <summary>The command line of this process (engine arguments, <c>--</c>, user arguments).</summary>
    /// <summary>
    /// The whole command line of this process after the executable: the engine arguments too (<c>--path</c>, <c>--max-fps</c>, <c>--audio-driver</c>, the window flags), which <c>OS.GetCmdlineArgs</c> leaves
    /// out, and the user arguments (<c>-harness</c>, <c>-background</c>, <c>-saves</c>, <c>-content-settings</c>, <c>-game-settings</c>). A relaunch built from them stays in the background, silent and capped like this run (plan 1452).
    /// </summary>
    public static IReadOnlyList<string> CurrentArguments() => System.Environment.GetCommandLineArgs().Skip(1).ToList();

    /// <summary>Starts the game with <paramref name="arguments"/>; true when it started (or was only recorded). The caller quits afterwards.</summary>
    public static bool Start(IReadOnlyList<string> arguments)
    {
        Launched.Add(arguments);
        if (Stub)
        {
            GD.Print("[Periapsis.Godot] would restart (scripted run): " + string.Join(" ", arguments));
            return true;
        }
        try
        {
            var executable = OS.GetExecutablePath();
            // This process's own working folder, so a relative --path or save folder in the carried arguments still means the same place.
            var info = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = System.IO.Directory.GetCurrentDirectory() };
            foreach (var a in arguments)
                info.ArgumentList.Add(a);
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            GD.PushError("[Periapsis.Godot] restart failed: " + ex.Message);
            return false;
        }
    }
}
