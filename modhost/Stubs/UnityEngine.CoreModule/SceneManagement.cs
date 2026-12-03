// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace UnityEngine.SceneManagement
{
    /// <summary>Plan 1758: the scene manager. The host runs one scene (the flight); loading another is not modelled, so the subscribers of
    /// <c>sceneLoaded</c> are kept and never called [H].</summary>
    public static class SceneManager
    {
        private static UnityEngine.Events.UnityAction<Scene, LoadSceneMode> _sceneLoaded;

        public static Scene GetActiveScene() => new Scene { name = "Flight" };

        public static int sceneCount => 1;

        public static event UnityEngine.Events.UnityAction<Scene, LoadSceneMode> sceneLoaded
        {
            add => _sceneLoaded += value;
            remove => _sceneLoaded -= value;
        }
    }

    /// <summary>Plan 1758: how a scene loads (none is loaded by a mod here).</summary>
    public enum LoadSceneMode
    {
        Single = 0,
        Additive = 1,
    }

    /// <summary>Plan 1758: a loaded scene's handle, as a mod's type names it (KSPDev's UI sound player holds one). Nothing is loaded: the flight scene
    /// is the only scene the host runs, so the handle reports that scene's name and no build index [H].</summary>
    public struct Scene
    {
        public string name { get; set; }

        public int buildIndex => -1;

        public bool isLoaded => true;

        public bool IsValid() => !string.IsNullOrEmpty(name);

        /// <summary>Plan 1865 (KIS's main-menu tweaks walk the roots): the host keeps no scene graph of its own, so no root object is listed [H].</summary>
        public GameObject[] GetRootGameObjects() => System.Array.Empty<GameObject>();
    }
}
