// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Mod.AlarmClock;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.AlarmClock.Head;

/// <summary>
/// Plan 1808 pass A: the alarm clock's head, the reference example of a Godot-side mod head. The head finds it through <see cref="IPeriapsisModHead"/> (the
/// <c>ModHeads</c> registry lists every mod head assembly beside the program), so no core file names it. It does four things, each through a generic seam:
/// <list type="number">
/// <item>it adds its tool (the alarm clock's button and icon) to the flight's tool rail, the space centre's rail and the tracking station's top bar, with one window per screen;</item>
/// <item>it handles the requests its session posts (a fired alarm): it plays the alarm's sound through the head's sound hook and opens its window on the current screen;</item>
/// <item>it counts what it did (the harness reads the counts through the head's forwarders on the Godot head's <c>Boot</c>);</item>
/// <item>and it is the only place the alarm's sound clip and its shot are built (the head used to build them in the flight sound and the director).</item>
/// </list>
/// The core knows none of this: the head is one entry of the list <c>ModUi.Heads</c> builds from the installed mod heads.
/// </summary>
public sealed class AlarmClockHead : IModUiHead
{
    /// <summary>
    /// The tool's id within the mod. The rail button's name, the window's key and the request's target all build on it (with the mod's id; see
    /// <see cref="Key"/>), so it is the one place the tool's name is written.
    /// </summary>
    public const string ToolId = "alarms";

    /// <summary>
    /// The tool's key across mods, <c>AlarmClock/alarms</c>: the mod's id and the tool id joined. It names the window on each screen and is what a fired alarm asks the
    /// head to open (<see cref="IModUiHost.OpenTool"/>).
    /// </summary>
    public static string Key => AlarmClockMod.ModId + "/" + ToolId;

    /// <summary>The icon's SVG body (a clock with two bells), drawn in the same 64-unit space as the stock icons (see <see cref="ToolIcons.Document"/>).</summary>
    private const string IconBody = "<circle cx='32' cy='35' r='20'/><path d='M32 22v14l9 6M8 18 18 8M56 18 46 8'/>";

    /// <summary>The alarm clock's head, named for the mods report (<see cref="IPeriapsisModHead.Name"/>).</summary>
    public string Name => "AlarmClock";

    /// <summary>The mod's id: the head is handed the requests the mod's session posts under this id (<see cref="HandleRequests"/>).</summary>
    public string ModId => AlarmClockMod.ModId;

    /// <summary>How many alarms the head has seen fire since the game started (the harness reads it).</summary>
    public int AlarmsFired { get; private set; }

    /// <summary>The title of the last alarm the head saw fire, or null before one fired (the harness reads it).</summary>
    public string? LastAlarmTitle { get; private set; }

    /// <summary>How many times the alarm sound was started; each repeat counts (the harness reads it).</summary>
    public int AlarmSoundsStarted { get; private set; }

    /// <summary>
    /// The tool the clock adds to the screens: one button (the clock's label, tooltip and icon) on each of the flight rail, the space centre rail and the tracking
    /// station's top bar, and one window per screen. Built once: the head calls <see cref="ModUi.ToolsFor"/> when a screen is built.
    /// </summary>
    public IReadOnlyList<ModToolContribution> Tools { get; } = new[]
    {
        // Step 1: the tool's keys are the string keys of the labels in data/Strings (read in the active language when a button is built, not here).
        new ModToolContribution(
            AlarmClockMod.ModId,
            ToolId,
            "#PERI_tool_alarms",
            "#PERI_tool_alarms_tip",
            // Step 2: the icon is drawn from the SVG document once per key; the mod's id prefix keeps its cache entry apart from the stock icons.
            () => ToolIcons.FromSvg(Key, ToolIcons.Document(IconBody)),
            // Step 3: all three screens show the clock; the head's own rail, hub and station decide where the button sits.
            new[] { ModSurface.Flight, ModSurface.Hub, ModSurface.Station },
            // Step 4: the window is made per screen (see MakeWindow).
            MakeWindow,
            // Step 5 (pass B): on the flight rail the button sits in front of Messages, where it was before the rail became a mod's (the stock tool's id, as the rail names it).
            RailBefore: "messages"),
    };

