// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation.Mods;

/// <summary>
/// Plan 1808 (ADR-019, amended): what a mod does inside a running flight session, in the same project as its <see cref="IPeriapsisMod"/>. A mod class that implements both is found once by
/// <see cref="ModPlugins"/> and then asked, by <see cref="ModSessions"/>, at the points the session already has: when a game starts (<see cref="Attach"/>), at the end of every step
/// (<see cref="OnStep"/>), and when the warp or a step is cut (<see cref="LimitWarpRate"/>, <see cref="LimitStepSeconds"/>, <see cref="NextStopUt"/>). The core names no mod: each hook has a default that
/// does nothing, so a mod that needs none of them keeps the defaults.
/// </summary>
public interface IPeriapsisModSession
{
    /// <summary>
    /// Called when a game starts or a save is loaded, before the first step. The mod takes its per-game state from <paramref name="files"/> (its own save files of the game's folder) and
    /// attaches itself to <paramref name="session"/>. Called again for each new session; a mod must not keep state from an earlier one.
    /// </summary>
    void Attach(DemoFreePlaySession session, ModGameFiles files) { }

    /// <summary>
    /// Called once at the end of every session step, in every scene (flight, map, space centre, tracking station), after the universal time has advanced. A mod fires what is due here and
    /// posts what it wants the head to show with <see cref="DemoFreePlaySession.PostModRequest"/>.
    /// </summary>
    void OnStep(DemoFreePlaySession session) { }

    /// <summary>The warp rate the mod allows of <paramref name="rate"/> now. The core takes the lowest of every mod's answer. Default: no limit.</summary>
    double LimitWarpRate(DemoFreePlaySession session, double rate) => rate;

    /// <summary>The seconds of a step the mod allows of <paramref name="seconds"/> (a skip to a time must not pass the mod's stop). Default: no limit.</summary>
    double LimitStepSeconds(DemoFreePlaySession session, double seconds) => seconds;

    /// <summary>The universal time the mod wants a step to end on (its next stop), or null for none. The core takes the earliest. Default: none.</summary>
    double? NextStopUt(DemoFreePlaySession session) => null;
}

/// <summary>
/// Plan 1808: a message from a mod's session side to its head, drained by the head each frame (<see cref="DemoFreePlaySession.TakeModRequests"/>). <paramref name="ModId"/> is the
/// sender's <see cref="IPeriapsisMod.Id"/>, <paramref name="Kind"/> what happened (for the alarm clock <c>fired</c>), <paramref name="Payload"/> what the head needs (the alarm itself).
/// </summary>
public sealed record ModRequest(string ModId, string Kind, object? Payload);

/// <summary>
/// Plan 1808: a game's folder as one mod sees it: read or write one of the mod's own save files (<see cref="IPeriapsisMod.SaveFiles"/>) by name. A run that belongs to no game has none:
/// reads give null and writes do nothing, so a mod keeps its state in memory only.
/// </summary>
public sealed class ModGameFiles
{
    private readonly GameFolder? _folder;
    private readonly string? _slug;

    /// <summary>A handle on game <paramref name="slug"/> in <paramref name="folder"/>; both null for a run that belongs to no game.</summary>
    public ModGameFiles(GameFolder? folder, string? slug)
    {
        _folder = folder;
        _slug = slug;
    }

    /// <summary>True when the run belongs to a game, so writes reach its folder.</summary>
    public bool HasGame => _folder is not null && !string.IsNullOrEmpty(_slug);

    /// <summary>The text of the game's file <paramref name="fileName"/>, or null when there is none (or no game).</summary>
    public string? Read(string fileName) => HasGame ? _folder!.ReadGameFile(_slug!, fileName) : null;

    /// <summary>Writes the game's file <paramref name="fileName"/>. False when there is no game to write into.</summary>
    public bool Write(string fileName, string text) => HasGame && _folder!.WriteGameFile(_slug!, fileName, text);
}

/// <summary>
/// Plan 1808: finds the session hooks of the installed mods (the <see cref="IPeriapsisModSession"/> implementations among <see cref="ModPlugins.Installed"/>), once, and runs them in
/// mod order. The session asks this registry; nothing else in the core names a mod.
/// </summary>
public static class ModSessions
{
    private static readonly Lazy<IReadOnlyList<IPeriapsisModSession>> Found = new(
        () => ModPlugins.Installed.OfType<IPeriapsisModSession>().ToList(), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every installed mod that has session hooks, in mod order.</summary>
    public static IReadOnlyList<IPeriapsisModSession> Installed => Found.Value;

    /// <summary>Gives every session mod the game it runs in (<see cref="IPeriapsisModSession.Attach"/>): called when a game starts or a save loads.</summary>
    public static void AttachAll(DemoFreePlaySession session, ModGameFiles files)
    {
        foreach (var mod in Installed)
            mod.Attach(session, files);
    }
}
