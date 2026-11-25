// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Mods;

/// <summary>
/// Plan 1808 pass A: the windows of the mods' tools on one screen (the flight, the hub or the station). It makes each window once, when the screen is built, from the
/// contributions that appear there (<see cref="ModUi.ToolsFor"/>), and keeps them by the tool's <see cref="ModToolContribution.Key"/>. The screen adds them to its
/// own tree and places them; this class only makes and finds them.
/// </summary>
public sealed class ModToolWindows
{
    /// <summary>The window of each tool on this screen, by the tool's key, in the order the tools were found.</summary>
    private readonly Dictionary<string, Control> _windows = new();

    /// <summary>The tools that appear on this screen, in the order the mods were found.</summary>
    private readonly List<ModToolContribution> _tools;

    /// <summary>
    /// Makes the windows of every tool that appears on <paramref name="surface"/>. Each tool's <see cref="ModToolContribution.CreateWindow"/> is called once with the
    /// screen's <see cref="ModToolSite"/>, so a window built here reads this screen's session and its switch and warp.
    /// </summary>
    public ModToolWindows(ModSurface surface, DemoFreePlaySession session, Func<int, string?> switchTo, Func<object, string?>? warpTo = null)
    {
        // Step 1: the site is the same for every window of this screen; it carries the screen itself, so a window can differ by screen (Switch, Warp).
        var site = new ModToolSite(surface, session, switchTo, warpTo);
        // Step 2: the tools that appear here, in the order the mods were found (the order the rail lists them).
        _tools = ModUi.ToolsFor(surface).ToList();
        // Step 3: each tool makes its window once; a window is keyed by the tool, so a later lookup needs no list scan.
        foreach (var tool in _tools)
            _windows[tool.Key] = tool.CreateWindow(site);
    }

    /// <summary>The tools on this screen, in order.</summary>
    public IReadOnlyList<ModToolContribution> Tools => _tools;

    /// <summary>Every window on this screen, in the tools' order (the screen adds each one to its tree).</summary>
    public IEnumerable<Control> Windows => _tools.Select(tool => _windows[tool.Key]);

    /// <summary>Plan 2030: the windows the screen stacks in its tool column (every window that is not <see cref="ModToolContribution.Floating"/>), in the tools' order.</summary>
    public IEnumerable<Control> StackedWindows => _tools.Where(tool => !tool.Floating).Select(tool => _windows[tool.Key]);

    /// <summary>The window of the tool with <paramref name="key"/>, or null when this screen does not show it.</summary>
    public Control? Window(string key) => _windows.TryGetValue(key, out var window) ? window : null;

    /// <summary>Shows the window of the tool with <paramref name="key"/>; returns false (and does nothing) when this screen does not show it.</summary>
    public bool Open(string key)
    {
        // Step 1: a tool this screen does not show has no window to open; the caller decides what that means (a request for another screen's tool).
        if (!_windows.TryGetValue(key, out var window))
            return false;
        // Step 2: a window already open is left as it is (it may have been moved by the player); only a hidden one is shown.
        if (!window.Visible)
            window.Visible = true;
        return true;
    }
}
