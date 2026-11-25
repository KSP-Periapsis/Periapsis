// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.GodotHead.Mods;

/// <summary>
/// Plan 1808 pass A: the three screens a mod's tool can appear on. <see cref="Flight"/> is the flight's tool rail, <see cref="Hub"/> the space centre's rail and
/// <see cref="Station"/> the tracking station's top bar. The head owns the chrome of each (the button's shape, where it sits); a mod owns the window and the icon.
/// </summary>
public enum ModSurface
{
    /// <summary>The flight: the tool rail beside the craft (<c>ToolRail</c>), one button per tool.</summary>
    Flight,

    /// <summary>The space centre (the hub): its rail of buttons down the right-hand side.</summary>
    Hub,

    /// <summary>The tracking station: a button in its top bar, the window opens below it.</summary>
    Station,
}

/// <summary>
/// Plan 1808 pass A: a tool a mod adds to the head. It names the texts by key (read in the active language when the button is built), gives the icon, the screens it
/// appears on, and makes the window the tool opens on a given screen. The head draws the button and toggles the window; the mod never touches the rail's layout.
/// </summary>
/// <param name="ModId">The mod's id (its <c>Id</c> as the mod declares it): names the tool with <paramref name="ToolId"/> so two mods' tools cannot collide.</param>
/// <param name="ToolId">The tool's id within its mod. The head reports a press with it (<see cref="IModUiHost.OpenTool"/>).</param>
/// <param name="LabelKey">The string key of the button's label (for example <c>#PERI_tool_alarms</c>).</param>
/// <param name="TooltipKey">The string key of the button's tooltip.</param>
/// <param name="Icon">Makes the icon (a texture from <see cref="ToolIcons.FromSvg"/>), or null for no icon. Called when a button is built.</param>
/// <param name="Surfaces">The screens the tool appears on, in no particular order.</param>
/// <param name="CreateWindow">Makes the tool's window for one screen. Called once per screen the tool appears on, when that screen is built.</param>
/// <param name="Floating">Plan 2030: a window that places itself (a map: a share of the screen, centred, or where the player put it), so the screen does not stack it with its tool panels
/// in the right-hand column and does not move it when it lays the column out. False (the default) for the tool panels of the column.</param>
/// <param name="RailBefore">Plan 1808 pass B: the id of a stock tool of the flight rail (for example <c>messages</c>) the button goes in front of, so a mod's button can keep a place
/// among the stock ones. Null (the default) puts it after the stock tools. Only the flight rail reads it; the space centre and the station place mod tools last.</param>
/// <param name="RailButton">Plan 2044: false for a window another window opens (the small scan map opens from the big map's icon button). The screen still makes the
/// window, and the head's open and lookup find it, but the flight rail gets no button for it. True (the default) for every tool with a button.</param>
public sealed record ModToolContribution(
    string ModId,
    string ToolId,
    string LabelKey,
    string TooltipKey,
    Func<Texture2D?> Icon,
    IReadOnlyList<ModSurface> Surfaces,
    Func<ModToolSite, Control> CreateWindow,
    string? RailBefore = null,
    bool Floating = false,
    bool RailButton = true)
{
    /// <summary>The tool's name across mods: its mod and its tool id joined, unique by construction.</summary>
    public string Key => ModId + "/" + ToolId;

    /// <summary>True when the tool appears on <paramref name="surface"/>.</summary>
    public bool AppearsOn(ModSurface surface) => Surfaces.Contains(surface);
}

/// <summary>
/// Plan 1808 pass A: what a screen gives a tool's window when the window is made: the session, how to switch the craft and how to warp (the head's own
/// callbacks, so the window needs no head type). <paramref name="WarpTo"/> takes the payload the window hands it (the alarm clock passes its alarm) and
/// returns the refusal text, or null when the warp started.
/// </summary>
/// <param name="Surface">The screen the window is made for; a window may differ by screen (the alarm clock's Switch and Warp differ).</param>
/// <param name="Session">The flight session the window reads.</param>
/// <param name="SwitchTo">Switches the player to a vessel by index; returns a refusal text or null.</param>
/// <param name="WarpTo">Warps to the payload's time; the payload is whatever the window passes (may be null when the screen has no warp).</param>
public sealed record ModToolSite(ModSurface Surface, DemoFreePlaySession Session, Func<int, string?> SwitchTo, Func<object, string?>? WarpTo);

/// <summary>
/// Plan 1808 pass A: what the head gives a mod's head while it handles the session's requests: the session, the sound hook, and the way to open one of the mod's
/// tools on the screen the player is on. The head implements it once (the surfaces differ only inside it).
/// </summary>
public interface IModUiHost
{
    /// <summary>The flight session the requests came from.</summary>
    DemoFreePlaySession Session { get; }

