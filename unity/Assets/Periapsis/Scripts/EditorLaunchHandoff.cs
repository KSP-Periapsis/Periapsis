// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Single payload value describing how the world scene should come up.
    /// Returned by ConsumePendingRequest; written by editors and boot flow scripts
    /// that need the world scene to enter a specific mode and optionally load a craft
    /// or resume a saved game.
    /// </summary>
    /// <summary>Where a launched craft starts: the pad, or the runway.</summary>
    public enum LaunchSite
    {
        /// <summary>Stood on its tail on the launch pad — the assembly building's launch.</summary>
        Pad = 0,

        /// <summary>Lying level on the runway — the spaceplane hangar's launch.</summary>
        Runway = 1,
    }

    public struct WorldEntryIntent
    {
        /// <summary>Target mode the world scene should adopt after starting.</summary>
        public readonly WorldMode Mode;

        /// <summary>
        /// Which launch site a Flight intent starts at. Meaningless for SpaceCenter and resume
        /// intents, which do not place a craft.
        /// </summary>
        public readonly LaunchSite Site;

        /// <summary>
        /// Absolute craft path to load when Mode is Flight. Null or empty when Mode
        /// is SpaceCenter or no craft is associated with this intent.
        /// </summary>
        public readonly string CraftPath;

        /// <summary>
        /// Slug of the game to resume when Mode is Flight and IsResume is true.
        /// Null when Mode is SpaceCenter or no save is associated with this intent.
        /// </summary>
        public readonly string GameSlug;

        /// <summary>
        /// Name of the save point to resume (e.g. "persistent", "quicksave").
        /// Null when not a resume intent.
        /// </summary>
        public readonly string SavePointName;

        /// <summary>
        /// True when this intent represents a resume operation (loading a saved game)
        /// rather than launching a craft or entering the space center.
        /// </summary>
        public readonly bool IsResume;

        public WorldEntryIntent(WorldMode mode, string craftPath, LaunchSite site = LaunchSite.Pad)
        {
            Mode = mode;
            CraftPath = craftPath;
            Site = site;
            GameSlug = null;
            SavePointName = null;
            IsResume = false;
        }

        private WorldEntryIntent(WorldMode mode, string gameSlug, string savePointName)
        {
            Mode = mode;
            CraftPath = null;
            Site = LaunchSite.Pad;
            GameSlug = gameSlug;
            SavePointName = savePointName;
            IsResume = true;
        }

        /// <summary>True when an intent exists and has a non-empty craft path.</summary>
        public bool HasCraft => !string.IsNullOrEmpty(CraftPath);

        /// <summary>Create a resume intent for the given game and save point.</summary>
        public static WorldEntryIntent CreateResume(string gameSlug, string savePointName)
        {
            return new WorldEntryIntent(WorldMode.Flight, gameSlug, savePointName);
        }
    }

    /// <summary>
    /// Static consume-once handoff for world-entry state across the scene boundary.
    /// Producers: <see cref="VesselEditor.EditorLaunchUI"/> (Flight), boot flow scripts
    /// (SpaceCenter), and any future entry point. Consumer: <see cref="DemoFreePlayHost.Start"/>,
    /// which reads the target mode and optional craft path to decide whether to spawn a vessel.
    /// Clears on read to prevent stale reuse on subsequent scene loads.
    /// </summary>
    public static class EditorLaunchHandoff
    {
        private static WorldEntryIntent _pending;

        /// <summary>
        /// Plan 071c: seats chosen in the vessel editor, by the part's index in the draft (the craft
        /// file's part order) → crew names, or null for the default fill. Not saved into the craft file;
        /// read by the flight host at launch.
        /// </summary>
        public static System.Collections.Generic.IReadOnlyDictionary<int, System.Collections.Generic.IReadOnlyList<string>> CrewManifestByPartIndex { get; set; }

        /// <summary>
        /// Set the absolute craft path to be launched into Flight mode. Call before
        /// loading the world scene; behaviourally identical to the original RequestLaunch
        /// overload — set a craft path and load the flight scene.
        /// </summary>
        public static void RequestLaunch(
            string absoluteCraftPath, LaunchSite site = LaunchSite.Pad)
        {
            _pending = new WorldEntryIntent(WorldMode.Flight, absoluteCraftPath, site);
        }

        /// <summary>
        /// Prepare a Space Center hub entry. The world scene will start with zero vessels;
        /// a later component handles building the complex and enabling its camera rig.
        /// Call before loading the world scene.
        /// </summary>
        public static void RequestSpaceCenter()
        {
            _pending = new WorldEntryIntent(WorldMode.SpaceCenter, null);
        }

        /// <summary>
        /// Prepare a resume intent to load a saved game from the given game and save point.
        /// The world scene will reconstruct the vessels and world state from the save.
        /// Call before loading the world scene.
        /// </summary>
        public static void RequestResume(string gameSlug, string savePointName)
        {
            _pending = WorldEntryIntent.CreateResume(gameSlug, savePointName);
        }

        /// <summary>
        /// Consume the pending world-entry request (if any) and clear it. Returns an empty
        /// result when nothing is pending. Call once in <c>DemoFreePlayHost.Start()</c>
        /// before the existing craft-path resolution logic.
        /// </summary>
        public static WorldEntryIntent ConsumePendingRequest()
        {
            var req = _pending;
            _pending = default;
            return req;
        }

        /// <summary>
        /// Legacy accessor: returns the pending craft path only when the intent is Flight.
        /// Deprecated in favour of <see cref="ConsumePendingRequest"/>; kept so callers that
        /// have already been updated in prior parts compile without change.
        /// </summary>
        public static string ConsumePendingCraftPath()
        {
            var req = ConsumePendingRequest();
            if (req.Mode == WorldMode.Flight && req.HasCraft)
                return req.CraftPath;
            return null;
        }
    }
}
