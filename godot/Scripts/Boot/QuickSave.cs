// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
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

    /// <summary>
    /// Writes the game's <see cref="GameFolder.PersistentName"/> save point (what the Unity host's autosave writes), into the active game only. False, and nothing
    /// written, when the flight belongs to no game (a run started from the command line): this head never invents a game to save into (plan 273).
    /// </summary>
    /// <param name="reason">Said in the log.</param>
    public bool Autosave(string reason)
    {
        if (string.IsNullOrEmpty(ActiveGame) || _session() is not { } session)
            return false;
        var error = FlightSavePoint.Write(_folder, ActiveGame, GameFolder.PersistentName, session, "Flight", _camera());
        if (error is not null)
        {
            _log($"[Periapsis.Godot] Autosave ({reason}) failed: {error}");
            return false;
        }
        _log($"[Periapsis.Godot] Autosaved ({reason}) to game '{ActiveGame}' at UT {session.UniversalTime:F1}");
        return true;
    }

    /// <summary>The F5 action. True when the save point was written.</summary>
    public bool Save()
    {
        if (_session() is not { } session)
            return false;
        ActiveGame ??= _folder.FindOrCreateSandbox();
        var error = FlightSavePoint.Write(_folder, ActiveGame, GameFolder.QuicksaveName, session, "Flight", _camera());
        if (error is not null)
        {
            _message(HudText.QuicksaveFailedMessage(error));
            _log("[Periapsis.Godot] Quicksave failed: " + error);
            return false;
        }
        _message(HudText.QuicksavedMessage);
        _log($"[Periapsis.Godot] Quicksaved to game '{ActiveGame}' at UT {session.UniversalTime:F1}");
        Saved?.Invoke();
        return true;
    }

    /// <summary>The F9 action. True when a quicksave exists and the boot flow was asked to enter it.</summary>
    public bool Load()
    {
        if (string.IsNullOrEmpty(ActiveGame) || string.IsNullOrEmpty(_folder.ReadSavePointSfs(ActiveGame, GameFolder.QuicksaveName)))
        {
            _message(HudText.NoQuicksaveMessage);
            return false;
        }
        LoadRequested?.Invoke();
        _requestLoad(ActiveGame, GameFolder.QuicksaveName);
        return true;
    }

    /// <summary>True on the frame an action's key goes down. Call once per action per frame.</summary>
    private bool Edge(string actionId)
    {
        var key = Bindings.Resolve(actionId);
        var now = key != Key.None && Input.IsKeyPressed(key);
        _previous.TryGetValue(actionId, out var was);
        _previous[actionId] = now;
        return now && !was;
    }
}
