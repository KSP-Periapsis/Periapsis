// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using System;
using System.IO;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Thin Unity-side wrapper over <see cref="GameFolder"/>. Provides the saves root path
    /// (per OS, see <see cref="SavesRoot"/>) and a convenience method for saving
    /// the current flight state to a named save point within a game.
    /// <para>
    /// Callers that need to enumerate games, list save points, or manage craft files should
    /// call <see cref="GetGameFolder"/> and use <see cref="GameFolder"/>'s API directly.
    /// </para>
    /// </summary>
    public static class GameSaveService
    {
        /// <summary>
        /// Plan 272: replaces <see cref="SavesRoot"/> while set (null restores the OS location). Set by the harness so a test run never touches the
        /// player's games; the <c>PERIAPSIS_SAVES_ROOT</c> environment variable does the same for a whole Editor session.
        /// </summary>
        public static string SavesRootOverride { get; set; }

        /// <summary>
        /// Root directory for saves, by OS (ADR-015; the rules live in <see cref="SavesLocation"/>):
        /// Windows <c>%LOCALAPPDATA%\Periapsis\Saves</c>; macOS <c>~/Library/Application Support/Periapsis/Saves</c>;
        /// Linux <c>$XDG_DATA_HOME/Periapsis/Saves</c>, else <c>~/.local/share/Periapsis/Saves</c>.
        /// Same product folder as <c>UnityCachePathProvider</c>, no company segment. Created on demand by save operations.
        /// </summary>
        public static string SavesRoot
        {
            get
            {
                // Plan 272: a runtime override (the harness) or the PERIAPSIS_SAVES_ROOT variable replaces the root, so a test never touches the player's games.
                if (!string.IsNullOrWhiteSpace(SavesRootOverride))
                    return System.IO.Path.GetFullPath(SavesRootOverride.Trim());
                var fromEnvironment = Environment.GetEnvironmentVariable(SavesLocation.EnvSavesRoot);
                if (!string.IsNullOrWhiteSpace(fromEnvironment))
                    return System.IO.Path.GetFullPath(fromEnvironment.Trim());
                var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                // The Editor runs on its host OS whatever the build target is, so its own define comes first.
#if UNITY_EDITOR_WIN
                const SavesPlatform platform = SavesPlatform.Windows;
#elif UNITY_EDITOR_OSX
                const SavesPlatform platform = SavesPlatform.MacOS;
#elif UNITY_EDITOR_LINUX
                const SavesPlatform platform = SavesPlatform.Linux;
#elif UNITY_STANDALONE_WIN
                const SavesPlatform platform = SavesPlatform.Windows;
#elif UNITY_STANDALONE_OSX
                const SavesPlatform platform = SavesPlatform.MacOS;
#elif UNITY_STANDALONE_LINUX
                const SavesPlatform platform = SavesPlatform.Linux;
#else
                // Unknown platform: follow the Linux convention (XDG), the most portable of the three.
                const SavesPlatform platform = SavesPlatform.Linux;
#endif
                return SavesLocation.Resolve(platform, home, localAppData, xdgDataHome);
            }
        }

        /// <summary>
        /// Returns a <see cref="GameFolder"/> instance rooted at <see cref="SavesRoot"/>.
        /// Use this for all game/save-point/craft operations.
        /// </summary>
        public static GameFolder GetGameFolder()
        {
            return new GameFolder(SavesRoot);
        }

        /// <summary>
        /// The active game's slug. When the world was reached without the start menu (Editor
        /// Play, a craft launched straight from the vessel editor, the harness) a "Sandbox"
        /// game is created and made active, so there is always a game to hold craft and saves.
        /// </summary>
        public static string EnsureActiveGame()
        {
            var slug = WorldState.ActiveGameSlug;
            var folder = GetGameFolder();
            if (!string.IsNullOrEmpty(slug) && folder.TryGetGame(slug) != null)
                return slug;
            slug = FindOrCreateSandbox(folder);
            WorldState.ActiveGameSlug = slug;
            return slug;
        }

        /// <summary>Display name of the game used when the world is reached without the start menu (the rule is <see cref="GameFolder.SandboxName"/>).</summary>
        public const string SandboxName = GameFolder.SandboxName;

        /// <summary>
        /// The existing "Sandbox" game, or a new one when there is none (owner, 2026-10-08). The rule lives in
        /// <see cref="GameFolder.FindOrCreateSandbox"/> since plan 272.
        /// </summary>
        public static string FindOrCreateSandbox(GameFolder folder)
        {
            return folder.FindOrCreateSandbox();
        }

        /// <summary>The flight camera's pose to keep beside a save, or null when the host has no solar-system camera.</summary>
        public static FlightCameraPose? CameraPoseOf(DemoFreePlayHost host)
        {
            var solarCam = host != null ? host.GetComponent<SolarSystemCamera>() : null;
            return solarCam != null ? new FlightCameraPose(solarCam.orbitMetres, solarCam.pitch, solarCam.yaw) : (FlightCameraPose?)null;
        }

        /// <summary>
        /// Shared save routine used by autosave, quicksave, and the Esc-menu Save button.
        /// Prepares the world, writes the save point (persistent.sfs + camera + meta) into the
        /// given game. Returns null on success, or a human-readable reason on failure.
        /// </summary>
        public static string SaveToSlot(string gameSlug, string savePointName, DemoFreePlayHost host)
        {
            if (string.IsNullOrEmpty(gameSlug)) return "No game slug.";
            if (string.IsNullOrEmpty(savePointName)) return "No save point name.";
            if (host == null) return "No flight host.";

            // Camera state — presentation, lives here not in the sim's save text (ADR-002).
            var camera = CameraPoseOf(host);

            // Plan 272: which files a save point holds, and how, is FlightSavePoint (shared with the Godot head).
            var error = FlightSavePoint.Write(GetGameFolder(), gameSlug, savePointName, host.Session, WorldState.CurrentMode.ToString(), camera);
            if (error != null)
                Debug.LogError("[Periapsis.GameSaveService] Save failed: " + error);
            return error;
        }

        /// <summary>
        /// Slugify a display name: lowercase, non-alphanumerics become hyphens,
        /// collapse multiple hyphens into one, trim hyphens from ends.
        /// Delegates to <see cref="GameFolder.Slugify"/>.
        /// </summary>
        public static string Slugify(string name)
        {
            return GameFolder.Slugify(name);
        }
    }
}
