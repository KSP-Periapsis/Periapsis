// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections;
using System.Reflection;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 700: lets go of the engine resources a static field of this assembly still holds (shared shaders, materials, meshes, texture caches).
/// A static lives until the process ends, which is after the rendering server was destroyed, so each one was a shader or a mesh the server
/// reported as never freed. Disposing a wrapper only drops the managed reference: a resource a node still holds stays alive until the tree frees it.
/// Called once, from the root node's <c>_ExitTree</c>, when the process is quitting.
/// </summary>
public static class ShutdownRelease
{
    private static bool _done;

    public static void Run(Node root)
    {
        if (_done)
            return;
        _done = true;
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var type in typeof(ShutdownRelease).Assembly.GetTypes())
        {
            if (type.ContainsGenericParameters)
                continue;
            FieldInfo[] fields;
            try { fields = type.GetFields(flags); }
            catch (Exception) { continue; }
            foreach (var field in fields)
            {
                if (field.IsLiteral || field.FieldType.IsPrimitive || field.FieldType == typeof(string))
                    continue;
                object? value;
                try { value = field.GetValue(null); }
                catch (Exception) { continue; }
                if (value is null)
                    continue;
                Release(value, 0);
                if (field.IsInitOnly)
                    continue;
                try { field.SetValue(null, null); }
                catch (Exception) { /* a value-type field cannot be null; its contents were released above */ }
            }
        }
        // The engine destroys the rendering server right after the tree, before any managed shutdown: free the children now (they are already
        // out of the tree) and collect, so every wrapper lets go of its engine object while the servers are still there.
        foreach (var child in root.GetChildren())
        {
            root.RemoveChild(child);
            child.Free();
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static void Release(object value, int depth)
    {
        if (value is GodotObject godotObject)
        {
            if (!GodotObject.IsInstanceValid(godotObject))
                return;
            // A node in the tree is freed with it; one a static keeps outside the tree (a cached model) never would be. A resource is a managed handle to let go of.
            if (value is Node node)
            {
                if (node.GetParent() == null && !node.IsInsideTree())
                    node.Free();
            }
            else
                godotObject.Dispose();
            return;
        }
        if (depth >= 3 || value is string)
            return;
        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                if (entry.Value is not null)
                    Release(entry.Value, depth + 1);
            }
            if (!dictionary.IsReadOnly && !dictionary.IsFixedSize)
                dictionary.Clear();
        }
        else if (value is Array array)
        {
            if (array.GetType().GetElementType()!.IsPrimitive)
                return;
            foreach (var item in array)
            {
                if (item is not null)
                    Release(item, depth + 1);
            }
        }
        else if (value is IList list)
        {
            foreach (var item in list)
            {
                if (item is not null)
                    Release(item, depth + 1);
            }
            if (!list.IsReadOnly && !list.IsFixedSize)
                list.Clear();
        }
    }
}
