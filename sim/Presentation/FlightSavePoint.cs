// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>What <see cref="FlightSavePoint.Read"/> found: the flight-state text and the camera pose beside it, if any.</summary>
public sealed record FlightSavePointContent(string SfsText, FlightCameraPose? Camera);

/// <summary>
/// Which files a save point holds and how they are composed (plan 272, moved out of the Unity <c>GameSaveService.SaveToSlot</c>): the
/// flight-state text of the world, the sidecar (UT, vessel count, mode) and, when the head has one, the camera pose. Both heads call
/// this, so a save written by one loads in the other.
/// </summary>
public static class FlightSavePoint
{
    /// <summary>
    /// Prepares the session's world for a save and writes the save point into the game. Returns null on success, or a human-readable reason.
    /// </summary>
    /// <param name="folder">The saves root the game lives in.</param>
    /// <param name="gameSlug">The game's slug.</param>
    /// <param name="savePointName">The save point name (<see cref="GameFolder.QuicksaveName"/> for F5).</param>
    /// <param name="session">The running session.</param>
    /// <param name="modeName">The head's world-mode name for the sidecar (<c>Flight</c>, <c>SpaceCenter</c>).</param>
    /// <param name="camera">The camera pose to keep beside the save; null writes no camera file.</param>
    public static string? Write(
        GameFolder folder, string gameSlug, string savePointName, DemoFreePlaySession? session, string modeName, FlightCameraPose? camera)
    {
        if (string.IsNullOrEmpty(gameSlug)) return "No game slug.";
        if (string.IsNullOrEmpty(savePointName)) return "No save point name.";
        if (session is null) return "Session not available.";
        var world = session.World;
        if (world is null) return "World not available.";
        try
        {
            session.PrepareWorldForSave();
            var saveText = world.ToFlightSaveText();
            var meta = new GameSave(world.UniversalTime, world.Vessels.Count, modeName);
            folder.WriteSavePoint(gameSlug, savePointName, saveText, meta, camera?.ToCfg());
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The save point's flight-state text and camera pose, or null when the save point has no readable flight state.</summary>
    public static FlightSavePointContent? Read(GameFolder folder, string gameSlug, string savePointName)
    {
        var text = folder.ReadSavePointSfs(gameSlug, savePointName);
        if (string.IsNullOrEmpty(text))
            return null;
        return new FlightSavePointContent(text!, FlightCameraPose.TryParse(folder.ReadSavePointCamera(gameSlug, savePointName)));
    }
}
