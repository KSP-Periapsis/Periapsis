// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Reflection;
using UnityEngine;

// Plan 1866: the callback and field-copy tests drive the copy directly.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Periapsis.ModHost.Native.Tests")]

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1633: the copy the engine makes of an object's serialized fields when it instantiates a prefab, per the engine vendor's public "script
/// serialization" rules: a field is copied when it is an instance field, public or marked <see cref="SerializeField"/>, not read-only and not marked
/// <see cref="System.NonSerializedAttribute"/>; primitives, enums and strings by value, engine objects by reference, <see cref="System.SerializableAttribute"/>
/// classes and structs, arrays and lists of them member by member to a depth of 10 [P]. An object that implements
/// <see cref="ISerializationCallbackReceiver"/> is told before it is read and after it is written. Only a mod's own module fields are copied (the
/// declared types below <see cref="PartModule"/>); the host sets the part module base's fields itself.
/// </summary>
internal static class SerializedCopy
{
    private const int MaxDepth = 10;

    /// <summary>Plan 1634: how deep a null custom class is made empty.</summary>
    private const int FillDepth = 2;

    /// Plan 1810: the serializer has no null string. A serialized string field a class never assigns (Firespitter's FSengine wrapper names
    /// <c>engineID</c>, "" in the original's test and null here) reads as the empty string, so a module that tests it against <c>String.Empty</c>
    /// takes its path. Set on every mod module before it loads, with or without a prefab to copy from.
    /// </summary>
    public static void EmptyNullStrings(PartModule module)
    {
        for (var t = module.GetType(); t != null && t != typeof(PartModule); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (f.FieldType == typeof(string) && f.GetValue(module) is null && Serialized(f))
                    f.SetValue(module, string.Empty);
    }

    /// <summary>
    /// Copies <paramref name="from"/>'s serialized fields onto <paramref name="to"/> (same type), with the callbacks around the copy. Plan 1836: when both
    /// roots are given, an engine object of the source's hierarchy (a transform or a game object under <paramref name="fromRoot"/>) is referenced by the
    /// object at the same place under <paramref name="toRoot"/>, as the engine's instantiate does; the source's own objects would be the prefab's.
    /// </summary>
    public static void CopyModule(PartModule from, PartModule to, Transform? fromRoot = null, Transform? toRoot = null)
    {
        var map = fromRoot is null || toRoot is null ? null : new Mapping(fromRoot, toRoot);
        (from as ISerializationCallbackReceiver)?.OnBeforeSerialize();
        for (var t = from.GetType(); t != null && t != typeof(PartModule); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (Serialized(f))
                    f.SetValue(to, Copy(f.GetValue(from), f.FieldType, 0, map));
        (to as ISerializationCallbackReceiver)?.OnAfterDeserialize();
    }

    /// <summary>The source hierarchy's objects and the objects at the same places in the copy (the engine's instantiate maps references this way).</summary>
    private sealed class Mapping(Transform fromRoot, Transform toRoot)
    {
        /// <summary>The copy's object at the source object's place, or the source object itself when it is not under the source root.</summary>
        public UnityEngine.Object Map(UnityEngine.Object value)
        {
            var source = value switch { Transform t => t, GameObject g => g.transform, _ => null };
            if (source is null || Place(source) is not { } placed)
                return value;
            return value is GameObject ? placed.gameObject : placed;
        }

        /// <summary>The copy's transform at <paramref name="t"/>'s place (by child index from the root), or null when <paramref name="t"/> is not under the root.</summary>
        private Transform? Place(Transform? t)
        {
            if (t is null)
                return null;
            if (t == fromRoot)
                return toRoot;
            var parent = Place(t.parent);
            if (parent is null)
                return null;
            var index = IndexIn(t.parent!, t);
            return index >= 0 && index < parent.childCount ? parent.GetChild(index) : null;
        }

        private static int IndexIn(Transform parent, Transform child)
        {
            for (var i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i) == child)
                    return i;
            return -1;
        }
    }

    private static bool Serialized(FieldInfo f) =>
        !f.IsInitOnly && !f.IsLiteral && !f.IsDefined(typeof(System.NonSerializedAttribute), false) && (f.IsPublic || f.IsDefined(typeof(SerializeField), false)) && Copyable(f.FieldType);

    private static bool Copyable(System.Type t) =>
        t.IsPrimitive || t.IsEnum || t == typeof(string) || typeof(UnityEngine.Object).IsAssignableFrom(t) || t.IsArray && t.GetArrayRank() == 1 && Copyable(t.GetElementType()!)
        || t.IsGenericType && t.GetGenericTypeDefinition() == typeof(System.Collections.Generic.List<>) && Copyable(t.GetGenericArguments()[0])
        || t.IsDefined(typeof(System.SerializableAttribute), false) && !t.IsGenericTypeDefinition && !typeof(System.Delegate).IsAssignableFrom(t);

    private static object? Copy(object? value, System.Type type, int depth, Mapping? map)
    {
        // Plan 1634: the serializer has no null for a custom class, an array or a list: a null one comes back empty (the public script serialization
        // rules) [P]. Firespitter's sound module relies on it (its FXGroup fields, never assigned, were null here and threw in its OnStart).
        // Filled to two levels only [H]: the engine goes deeper, but a self-nesting class (one with two fields of its own kind) then grows as 2^10 objects
        // per field here, which hung a test run.
        if (value is null && depth < FillDepth && Copyable(type) && !type.IsPrimitive && !type.IsEnum && type != typeof(string) && !typeof(UnityEngine.Object).IsAssignableFrom(type))
        {
            if (type.IsArray)
                return System.Array.CreateInstance(type.GetElementType()!, 0);
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(System.Collections.Generic.List<>))
                return System.Activator.CreateInstance(type);
            if (!type.IsValueType && !type.IsAbstract && !type.IsInterface)
                value = Make(type);
        }
        if (value is UnityEngine.Object engine && map is not null && typeof(UnityEngine.Object).IsAssignableFrom(type))
            return map.Map(engine);
        if (value is null || type.IsPrimitive || type.IsEnum || type == typeof(string) || typeof(UnityEngine.Object).IsAssignableFrom(type))
            return value;
        if (depth >= MaxDepth)
            return null;
        if (type.IsArray)
        {
            var source = (System.Array)value;
            var element = type.GetElementType()!;
            var copy = System.Array.CreateInstance(element, source.Length);
            for (var i = 0; i < source.Length; i++)
                copy.SetValue(Copy(source.GetValue(i), element, depth + 1, map), i);
            return copy;
        }
        if (value is IList list && type.IsGenericType)
        {
            var element = type.GetGenericArguments()[0];
            var copy = (IList)System.Activator.CreateInstance(type)!;
            foreach (var item in list)
                copy.Add(Copy(item, element, depth + 1, map));
            return copy;
        }
        // Plan 1638: a list or field declared as an interface or abstract class (B9's subtype lists hold such items) is made as the value's own type; 104
        // "cannot create an instance of an interface" in the 16-mod editor run [H: the engine's serializer skips such fields; copying keeps the mod's data].
        if (type.IsInterface || type.IsAbstract)
            type = value.GetType();
        (value as ISerializationCallbackReceiver)?.OnBeforeSerialize();
        var made = Make(type);
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (Serialized(f))
                    f.SetValue(made, Copy(f.GetValue(value), f.FieldType, depth + 1, map));
        (made as ISerializationCallbackReceiver)?.OnAfterDeserialize();
        return made;
    }

    /// <summary>The engine makes the object with its parameterless constructor, then writes the fields [P].</summary>
    private static object Make(System.Type type) =>
        type.IsValueType || type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, System.Type.EmptyTypes, null) is not null
            ? System.Activator.CreateInstance(type, nonPublic: true)!
            : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
}