    /// <summary>The sound the head plays for a mod, or null when there is no sound in this scene.</summary>
    IModSoundHost? Sound { get; }

    /// <summary>
    /// Opens the window of a tool of the mod (by its <see cref="ModToolContribution.Key"/>) on the screen the player is on. A tool the current screen does not show is
    /// ignored (the request is for a window that does not exist here).
    /// </summary>
    void OpenTool(string toolKey);
}

/// <summary>
/// Plan 1808 pass A: the sound a mod plays through the head, so the mod never names the head's audio classes. The head implements it over its flight sound; a
/// mod asks for the interface volume, the length of a clip, plays a shot it built, and waits for a time when it wants a repeat.
/// </summary>
public interface IModSoundHost
{
    /// <summary>The interface volume now (the interface slider times the master), read from the settings at the call.</summary>
    double UiVolume();

    /// <summary>The length of a clip in seconds, or 1.0 when the clip cannot be decoded (so a repeat still waits a beat).</summary>
    double ClipSeconds(string clip);

    /// <summary>Plays a shot the mod built (a clip, its category and volume), now.</summary>
    void Play(SoundShot shot);

    /// <summary>Runs <paramref name="action"/> after <paramref name="seconds"/> of game time (a repeat of a clip starts when the last one ends).</summary>
    void After(double seconds, Action action);
}

/// <summary>
/// Plan 1808 pass A: a mod head that contributes to the screens and handles the requests its session posts. It extends the engine-neutral
/// <see cref="IPeriapsisModHead"/>, so <see cref="ModHeads"/> already finds it; the Godot head then asks it for tools and requests (see <see cref="ModUi"/>).
/// </summary>
public interface IModUiHead : IPeriapsisModHead
{
    /// <summary>The mod's id (the one its session posts requests under): the requests with this id are handed to this head.</summary>
    string ModId { get; }

    /// <summary>The tools the mod adds to the flight rail, the space centre rail and the tracking station top bar. Empty when the mod has none.</summary>
    IReadOnlyList<ModToolContribution> Tools { get; }

    /// <summary>
    /// Plan 2029: the panels the mod draws on the flight screen (<see cref="IModFlightPanel"/>), added to the flight's layer in the order given. Empty by default.
    /// </summary>
    IReadOnlyList<IModFlightPanel> FlightPanels => Array.Empty<IModFlightPanel>();

    /// <summary>
    /// Plan 2030: the layers the mod draws on the map (<see cref="IModMapLayer"/>: the scanned ground on the bodies, with its rows in the Overlays tool). The map builds
    /// them once and updates them every frame it updates its bodies. Empty by default.
    /// </summary>
    IReadOnlyList<IModMapLayer> MapLayers => Array.Empty<IModMapLayer>();

    /// <summary>
    /// Handles the requests the mod's session posted since the head last drained the queue. The default does nothing, for a mod whose requests need no screen.
    /// </summary>
    void HandleRequests(IReadOnlyList<ModRequest> requests, IModUiHost host)
    {
    }
}

/// <summary>
/// Plan 1808 pass A: the one place the Godot head asks the mod heads for their tools and hands them their requests. It names no mod: it finds every installed
/// <see cref="IModUiHead"/> (through <see cref="ModHeads.Installed"/>) and treats them alike.
/// </summary>
public static class ModUi
{
    /// <summary>Every installed mod head that contributes to the screens, in the order <see cref="ModHeads"/> found them.</summary>
    public static IReadOnlyList<IModUiHead> Heads => ModHeads.Installed.OfType<IModUiHead>().ToList();

    /// <summary>Every tool of every installed mod that appears on <paramref name="surface"/>, in the order the mods were found.</summary>
    public static IReadOnlyList<ModToolContribution> ToolsFor(ModSurface surface) =>
        Heads.SelectMany(head => head.Tools).Where(tool => tool.AppearsOn(surface)).ToList();

    /// <summary>
    /// Drains the session's request queue (every mod's requests, once) and hands each mod's own requests to that mod's head. A request whose mod has no head is
    /// dropped (the queue is still drained, so it does not grow). Called by the head once per frame in which the session stepped.
    /// </summary>
    public static void Dispatch(IModUiHost host)
    {
        // Step 1: take everything the session posted since the last frame; a request is only ever read once.
        var requests = host.Session.TakeModRequests();
        if (requests.Count == 0)
            return;
        // Step 2: hand each head the requests of its own mod, in the order they were posted (the order matters: a fired alarm then a later one).
        foreach (var head in Heads)
        {
            var mine = requests.Where(request => request.ModId == head.ModId).ToList();
            if (mine.Count > 0)
                head.HandleRequests(mine, host);
        }
    }
}
