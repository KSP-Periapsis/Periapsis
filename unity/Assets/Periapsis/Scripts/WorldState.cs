// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The mode the player is currently in. Each mode controls its own camera rig,
    /// time-warp ladder behaviour, and whether a vessel is visible or controlled.
    /// </summary>
    public enum WorldMode
    {
        /// <summary>Space Center hub: standing view at a body-fixed surface complex.</summary>
        SpaceCenter,

        /// <summary>Free-play flight: solar-system-scale camera over vessels and bodies.</summary>
        Flight
    }

    /// <summary>
    /// Static, process-lifetime store of world-entry state. Not a MonoBehaviour
    /// and no DontDestroyOnLoad — mirrors how <see cref="EditorLaunchHandoff"/>
    /// already holds cross-scene state. Set by boot flow (LoadingSceneManager),
    /// editor handoff, or test toggles; read by DemoFreePlayHost and later
    /// controller scripts to know which subsystems are active.
    /// </summary>
    public static class WorldState
    {
        private static WorldMode _currentMode = WorldMode.Flight;
        private static string _selectedCraftPath;
        private static LaunchSite _lastLaunchSite = LaunchSite.Pad;
        private static string _activeGameSlug;
        private static string _activeSavePointName;

        /// <summary>
        /// Current world mode. Changed when entering/exiting the space center hub.
        /// Default is Flight because this part leaves the existing path unchanged.
        /// </summary>
        public static WorldMode CurrentMode
        {
            get => _currentMode;
            internal set => _currentMode = value;
        }

        /// <summary>
        /// Absolute path to the player's selected craft. Null or empty when no craft is
        /// selected. Set by the editor handoff and consumed by DemoFreePlayHost.
        /// </summary>
        public static string SelectedCraftPath
        {
            get => _selectedCraftPath;
            set => _selectedCraftPath = value;
        }

        /// <summary>
        /// The building the currently active vessel was launched from — the pad (VAB) or the
        /// runway (SPH). Set alongside <see cref="SelectedCraftPath"/> at every spawn (initial
        /// launch, resume, and revert-to-launch-site), and read back by Revert so a runway launch
        /// reverts onto the runway rather than always onto the pad.
        /// <para>
        /// CORRECTION: this field existed before as <c>LaunchSiteType LaunchSite</c>, declared
        /// "currently only Pad is supported" and never read anywhere — runway support landed via a
        /// separate, scene-handoff-only enum (<see cref="LaunchSite"/> in
        /// <c>EditorLaunchHandoff</c>) that nothing carried forward past the initial spawn. That gap
        /// is exactly why Revert always went to the pad even for a runway launch. Repurposed rather
        /// than left to rot alongside a second one.
        /// </para>
        /// </summary>
        public static LaunchSite LastLaunchSite
        {
            get => _lastLaunchSite;
            set => _lastLaunchSite = value;
        }

        /// <summary>
        /// The slug of the active game (set by every start-menu choice — New Game included,
        /// since a new game creates its directory up front). Used by in-game save operations
        /// to know which game folder to write into. Null only when the world scene is reached
        /// without going through the menu: a craft launched straight from the vessel editor,
        /// or a scene played directly in the Editor.
        /// </summary>
        public static string ActiveGameSlug
        {
            get => _activeGameSlug;
            set => _activeGameSlug = value;
        }

        /// <summary>
        /// The name of the save point that was loaded (e.g. "persistent", "quicksave").
        /// Set alongside <see cref="ActiveGameSlug"/> so quickload knows which save point
        /// to read back from. Null when no save was loaded.
        /// </summary>
        public static string ActiveSavePointName
        {
            get => _activeSavePointName;
            set => _activeSavePointName = value;
        }
    }
}
