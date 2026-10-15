// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// F5 quicksave and F9 quickload (plan 272), the Godot counterpart of the Unity host's <c>HandleQuicksave</c> / <c>HandleQuickload</c>: F5 writes the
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
    private readonly Dictionary<Key, bool> _previous = new();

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

    /// <summary>Reads F5 and F9 (one edge each per frame). Call once per frame.</summary>
    public void Poll()
    {
        if (Edge(Key.F5))
            Save();
        if (Edge(Key.F9))
            Load();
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

    /// <summary>True on the frame a key goes down. Call once per key per frame.</summary>
    private bool Edge(Key key)
    {
        var now = Input.IsKeyPressed(key);
        _previous.TryGetValue(key, out var was);
        _previous[key] = now;
        return now && !was;
    }
}
