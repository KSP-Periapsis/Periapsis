// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

namespace Periapsis.UnityIntegration.Editor
{
    /// <summary>
    /// Editor tool for automated staging tests via MCP (plan 045).
    /// Uses EditorPrefs to survive domain reload, sets up the launch handoff
    /// before DemoFreePlayHost.Start() consumes it.
    /// </summary>
    [InitializeOnLoad]
    public static class StagingTestRunner
    {
        private const string CraftPathKey = "Periapsis.StagingTest.CraftPath";

        static StagingTestRunner()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            // ExitingEditMode runs BEFORE domain reload and scene reload,
            // so the handoff is set before Start() consumes it.
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                var craftPath = EditorPrefs.GetString(CraftPathKey, "");
                if (!string.IsNullOrEmpty(craftPath))
                {
                    EditorPrefs.DeleteKey(CraftPathKey);
                    EditorLaunchHandoff.RequestLaunch(craftPath, LaunchSite.Pad);
                    Debug.Log("[StagingTest] Launch handoff set for: " + craftPath);
                }
            }
        }

        /// <summary>
        /// Request a staging test launch. Call from RunCommand before entering play mode.
        /// The craft will be auto-launched when play mode starts.
        /// </summary>
        public static void RequestStagingTest(string craftPath)
        {
            EditorPrefs.SetString(CraftPathKey, craftPath);
            Debug.Log("[StagingTest] Queued craft for staging test: " + craftPath);
        }
    }
}
#endif