    /// <summary>
    /// Makes the clock's window for one screen. The flight's window switches the craft in place; the space centre and the station sit outside the flight, so their
    /// window takes the flight-outside rules (a Switch that goes to the craft's flight, and Warp to on each pending alarm where the screen has a warp).
    /// </summary>
    /// <param name="site">The screen's session, switch and warp callbacks.</param>
    private static Control MakeWindow(ModToolSite site)
    {
        // Step 1: the screen's warp takes the payload the window passes (an alarm). A screen without a warp (the flight) passes none, so the window shows no Warp to.
        Func<Alarm, string?>? warpAlarm = null;
        if (site.WarpTo is { } warp)
            warpAlarm = alarm => warp(alarm);
        // Step 2: the window is built for the screen's rules; "outside the flight" is every screen but the flight.
        return new AlarmClockWindow(site.Session, site.SwitchTo, warpAlarm, outsideFlight: site.Surface != ModSurface.Flight);
    }

    /// <summary>
    /// Handles the clock's requests: each fired alarm plays the alarm sound (when the alarm asks for one and the settings repeat it) and opens the clock's window on
    /// the screen the player is on. The message and its toast were posted by the session; the warp was put back to 1x by the head before this runs.
    /// </summary>
    public void HandleRequests(IReadOnlyList<ModRequest> requests, IModUiHost host)
    {
        // Step 1: a request of another kind is not for this head (the clock posts only fired alarms today); skip anything else.
        var fired = requests
            .Where(request => request.Kind == AlarmClockMod.FiredKind)
            .Select(request => request.Payload as Alarm)
            .OfType<Alarm>()
            .ToList();
        if (fired.Count == 0)
            return;
        // Step 2: count them, and remember the last title (the harness checks the head took the alarm).
        AlarmsFired += fired.Count;
        LastAlarmTitle = fired[^1].Title;
        // Step 3: one sound however many fired together: it plays when any of them asks for one, with the clock's settings (name and repeat count).
        var settings = host.Session.Alarms().Settings;
        var sound = fired.Any(alarm => alarm.ActionSound);
        if (sound && settings.SoundRepeats > 0 && host.Sound is { } hook)
            PlaySound(hook, settings.SoundName, settings.SoundRepeats);
        // Step 4: open the clock's window on the current screen; the head picks the screen (the flight, the hub or the station), the mod does not.
        host.OpenTool(Key);
    }

    /// <summary>
    /// Plays the alarm clock's sound (the clip <c>Squad/Alarms/Sounds/&lt;name&gt;</c>, the original's <c>Classic</c> by default) <paramref name="repeats"/> times, one
    /// after the other: a repeat starts when the previous clip ends, at the interface volume. The volume is read once for the whole sequence.
    /// </summary>
    private void PlaySound(IModSoundHost hook, string soundName, int repeats)
    {
        // Step 1: the clip's path is the clock's sound folder plus the chosen name; the folder is the clock's constant, not a literal here.
        var clip = AlarmClock.SoundFolder + soundName;
        // Step 2: the shot is built once, at the interface volume read now (the hook refreshes the mix from the settings in the same call).
        var shot = AlarmShot(clip, hook.UiVolume());
        // Step 3: a repeat waits for the clip to end (plus a short gap); a clip that cannot be decoded waits one second, so the repeats still come apart.
        var length = hook.ClipSeconds(clip);
        for (var i = 0; i < Math.Max(1, repeats); i++)
        {
            // Step 3a: the first play is immediate.
            if (i == 0)
            {
                AlarmSoundsStarted++;
                hook.Play(shot);
                continue;
            }
            // Step 3b: each later play is scheduled at i times (clip length plus the gap), counted when it actually starts.
            hook.After(i * (length + 0.2), () =>
            {
                AlarmSoundsStarted++;
                hook.Play(shot);
            });
        }
    }

    /// <summary>
    /// The alarm clock's shot: a clip in the category of the interface, at the given volume, at the normal pitch and with no part (it is not a sound of any vessel).
    /// This is what the head used to build in the flight sound director (<c>AlarmShot</c>, plan 1391); it moved here with the sound.
    /// </summary>
    /// <param name="clip">The clip's path (the clock's sound folder and the chosen name).</param>
    /// <param name="volume">The interface volume, already multiplied by the master (see <see cref="IModSoundHost.UiVolume"/>).</param>
    private static SoundShot AlarmShot(string clip, double volume) =>
        new(clip, SoundCategory.Ui, volume, 1.0, null);
}
