// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using System;
using System.IO;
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
        /// Root directory for saves, by OS (ADR-015; the rules live in <see cref="SavesLocation"/>):
        /// Windows <c>%LOCALAPPDATA%\Periapsis\Saves</c>; macOS <c>~/Library/Application Support/Periapsis/Saves</c>;
        /// Linux <c>$XDG_DATA_HOME/Periapsis/Saves</c>, else <c>~/.local/share/Periapsis/Saves</c>.
        /// Same product folder as <c>UnityCachePathProvider</c>, no company segment. Created on demand by save operations.
        /// </summary>
        public static string SavesRoot
        {
            get
            {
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

        /// <summary>Display name of the game used when the world is reached without the start menu.</summary>
        public const string SandboxName = "Sandbox";

        /// <summary>
        /// The existing "Sandbox" game, or a new one when there is none. Reusing it keeps Editor Play
        /// sessions and harness launches from leaving a new, usually empty, game behind each time
        /// (owner, 2026-10-08).
        /// </summary>
        public static string FindOrCreateSandbox(GameFolder folder)
        {
            foreach (var g in folder.EnumerateGames())
                if (string.Equals(g.Info.Name, SandboxName, System.StringComparison.OrdinalIgnoreCase))
                    return g.Slug;
            return folder.CreateGame(SandboxName);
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

            var session = host.Session;
            if (session == null) return "Session not available.";

            var world = session.World;
            if (world == null) return "World not available.";

            try
            {
                session.PrepareWorldForSave();
                var saveText = world.ToFlightSaveText();

                // Camera state — presentation, lives here not in the sim's save text (ADR-002).
                string cameraCfg = null;
                var solarCam = host.GetComponent<SolarSystemCamera>();
                if (solarCam != null)
                {
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    cameraCfg =
                        "orbitMetres = " + solarCam.orbitMetres.ToString("R", inv) + "\n" +
                        "pitch = " + solarCam.pitch.ToString("R", inv) + "\n" +
                        "yaw = " + solarCam.yaw.ToString("R", inv) + "\n";
                }

                var meta = new GameSave(
                    world.UniversalTime,
                    world.Vessels.Count,
                    WorldState.CurrentMode.ToString());

                var folder = GetGameFolder();
                folder.WriteSavePoint(gameSlug, savePointName, saveText, meta, cameraCfg);

                return null;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return ex.Message;
            }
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

        /// <summary>Flight camera pose saved beside a save point (051).</summary>
        public struct CameraPose
        {
            public double OrbitMetres;
            public float Pitch;
            public float Yaw;
        }

        /// <summary>
        /// Parse a camera.cfg string (as returned by <see cref="GameFolder.ReadSavePointCamera"/>)
        /// into a <see cref="CameraPose"/>. Returns null when the string is null, empty, or
        /// unparseable.
        /// </summary>
        public static CameraPose? ParseCameraCfg(string cameraCfg)
        {
            if (string.IsNullOrEmpty(cameraCfg))
                return null;
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var values = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var line in cameraCfg.Split('\n'))
                {
                    var eq = line.IndexOf('=');
                    if (eq > 0)
                        values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (values.TryGetValue("orbitMetres", out var o) && double.TryParse(o, System.Globalization.NumberStyles.Float, inv, out var orbit) && orbit > 0
                    && values.TryGetValue("pitch", out var p) && float.TryParse(p, System.Globalization.NumberStyles.Float, inv, out var pitch)
                    && values.TryGetValue("yaw", out var y) && float.TryParse(y, System.Globalization.NumberStyles.Float, inv, out var yaw))
                    return new CameraPose { OrbitMetres = orbit, Pitch = pitch, Yaw = yaw };
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to parse camera cfg: " + ex.Message);
            }
            return null;
        }
    }
}
