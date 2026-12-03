// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;

namespace Periapsis.ModHost.Native.Engine
{
    /// <summary>
    /// Plan 1622 (not a loader literal): how the host builds a bundle's prefabs. An asset object is outside the scene (not found by name, not ticked) and
    /// its behaviours do not wake; <see cref="Object.Instantiate(Object)"/> of it makes a scene copy whose behaviours do.
    /// </summary>
    public static class AssetObjects
    {
        public static GameObject NewGameObject(string name, bool active)
        {
            var go = new GameObject(name, asset: true);
            go.SetActive(active);
            return go;
        }

        /// <summary>Adds a component to an asset object without waking it (a transform type replaces the object's transform).</summary>
        public static Component AddComponent(GameObject go, Type type) => go.AddComponent(type);
    }
}

namespace UnityEngine
{
    public partial class Object
    {
        /// <summary>Plan 1622: the first live scene component of a type (script reference: active objects only; asset objects are not in the scene).</summary>
        public static T FindObjectOfType<T>() where T : Object
        {
            var all = FindObjectsOfType<T>();
            return all.Length > 0 ? all[0] : null;
        }

        public static T[] FindObjectsOfType<T>() where T : Object
        {
            var list = new System.Collections.Generic.List<T>();
            foreach (var go in Periapsis.ModHost.Native.Engine.EngineRuntime.Current.Objects)
            {
                if (go.Destroyed || !go.activeInHierarchy)
                    continue;
                if (go is T g)
                    list.Add(g);
                foreach (var c in go.Components)
                    if (!c.Destroyed && c is T found)
                        list.Add(found);
            }
            return list.ToArray();
        }

        /// <summary>Plan 1626: the same by type (2 corpus DLLs).</summary>
        public static Object FindObjectOfType(Type type)
        {
            var all = FindObjectsOfType(type);
            return all.Length > 0 ? all[0] : null;
        }

        /// <summary>
        /// Plan 1842: an array of the requested type (script reference: the runtime's array is of that type, so a caller that casts the result to
        /// <c>Light[]</c> works; Kopernicus's ShadowMan does, and threw InvalidCastException on the Object array).
        /// </summary>
        public static Object[] FindObjectsOfType(Type type)
        {
            var found = FindAll(type, activeOnly: true);
            if (!typeof(Object).IsAssignableFrom(type))
                return found;
            var typed = (Object[])Array.CreateInstance(type, found.Length);
            found.CopyTo(typed, 0);
            return typed;
        }

        /// <summary>Plan 1626: every object of a type, inactive ones too (asset objects are not held by the runtime's list, so not found [H]).</summary>
        internal static Object[] FindAll(Type type, bool activeOnly)
        {
            var list = new System.Collections.Generic.List<Object>();
            foreach (var go in Periapsis.ModHost.Native.Engine.EngineRuntime.Current.Objects)
            {
                if (go.Destroyed || activeOnly && !go.activeInHierarchy)
                    continue;
                if (type.IsInstanceOfType(go))
                    list.Add(go);
                foreach (var c in go.Components)
                    if (!c.Destroyed && type.IsInstanceOfType(c))
                        list.Add(c);
            }
            // Plan 1771: the install's textures are loaded for the whole session, so a search of every object finds them too (not a scene search).
            if (!activeOnly && GameDataTextures.All is { } textures && type.IsAssignableFrom(typeof(Texture2D)))
                foreach (var t in textures())
                    if (type.IsInstanceOfType(t))
                        list.Add(t);
            return list.ToArray();
        }
    }
}

namespace Unity.Profiling
{
    /// <summary>Plan 1622: a profiler scope (SystemHeat). Measures nothing.</summary>
    public struct ProfilerMarker
    {
        public ProfilerMarker(string name)
        {
        }

        public void Begin()
        {
        }

        public void End()
        {
        }

        public AutoScope Auto() => default;

        public struct AutoScope : System.IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}

namespace UnityEngine.Profiling
{
    /// <summary>Plan 1663 (KSPCommunityFixes, the texture loader): the profiler. Samples measure nothing; memory figures are the managed heap's [P].</summary>
    public static class Profiler
    {
        public static bool supported => false;

        public static void BeginSample(string name)
        {
        }

        public static void EndSample()
        {
        }

        public static long GetMonoUsedSizeLong() => System.GC.GetTotalMemory(false);

        public static long GetTotalAllocatedMemoryLong() => System.GC.GetTotalMemory(false);
    }
}
