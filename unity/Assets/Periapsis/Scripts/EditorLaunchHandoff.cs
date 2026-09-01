// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Single payload value describing how the world scene should come up.
    /// Returned by ConsumePendingRequest; written by editors and boot flow scripts
    /// that need the world scene to enter a specific mode and optionally load a craft.
    /// </summary>
    public struct WorldEntryIntent
    {
        /// <summary>Target mode the world scene should adopt after starting.</summary>
        public readonly WorldMode Mode;

        /// <summary>
        /// Absolute craft path to load when Mode is Flight. Null or empty when Mode
        /// is SpaceCenter or no craft is associated with this intent.
        /// </summary>
        public readonly string CraftPath;

        public WorldEntryIntent(WorldMode mode, string craftPath)
        {
            Mode = mode;
            CraftPath = craftPath;
        }

        /// <summary>True when an intent exists and has a non-empty craft path.</summary>
        public bool HasCraft => !string.IsNullOrEmpty(CraftPath);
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
        /// Set the absolute craft path to be launched into Flight mode. Call before
        /// loading the world scene; behaviourally identical to the original RequestLaunch
        /// overload — set a craft path and load the flight scene.
        /// </summary>
        public static void RequestLaunch(string absoluteCraftPath)
        {
            _pending = new WorldEntryIntent(WorldMode.Flight, absoluteCraftPath);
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
