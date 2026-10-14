// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Periapsis.Data.Model;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Wrapper for a loaded part instance.
    /// Holds the part config, model data, and Unity GameObject.
    /// </summary>
    public class PartInstance
    {
        public ConfigFile Config { get; }
        public ModelExtract Model { get; }
        public GameObject GameObject { get; }

        public PartInstance(ConfigFile config, ModelExtract model, GameObject gameObject)
        {
            Config = config;
            Model = model;
            GameObject = gameObject;
        }

        /// <summary>Show the part (enable renderer).</summary>
        public void Show()
        {
            if (GameObject != null)
                GameObject.SetActive(true);
        }

        /// <summary>Hide the part (disable renderer).</summary>
        public void Hide()
        {
            if (GameObject != null)
                GameObject.SetActive(false);
        }

        /// <summary>Destroy the part GameObject.</summary>
        public void Destroy()
        {
            if (GameObject != null)
            {
                Object.Destroy(GameObject);
            }
        }

        /// <summary>
        /// Search the part's GameObject hierarchy for a child with the given name.
        /// Uses direct child lookup first, then falls back to recursive search.
        /// Returns null if not found.
        /// </summary>
        public Transform FindChildByName(string name)
        {
            if (GameObject == null || string.IsNullOrEmpty(name))
                return null;

            // Direct child search (fast path)
            var direct = GameObject.transform.Find(name);
            if (direct != null)
                return direct;

            // Recursive search for deeper hierarchy
            return FindChildRecursive(GameObject.transform, name);
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name)
                    return child;
                var found = FindChildRecursive(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        /// <summary>
        /// Extract the PartDefinition from the stored ConfigFile.
        /// Returns null when the config has no matching PART node.
        /// </summary>
        public PartDefinition GetPartDefinition()
        {
            if (Config == null)
                return null;
            var catalogue = PartCatalogue.FromConfigFile(Config);
            var goName = GameObject != null ? GameObject.name : null;
            if (goName != null && catalogue.TryGet(goName, out var def))
                return def;
            // Fallback: return first definition
            return catalogue.Parts.Count > 0 ? catalogue.Parts[0] : null;
        }
    }
}
