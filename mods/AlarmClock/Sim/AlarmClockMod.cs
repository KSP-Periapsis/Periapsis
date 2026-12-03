// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Mods;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;
using Periapsis.Sim.Save;

namespace Periapsis.Mod.AlarmClock;

/// <summary>
/// <para>
/// The alarm clock as a bundled Periapsis mod (plan 1808). This class is the mod's entry point: the one place the core is told the mod exists. It is also the reference example of how a
/// mod is written, so each member says what the core does with it and why.
/// </para>
/// <para>
/// <b>How the mod is found.</b> The core never names this class. <see cref="ModPlugins"/> scans every assembly whose name starts with <c>Periapsis.Mod.</c> (this one is
/// <c>Periapsis.Mod.AlarmClock.dll</c>, copied beside the program by <c>mods/Mods.props</c>), and creates one instance of every public class implementing
/// <see cref="IPeriapsisMod"/> that has a parameterless constructor. This class implements <see cref="IPeriapsisModSession"/> too, so <see cref="ModSessions"/> finds it among the
/// installed mods and calls its session hooks (<see cref="Attach"/>, <see cref="OnStep"/>, <see cref="LimitWarpRate"/>, <see cref="LimitStepSeconds"/>, <see cref="NextStopUt"/>).
/// </para>
/// <para>
/// <b>What the mod keeps.</b> Its state is per session (<see cref="StateOf"/>), not per process: the clock of one game never reaches another, and the tests that run several sessions in one
/// process stay apart. The clock is written to the game's <c>alarms.cfg</c> (<see cref="FileName"/>) on every change, and the core copies that file beside each save point.
/// </para>
/// </summary>
public sealed class AlarmClockMod : IPeriapsisMod, IPeriapsisModSession
{
    /// <summary>
    /// The mod's stable id. The head finds the mod's requests by it (<see cref="DemoFreePlaySession.TakeModRequests(string)"/>), and the save-file owner is named by it. Changing it would
    /// strand the requests of a save already in progress, so it stays <c>AlarmClock</c>.
    /// </summary>
    public const string ModId = "AlarmClock";

    /// <summary>
    /// The game's file the clock is kept in (the original's <c>AlarmClockScenario</c> node). The name is part of the save format: a save written before the mod existed keeps its
    /// alarms, because the same file is read.
    /// </summary>
    public const string FileName = "alarms.cfg";

    /// <summary>The kind of request a fired alarm posts for the head (<see cref="AlarmClockSession.TakeFiredAlarms"/> reads it back).</summary>
    public const string FiredKind = "fired";

    /// <summary>
    /// The shortest wall time between two looks at the predicted alarms, in milliseconds (a path sample costs a millisecond or more). An apsis or sphere-of-influence alarm is moved
    /// at most this often, so a burning craft does not pay for a path every frame.
    /// </summary>
    public const long RepredictWallMilliseconds = 500;

    /// <summary>The state of each session the mod is attached to. Keyed by the session, so it is released with the session and never shared between two.</summary>
    private static readonly ConditionalWeakTable<DemoFreePlaySession, AlarmClockState> States = new();

    /// <summary>
    /// The mod's name for reports. The core calls this (through <see cref="IPeriapsisMod"/>) when it lists the installed mods; it is not a translation key, so it stays English.
    /// </summary>
    public string Name => "Alarm clock";

    /// <summary>The mod's id (see <see cref="ModId"/>). The core reads it to match the mod's requests and its save files to their owner.</summary>
    public string Id => ModId;

    /// <summary>The name shown in menus (the same as <see cref="Name"/>).</summary>
    public string DisplayName => "Alarm clock";

    /// <summary>
    /// Plan 2029: the clock ships with the game, so it is a bundled mod: it is on by default and the Mods page has a tick box for it. A player who switches it off gets no
    /// session hooks and no head; its <c>alarms.cfg</c> stays on disk, copied with the save points as before.
    /// </summary>
    public bool Bundled => true;

    /// <summary>
    /// The save files the mod keeps in a game's folder: the clock's <c>alarms.cfg</c>. The core copies it beside each save point and copies it back on a revert, for as long as the mod is
    /// installed. The copy is made even when the mod's state is not in use: a file copy never reads the contents.
    /// </summary>
    public IReadOnlyList<string> SaveFiles => new[] { FileName };

