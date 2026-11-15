// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>What a save asked of <see cref="FlightSaveService"/> came to.</summary>
public enum FlightSaveOutcome
{
    /// <summary>Nothing was written and nothing is wrong (no session, no game to save into, nothing flying).</summary>
    Skipped,

    /// <summary>The save point was written.</summary>
    Saved,

    /// <summary>The write failed; <see cref="FlightSaveResult.Error"/> says why.</summary>
    Failed,
}

/// <summary>The result of a save: what happened, which game it went into, and the line for the player.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="GameSlug">The game written to (or that would have been): the active game, or the sandbox one a save created. Null when skipped for want of a game.</param>
/// <param name="Error">Why the write failed; null otherwise.</param>
/// <param name="Message">The line for the HUD toast (a quicksave's "Quicksaved" or its failure); null for an autosave, which is silent.</param>
public readonly record struct FlightSaveResult(FlightSaveOutcome Outcome, string? GameSlug, string? Error, string? Message)
{
    /// <summary>True when the save point was written.</summary>
    public bool Saved => Outcome == FlightSaveOutcome.Saved;
}

/// <summary>What <see cref="FlightSaveService.Quickload"/> found.</summary>
/// <param name="Found">True when the game has a quicksave to enter.</param>
/// <param name="GameSlug">The game to load from; null when there is no active game.</param>
/// <param name="Message">When <paramref name="Found"/> is false, the line to show now; when true, the line to show once the flight is back.</param>
public readonly record struct QuickloadResult(bool Found, string? GameSlug, string Message);

/// <summary>
/// The flight-save orchestration both heads share (plan 310, moved out of the Unity host's <c>HandleQuicksave</c>, <c>HandleQuickload</c> and
/// <c>AutosaveFlight</c> and the Godot <c>QuickSave</c>): which game a save goes into, when a missing game is made, what is written, and the line the
/// player sees. What is in a save point is <see cref="FlightSavePoint"/>; when to autosave is <see cref="AutosavePolicy"/>.
/// </summary>
public static class FlightSaveService
{
    /// <summary>
    /// F5: writes the <see cref="GameFolder.QuicksaveName"/> save point into the active game, making (or finding) the sandbox game first when the flight
    /// belongs to none. Skipped when there is no session or world.
    /// </summary>
    /// <param name="folder">The saves root.</param>
    /// <param name="activeSlug">The slug of the game the flight belongs to, or null.</param>
    /// <param name="session">The running session.</param>
    /// <param name="camera">The camera pose to keep beside the save, or null.</param>
    /// <param name="modeName">The head's world-mode name for the sidecar.</param>
    /// <param name="mods">Plan 1704: the mod set loaded now, recorded as the game's mod list.</param>
    public static FlightSaveResult Quicksave(GameFolder folder, string? activeSlug, DemoFreePlaySession? session, FlightCameraPose? camera, string modeName = "Flight", Periapsis.Data.Content.ModSet? mods = null)
    {
        if (session?.World is null)
            return new FlightSaveResult(FlightSaveOutcome.Skipped, activeSlug, null, null);
        var slug = string.IsNullOrEmpty(activeSlug) ? folder.FindOrCreateSandbox() : activeSlug;
        var error = FlightSavePoint.Write(folder, slug, GameFolder.QuicksaveName, session, modeName, camera, mods);
        return error is null
            ? new FlightSaveResult(FlightSaveOutcome.Saved, slug, null, HudText.QuicksavedMessage)
            : new FlightSaveResult(FlightSaveOutcome.Failed, slug, error, HudText.QuicksaveFailedMessage(error));
    }

