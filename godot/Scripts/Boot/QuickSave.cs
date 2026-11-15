// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// F5 quicksave and F9 quickload (plan 272; the keys are the shared bindings since plan 273), the Godot counterpart of the Unity host's <c>HandleQuicksave</c> / <c>HandleQuickload</c>: F5 writes the
/// save point <see cref="GameFolder.QuicksaveName"/> of the active game through the shared <see cref="FlightSavePoint"/> (so the Unity head loads it),
/// F9 asks <see cref="BootFlow"/> to rebuild the flight from it, as the Unity head reloads its scene.
/// </summary>
public sealed class QuickSave
{
    private readonly GameFolder _folder;
    private readonly Func<DemoFreePlaySession?> _session;
    private readonly Func<FlightCameraPose?> _camera;
    private readonly Action<string> _message;
    private readonly Action<string, string> _requestLoad;
    private readonly Action<string> _log;
    private readonly Dictionary<string, bool> _previous = new();

    /// <param name="folder">The saves root the games live in.</param>
    /// <param name="activeGame">The slug of the game the flight belongs to, or null (F5 then uses the sandbox game).</param>
    /// <param name="session">The running session.</param>
    /// <param name="camera">The flight camera's pose to keep beside the save.</param>
    /// <param name="message">Where the player's line goes (the HUD toast).</param>
    /// <param name="requestLoad">Asks the boot flow to enter a save point (game slug, save point name).</param>
    /// <param name="log">The console.</param>
    public QuickSave(
        GameFolder folder, string? activeGame, Func<DemoFreePlaySession?> session, Func<FlightCameraPose?> camera,
        Action<string> message, Action<string, string> requestLoad, Action<string> log)
    {
        _folder = folder;
        ActiveGame = activeGame;
        _session = session;
        _camera = camera;
        _message = message;
        _requestLoad = requestLoad;
        _log = log;
    }

    /// <summary>Raised after F5 wrote the save point.</summary>
    public event Action? Saved;

    /// <summary>Raised when F9 found a quicksave and asked the boot flow to enter it.</summary>
    public event Action? LoadRequested;

    /// <summary>The saves root the games live in.</summary>
    public GameFolder Folder => _folder;

    /// <summary>The slug of the game the flight belongs to; null until the first F5 creates or finds the sandbox game.</summary>
    public string? ActiveGame { get; private set; }

    /// <summary>The keys of the quicksave and quickload actions (plan 273: the shared bindings; F5 and F9 unless the player rebound them).</summary>
    public KeyBindings Bindings { get; set; } = new(null);

    /// <summary>Reads the quicksave and quickload keys (one edge each per frame). Call once per frame.</summary>
    public void Poll()
    {
        if (Edge("flight.quicksave"))
            Save();
        if (Edge("flight.quickload"))
            Load();
    }

    /// <summary>Plan 788: the scene the game is in, written into every save's sidecar so a resume returns to it (<see cref="FlightSavePoint.SpaceCentreMode"/> in the hub); null means flight.</summary>
    public Func<string>? ModeName { get; set; }

    private string Mode => ModeName?.Invoke() ?? FlightSavePoint.FlightMode;

    /// <summary>Plan 1704: the mod set loaded in this process, which every save writes as the game's mod list (so a load with the same mods is not asked about); null leaves the list as it is.</summary>
    public Func<Periapsis.Data.Content.ModSet?>? LoadedMods { get; set; }

    private Periapsis.Data.Content.ModSet? Mods => LoadedMods?.Invoke();

    /// <summary>Plan 850: the UT of the last save this flight wrote (any kind), null until one is written.</summary>
    public double? LastSavedUt { get; set; }

    /// <summary>Plan 850: UT seconds past the last save below which nothing counts as lost.</summary>
    public const double UnsavedEpsilonSeconds = 1.0;

    /// <summary>Plan 850: whether leaving for another save would lose progress: nothing saved yet, or the clock is past the last save.</summary>
    public bool HasUnsavedProgress => _session() is { } s && (LastSavedUt is not { } saved || s.UniversalTime - saved > UnsavedEpsilonSeconds);

    /// <summary>The autosave cadence (plan 310: the shared <see cref="AutosavePolicy"/>, 300 s of real play time unless a harness run shortens it).</summary>
    public AutosavePolicy AutosavePolicy { get; } = new();

    /// <summary>Raised after an autosave wrote the persistent save point, with the reason (<c>interval</c>, <c>quit</c>, <c>space centre</c>).</summary>
    public event Action<string>? Autosaved;

    /// <summary>
    /// Counts <paramref name="seconds"/> of real play time (not scaled by time warp) and autosaves when the interval is due (plan 310). Call once per flight frame
    /// that steps, with that frame's real duration. False when nothing was due or nothing was written.
    /// </summary>
    public bool Tick(double seconds) => AutosavePolicy.Tick(seconds) && Autosave(AutosavePolicy.IntervalReason);