    /// <summary>
    /// Gives the state of <paramref name="session"/>, creating an empty one the first time. Used by the session's extension methods (<see cref="AlarmClockSession.Alarms"/>) and by the
    /// head through them.
    /// </summary>
    /// <param name="session">The session.</param>
    public static AlarmClockState StateOf(DemoFreePlaySession session) => States.GetValue(session, _ => new AlarmClockState());

    /// <summary>
    /// Called when a game starts or a save is loaded, before the first step (the session hook, <see cref="IPeriapsisModSession.Attach"/>). The clock is read from the game's
    /// <c>alarms.cfg</c> through <paramref name="files"/>: a missing file or a run with no game gives an empty clock. Every change of the clock is then written back the same way.
    /// </summary>
    /// <param name="session">The session the clock belongs to.</param>
    /// <param name="files">The game's files (this mod's save files only, by name).</param>
    public void Attach(DemoFreePlaySession session, ModGameFiles files)
    {
        // Step 1: read the clock from the game's file. AlarmClock.Parse(null) gives an empty clock, so a new game needs no special case.
        var clock = AlarmClock.Parse(files.Read(FileName));
        // Step 2: keep the clock in the session's state (replacing any clock from an earlier attach, which is then left to the garbage collector).
        StateOf(session).Clock = clock;
        // Step 3: subscribe the write after the read, so reading the file does not write it back. Each change is written at once: a crash loses at most the change being made.
        clock.Changed += () => files.Write(FileName, clock.ToCfg());
    }

    /// <summary>
    /// Called at the end of every session step, in every scene (the session hook, <see cref="IPeriapsisModSession.OnStep"/>). It moves the predicted alarms to the path as it is now
    /// (throttled to <see cref="RepredictWallMilliseconds"/>), then fires every alarm that is due. Each fired alarm is posted as a request for the head, may cut the warp, and posts its message.
    /// </summary>
    /// <param name="session">The session.</param>
    public void OnStep(DemoFreePlaySession session)
    {
        if (Disabled)
            return;
        var state = StateOf(session);
        var now = session.UniversalTime;
        // Step 1: with no alarms there is nothing to move or fire, so the step costs nothing more.
        if (state.Clock.Count == 0)
            return;
        // Step 2: move the predicted alarms (apsis and sphere-of-influence) to the path now. Throttled by wall time, not by the sim's, so a fast warp does not re-predict more often.
        var wall = Environment.TickCount64;
        if (wall - state.PredictWallMs >= RepredictWallMilliseconds)
        {
            state.PredictWallMs = wall;
            AlarmClockSession.RepredictAlarms(session, state.Clock, now);
        }
        // Step 3: the clock is asked only when an alarm is due, so most steps end here.
        if (!state.Clock.AnyDue(now))
            return;
        // Step 4: fire every due alarm, in time order, and tell the session about each one.
        foreach (var alarm in state.Clock.Fire(now))
            OnAlarmFired(session, alarm);
    }

    /// <summary>
    /// What an alarm does when it fires: it is posted for the head (the head plays the sound and opens the window), it cuts the warp if its action says so (the core puts the warp back to 1x
    /// through <see cref="DemoFreePlaySession.RequestWarpReset"/>), and it posts the message the player reads.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="alarm">The alarm that fired.</param>
    private static void OnAlarmFired(DemoFreePlaySession session, Alarm alarm)
    {
        // Step 1: the head learns of it by a request, not by a call, so the core never names the alarm clock's window.
        session.PostModRequest(ModId, FiredKind, alarm);
        // Step 2: an alarm that kills the warp asks the session to reset it; the head reads that request and puts its own warp rate back to 1x.
        if (alarm.ActionWarp == AlarmWarpAction.KillWarp)
            session.RequestWarpReset();
        // Step 3: an alarm without a message posts nothing more.
        if (!alarm.ActionMessage)
            return;
        // Step 4: the words of the message: the time (a countdown for an event that is some way ahead, else the date), the vessel it is about, and the alarm's own description.
        var when = alarm.EventOffset > 0.5
            ? AlarmTexts.EventIn(alarm.EventOffset, session.DateText(alarm.EventUt))
            : session.DateText(alarm.Ut);
        var vessel = session.VesselNameOfAlarm(alarm);
        var body = (vessel is null ? "" : vessel + ". ") + when + (alarm.Description.Length > 0 ? "\n" + alarm.Description : "");
        // Step 5: post it as a warning that pops as a toast, so the player sees it in any scene.
        session.PostMessage(MessageCategory.General, MessageSeverity.Warning, AlarmClockSession.AlarmMessageTitlePrefix + alarm.Title, body, toast: true);
    }

