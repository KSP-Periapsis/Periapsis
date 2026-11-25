// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Hands a folder or an address to the operating system (the file manager, the browser). A scripted run (<see cref="Stub"/>) opens nothing: it records the target in
/// <see cref="Opened"/> and logs it, so a harness never starts a real browser.
/// </summary>
public static class ExternalOpen
{
    /// <summary>True in a scripted run: nothing is opened, the target is only recorded.</summary>
    public static bool Stub { get; set; }

    /// <summary>What was opened (or would have been, under <see cref="Stub"/>), oldest first.</summary>
    public static List<string> Opened { get; } = new();

    public static void Open(string target)
    {
        Opened.Add(target);
        if (Stub)
        {
            GD.Print("[Periapsis.Godot] would open (scripted run): " + target);
            return;
        }
        var error = OS.ShellOpen(target);
        if (error != Error.Ok)
            GD.PushWarning($"[Periapsis.Godot] could not open '{target}': {error}");
    }
}