    /// <summary>
    /// Writes the game's <see cref="GameFolder.PersistentName"/> save point (what the Unity host's autosave writes), into the active game only. False, and nothing
    /// written, when the flight belongs to no game (a run started from the command line): this head never invents a game to save into (plan 273).
    /// </summary>
    /// <param name="reason">Said in the log.</param>
    public bool Autosave(string reason)
    {
        var session = _session();
        var result = FlightSaveService.Autosave(_folder, ActiveGame, createSandboxIfNone: false, skipWhenNoVessels: false, session, _camera(), Mode, Mods);
        if (result.Outcome == FlightSaveOutcome.Failed)
            _log($"[Periapsis.Godot] Autosave ({reason}) failed: {result.Error}");
        if (!result.Saved)
            return false;
        _log($"[Periapsis.Godot] Autosaved ({reason}) to game '{ActiveGame}' at UT {session!.UniversalTime:F1}");
        LastSavedUt = session.UniversalTime;
        // Plan 649: not when the scene is about to be torn down (the picture is read two frames later).
        if (reason is not ("quit" or "main menu"))
            RequestThumbnail(GameFolder.PersistentName);
        Autosaved?.Invoke(reason);
        return true;
    }

    /// <summary>Plan 402: the game's difficulty, read for the quicksave and quickload permissions. Null allows both.</summary>
    public Func<Periapsis.Sim.Career.GameDifficulty>? Difficulty { get; set; }

    /// <summary>The line shown when F5 is pressed in a game whose difficulty does not allow quicksaves.</summary>
    public static string QuicksaveRefused => Txt.Get("#PERI_qs_quicksave_refused");

    /// <summary>The line shown when F9 is pressed in a game whose difficulty does not allow quickloads.</summary>
    public static string QuickloadRefused => Txt.Get("#PERI_qs_quickload_refused");

    /// <summary>The F5 action. True when the save point was written.</summary>
    public bool Save()
    {
        if (Difficulty?.Invoke() is { AllowQuicksave: false })
        {
            _message(QuicksaveRefused);
            return false;
        }
        var session = _session();
        var result = FlightSaveService.Quicksave(_folder, ActiveGame, session, _camera(), Mode, Mods);
        if (result.Outcome == FlightSaveOutcome.Skipped)
            return false;
        ActiveGame = result.GameSlug;
        _message(result.Message!);
        if (!result.Saved)
        {
            _log("[Periapsis.Godot] Quicksave failed: " + result.Error);
            return false;
        }
        _log($"[Periapsis.Godot] Quicksaved to game '{ActiveGame}' at UT {session!.UniversalTime:F1}");
        LastSavedUt = session.UniversalTime;
        RequestThumbnail(GameFolder.QuicksaveName);
        Saved?.Invoke();
        return true;
    }

    /// <summary>Plan 532: whether the active game already has a save point under the cleaned form of <paramref name="typed"/>.</summary>
    public bool NamedSaveExists(string typed)
    {
        var name = SavePointNames.Sanitize(typed);
        return ActiveGame is { Length: > 0 } slug && name.Length > 0 && SavePointNames.Exists(_folder, slug, name);
    }

    /// <summary>Plan 532: the pause menu's "Save as": writes the save point named <paramref name="typed"/> into the active game. The result's message is the player's line.</summary>
    public FlightSaveResult NamedSave(string typed)
    {
        var result = FlightSaveService.NamedSave(_folder, ActiveGame, typed, _session(), _camera(), Mode, Mods);
        if (result.Message is not null)
            _message(result.Message);
        if (result.Outcome == FlightSaveOutcome.Failed)
            _log("[Periapsis.Godot] Named save failed: " + result.Error);
        else if (result.Saved)
        {
            _log($"[Periapsis.Godot] Saved '{SavePointNames.Sanitize(typed)}' to game '{ActiveGame}'");
            LastSavedUt = _session()?.UniversalTime;
            RequestThumbnail(SavePointNames.Sanitize(typed));
        }
        return result;
    }

    /// <summary>Plan 649: asks for the picture of the view as it is now (no interface in it) to be written beside the save point <paramref name="point"/> of the active game.</summary>
    public Func<string, string, bool>? Thumbnail { get; set; }

    private void RequestThumbnail(string point)
    {
        if (Thumbnail is null || ActiveGame is not { Length: > 0 } slug)
            return;
        try
        {
            Thumbnail(slug, point);
        }
        catch (Exception ex)
        {
            _log("[Periapsis.Godot] Thumbnail request failed: " + ex.Message);
        }
    }

    /// <summary>The F9 action. True when a quicksave exists and the boot flow was asked to enter it.</summary>
    public bool Load()
    {
        if (Difficulty?.Invoke() is { AllowQuickload: false })
        {
            _message(QuickloadRefused);
            return false;
        }
        var found = FlightSaveService.Quickload(_folder, ActiveGame);
        if (!found.Found)
        {
            _message(found.Message);
            return false;
        }
        LoadRequested?.Invoke();
        _requestLoad(found.GameSlug!, GameFolder.QuicksaveName);
        return true;
    }

    /// <summary>True on the frame an action's key goes down. Call once per action per frame.</summary>
    private bool Edge(string actionId)
    {
        var now = Bindings.IsHeld(actionId);
        _previous.TryGetValue(actionId, out var was);
        _previous[actionId] = now;
        return now && !was;
    }
}