    /// <summary>
    /// Plan 532: the pause menu's "Save as": writes a save point named <paramref name="typedName"/> (made a safe file name by <see cref="SavePointNames.Sanitize"/>) into
    /// the active game. Skipped when there is no session or game; failed, with the reason in the message, for a name that is empty after cleaning or is one the game writes itself.
    /// </summary>
    /// <param name="folder">The saves root.</param>
    /// <param name="activeSlug">The slug of the game the flight belongs to, or null.</param>
    /// <param name="typedName">What the player typed.</param>
    /// <param name="session">The running session.</param>
    /// <param name="camera">The camera pose to keep beside the save, or null.</param>
    /// <param name="modeName">The head's world-mode name for the sidecar.</param>
    /// <param name="mods">Plan 1704: the mod set loaded now, recorded as the game's mod list.</param>
    public static FlightSaveResult NamedSave(GameFolder folder, string? activeSlug, string typedName, DemoFreePlaySession? session, FlightCameraPose? camera, string modeName = "Flight", Periapsis.Data.Content.ModSet? mods = null)
    {
        if (session?.World is null || string.IsNullOrEmpty(activeSlug))
            return new FlightSaveResult(FlightSaveOutcome.Skipped, activeSlug, null, null);
        var name = SavePointNames.Sanitize(typedName);
        if (name.Length == 0)
            return new FlightSaveResult(FlightSaveOutcome.Failed, activeSlug, "empty name", "Type a name to save under");
        if (SavePointNames.IsReserved(name))
            return new FlightSaveResult(FlightSaveOutcome.Failed, activeSlug, "reserved name", $"'{name}' is used by the game's own saves: pick another name");
        var error = FlightSavePoint.Write(folder, activeSlug, name, session, modeName, camera, mods);
        return error is null
            ? new FlightSaveResult(FlightSaveOutcome.Saved, activeSlug, null, $"Saved as {name}")
            : new FlightSaveResult(FlightSaveOutcome.Failed, activeSlug, error, "Save failed: " + error);
    }

    /// <summary>F9: whether the active game has a quicksave to enter, and the line for the player either way.</summary>
    public static QuickloadResult Quickload(GameFolder folder, string? activeSlug)
    {
        if (string.IsNullOrEmpty(activeSlug) || string.IsNullOrEmpty(folder.ReadSavePointSfs(activeSlug, GameFolder.QuicksaveName)))
            return new QuickloadResult(false, activeSlug, HudText.NoQuicksaveMessage);
        return new QuickloadResult(true, activeSlug, HudText.QuickloadedMessage);
    }

    /// <summary>The autosave: writes the <see cref="GameFolder.PersistentName"/> save point. Silent (no message).</summary>
    /// <param name="folder">The saves root.</param>
    /// <param name="activeSlug">The slug of the game the flight belongs to, or null.</param>
    /// <param name="createSandboxIfNone">True (the Unity head) to find or make the sandbox game when the flight belongs to none; false (the Godot head) to skip: a run started from the command line never gets a game invented for it.</param>
    /// <param name="skipWhenNoVessels">True to write nothing while the world holds no vessel (the Unity head's flight autosave).</param>
    /// <param name="session">The running session.</param>
    /// <param name="camera">The camera pose to keep beside the save, or null.</param>
    /// <param name="modeName">The head's world-mode name for the sidecar.</param>
    /// <param name="mods">Plan 1704: the mod set loaded now, recorded as the game's mod list.</param>
    public static FlightSaveResult Autosave(
        GameFolder folder, string? activeSlug, bool createSandboxIfNone, bool skipWhenNoVessels, DemoFreePlaySession? session, FlightCameraPose? camera, string modeName = "Flight", Periapsis.Data.Content.ModSet? mods = null)
    {
        if (session?.World is null || (skipWhenNoVessels && session.VesselCount == 0))
            return new FlightSaveResult(FlightSaveOutcome.Skipped, activeSlug, null, null);
        var slug = activeSlug;
        if (string.IsNullOrEmpty(slug))
        {
            if (!createSandboxIfNone)
                return new FlightSaveResult(FlightSaveOutcome.Skipped, null, null, null);
            slug = folder.FindOrCreateSandbox();
        }
        // Plan 850: the previous autosave moves down one place first (the last three are kept).
        folder.RotateAutosaves(slug);
        var error = FlightSavePoint.Write(folder, slug, GameFolder.PersistentName, session, modeName, camera, mods);
        return error is null
            ? new FlightSaveResult(FlightSaveOutcome.Saved, slug, null, null)
            : new FlightSaveResult(FlightSaveOutcome.Failed, slug, error, null);
    }
}