    /// <summary>The warp rate the clock allows of <paramref name="rate"/> now: it falls as an alarm nears (the original's warp safety multiplier) and is 1x at the alarm.</summary>
    /// <param name="session">The session.</param>
    /// <param name="rate">The requested warp rate.</param>
    public double LimitWarpRate(DemoFreePlaySession session, double rate) => Disabled ? rate : StateOf(session).Clock.LimitWarpRate(rate, session.UniversalTime);

    /// <summary>
    /// Plan 1642: true when a loaded native mod turned the stock alarm clock off (the original's stock alarm-clock disabler, <c>IExternalModuleProvider.StockAlarmClockDisabled</c>).
    /// This clock then fires nothing and limits no warp and no step, and its alarms are kept. Plan 1808: the stock clock is this mod now, so the disabler switches it off.
    /// </summary>
    public static bool Disabled => Periapsis.Sim.World.ExternalModules.Provider?.StockClockDisabled == true;

    /// <summary>The seconds of a step the clock allows of <paramref name="seconds"/>: a step never runs past an alarm.</summary>
    /// <param name="session">The session.</param>
    /// <param name="seconds">The requested step.</param>
    public double LimitStepSeconds(DemoFreePlaySession session, double seconds) => Disabled ? seconds : StateOf(session).Clock.LimitStepSeconds(seconds, session.UniversalTime);

    /// <summary>The universal time of the next alarm still to fire, so the head can end a skip on it (or null when none is pending).</summary>
    /// <param name="session">The session.</param>
    public double? NextStopUt(DemoFreePlaySession session) => Disabled ? null : StateOf(session).Clock.NextPendingUt(session.UniversalTime);
}

/// <summary>
/// Plan 1808: the alarm clock's state for one session: the clock itself and when it last re-predicted its alarms (wall time, the throttle of
/// <see cref="AlarmClockMod.RepredictWallMilliseconds"/>). Kept by <see cref="AlarmClockMod.StateOf"/>.
/// </summary>
public sealed class AlarmClockState
{
    /// <summary>The clock. Starts empty; replaced when the mod is attached to a game (<see cref="AlarmClockMod.Attach"/>).</summary>
    public AlarmClock Clock { get; internal set; } = new();

    /// <summary>The wall time (milliseconds, <c>Environment.TickCount64</c>) of the last re-prediction; 0 before the first.</summary>
    public long PredictWallMs { get; set; }
}

/// <summary>
/// Plan 1808: the alarm clock's save file as a game's folder reads and writes it. An extension of <see cref="GameFolder"/>, so the tests and the head keep the calls they had
/// (<c>folder.ReadAlarms(slug)</c>, <c>folder.WriteAlarms(slug, clock)</c>); both go through the core's generic game-file accessors.
/// </summary>
public static class AlarmClockFiles
{
    /// <summary>The clock a game's <c>alarms.cfg</c> holds; an empty clock when the game or the file is missing.</summary>
    /// <param name="folder">The game folder.</param>
    /// <param name="slug">The game's slug (null or empty: an empty clock).</param>
    public static AlarmClock ReadAlarms(this GameFolder folder, string? slug) =>
        // A missing game has no file to read, so an empty clock stands in for it.
        string.IsNullOrEmpty(slug) ? new AlarmClock() : AlarmClock.Parse(folder.ReadGameFile(slug!, AlarmClockMod.FileName));

    /// <summary>Writes a game's clock to its <c>alarms.cfg</c>. False when the game's folder does not exist.</summary>
    /// <param name="folder">The game folder.</param>
    /// <param name="slug">The game's slug.</param>
    /// <param name="clock">The clock to write.</param>
    public static bool WriteAlarms(this GameFolder folder, string slug, AlarmClock clock) =>
        folder.WriteGameFile(slug, AlarmClockMod.FileName, clock.ToCfg());
}
