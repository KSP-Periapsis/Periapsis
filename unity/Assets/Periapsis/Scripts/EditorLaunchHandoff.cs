namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Static consume-once handoff for the absolute craft path across the scene boundary
    /// from VesselEditor to FreePlay. Set by EditorLaunchUI before loading FreePlay,
    /// consumed once by DemoFreePlayHost.Start() to override the serialized craftPath field.
    /// Clears on read to prevent stale reuse on subsequent FreePlay entries.
    /// </summary>
    public static class EditorLaunchHandoff
    {
        private static string _pendingCraftPath;

        /// <summary>
        /// Set the absolute craft path to be launched. Call before loading the FreePlay scene.
        /// </summary>
        public static void RequestLaunch(string absoluteCraftPath)
        {
            _pendingCraftPath = absoluteCraftPath;
        }

        /// <summary>
        /// Consume the pending craft path (if any) and clear it. Returns null if no launch was pending.
        /// Call once in DemoFreePlayHost.Start() before the existing craftPath resolution.
        /// </summary>
        public static string ConsumePendingCraftPath()
        {
            var path = _pendingCraftPath;
            _pendingCraftPath = null;
            return path;
        }
    }
}
