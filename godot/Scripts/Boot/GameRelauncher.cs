// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    public static IReadOnlyList<string> CurrentArguments() => OS.GetCmdlineArgs();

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
            var info = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(executable)! };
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
