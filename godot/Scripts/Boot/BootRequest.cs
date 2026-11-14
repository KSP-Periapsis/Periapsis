// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>
/// What <see cref="BootFlow"/> asks <see cref="Boot"/> to enter (plan 272): the install, the saves root, and either a save point to resume or a craft to
/// launch. A boot with no request reads the command line itself (the harness path).
/// </summary>
/// <param name="InstallRoot">The valid install folder.</param>
/// <param name="SavesRoot">The folder the games live in (a temp folder in a harness run).</param>
/// <param name="GameSlug">The active game, null when the run has none yet (F5 then uses the sandbox game).</param>
/// <param name="SavePointName">The save point to resume, null to launch <paramref name="CraftPath"/> on the pad.</param>
/// <param name="CraftPath">The craft to launch for a new game; null for the head's default craft.</param>
/// <param name="StartMessage">A line to show on the HUD when the flight comes up (the quickload's "Quickloaded"), or null.</param>
/// <param name="Expectation">Set by the quicksave harness across the F9 reload: what the restored session must match.</param>
/// <param name="SpaceCentre">Plan 273: enter the space-centre hub with no vessel (a new game) instead of launching <paramref name="CraftPath"/>.</param>
/// <param name="RewindCareer">Plan 850: a load from the pause menu or F9 puts the career state back as the save point had it, the autosave's included; the start menu's Continue and list leave it false and keep the game's current career files.</param>
/// <param name="Fallback">Plan 1657: this request is the way out of a load that failed (the game's persistent save, entered at the space centre); a failure of it goes to the start menu.</param>
/// <param name="LoadError">Plan 1657: why the load before this one failed, posted as a message the player sees when the scene comes up.</param>
public sealed record BootRequest(
    string InstallRoot,
    string SavesRoot,
    string? GameSlug,
    string? SavePointName,
    string? CraftPath,
    string? StartMessage = null,
    QuickSaveExpectation? Expectation = null,
    bool SpaceCentre = false,
    bool RewindCareer = false,
    bool Fallback = false,
    string? LoadError = null);
