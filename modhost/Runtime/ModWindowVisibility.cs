// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2063: the mod's own "shown" state of a window the player closed with the head's close X. A window with no rail button used to be hidden
/// by the head only, so the mod kept its state (a MechJeb window's saved <c>enabled</c> flag stayed True, and the window came back at the next launch).
/// The close now turns off the state the mod draws the window by: the <c>enabled</c> flag of the object its draw function belongs to (a Unity
/// behaviour's <c>enabled</c>), or of one of that object's behaviour fields (a mod whose draw function is a closure over its module).
/// Generic: it names no mod. The mod's own save then writes the window closed.
/// </summary>
public static class ModWindowVisibility
{
    /// <summary>
    /// The member names a mod draws its window by, in order: a flight-scene flag first (MechJeb's window flag is <c>EnabledFlight</c>, the value its
    /// settings file keeps as <c>enabledFlight</c>), then the Unity behaviour's <c>enabled</c>. The module's own <c>Enabled</c> is not a window flag and
    /// is used only when no flight flag exists.
    /// </summary>
    public static readonly string[] ShownMembers = { "EnabledFlight", "enabledFlight", "enabled", "Enabled" };

    /// <summary>
    /// Turns the window's shown state off on <paramref name="target"/> (the draw target) or on one of its fields that is not the drawing mod's own
    /// object (<paramref name="owner"/>, the type whose OnGUI drew the window: its own flag is the whole behaviour, not this window). Returns the object
    /// the flag was turned off on, or null when no writable shown flag was found (the head then only hides the window, as before).
    /// </summary>
    public static object? TurnOff(object? target, string owner = "", string title = "", (double X, double Y, double W, double H)? rect = null)
    {
        // The mod's object that owns this window and carries the shown flag: the one whose title text, or whose stored window rectangle (a Rect or
        // Vector4 member: where the mod keeps its window), is this window's. A mod that draws every window from one object (a module list it holds)
        // reaches its window this way.
        if (target is not null && (title.Length > 0 || rect is not null) && FindNamed(target, owner, title, rect) is { } named && SetShown(named, false))
            return named;
        if (target is null || IsOwner(target, owner))
            return TurnOffField(target, owner);
        if (SetShown(target, false))
            return target;
        return TurnOffField(target, owner);
    }

    /// <summary>
    /// The first object (breadth first, at most <see cref="MaxDepth"/> links from <paramref name="root"/>, <see cref="MaxNodes"/> objects) that is not the
    /// owner's own type, has a true shown flag and a string member equal to <paramref name="title"/>. Lists are read a few items at a time.
    /// </summary>
    private static object? FindNamed(object root, string owner, string title, (double X, double Y, double W, double H)? rect)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(object Node, int Depth)>();
        queue.Enqueue((root, 0));
        seen.Add(root);
        while (queue.Count > 0 && seen.Count <= MaxNodes)
        {
            var (node, depth) = queue.Dequeue();
            if (!IsOwner(node, owner) && ShownOf(node) == true && ((title.Length > 0 && HasText(node, title)) || (rect is { } r && HasRect(node, r))))
                return node;
            if (depth >= MaxDepth)
                continue;
            foreach (var child in Children(node))
                if (seen.Add(child))
                    queue.Enqueue((child, depth + 1));
        }
        return null;
    }

    private const int MaxDepth = 3;
    private const int MaxNodes = 4000;
    private const int MaxListItems = 256;

    /// <summary>True when a Rect or Vector4 member of <paramref name="node"/> holds the window's rectangle (x, y, width, height; 1.5 px of tolerance).</summary>
    private static bool HasRect(object node, (double X, double Y, double W, double H) rect)
    {
        var members = new List<object>();
        foreach (var field in Fields(node.GetType()))
            members.Add(field);
        foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            if (property.GetIndexParameters().Length == 0 && property.CanRead)
                members.Add(property);
        foreach (var member in members)
        {
            var type = member is FieldInfo f ? f.FieldType : ((PropertyInfo)member).PropertyType;
            if (type.FullName is not ("UnityEngine.Rect" or "UnityEngine.Vector4"))
                continue;
            object? value;
            try
            {
                value = member is FieldInfo fi ? fi.GetValue(node) : ((PropertyInfo)member).GetValue(node);
            }
            catch (Exception)
            {
                continue;
            }
            if (value is null)
                continue;
            var parts = type.FullName == "UnityEngine.Rect"
                ? new[] { Component(value, "x"), Component(value, "y"), Component(value, "width"), Component(value, "height") }
                : new[] { Component(value, "x"), Component(value, "y"), Component(value, "z"), Component(value, "w") };
            if (parts.Length == 4 && Math.Abs(parts[0] - rect.X) < 1.5 && Math.Abs(parts[1] - rect.Y) < 1.5
                && Math.Abs(parts[2] - rect.W) < 1.5 && Math.Abs(parts[3] - rect.H) < 1.5)
                return true;
        }
        return false;
    }

    /// <summary>One named component of a Rect or Vector4 (a field or a property), or NaN when it has none.</summary>
    private static double Component(object value, string name)
    {
        var type = value.GetType();
        var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property is not null && property.PropertyType == typeof(float))
            return (float)property.GetValue(value)!;
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field is not null && field.FieldType == typeof(float) ? (float)field.GetValue(value)! : double.NaN;
    }

    private static bool HasText(object node, string title)
    {
        foreach (var field in Fields(node.GetType()))
            if (field.FieldType == typeof(string) && string.Equals(field.GetValue(node) as string, title, StringComparison.Ordinal))
                return true;
        foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (property.PropertyType != typeof(string) || !property.CanRead || property.GetIndexParameters().Length > 0)
                continue;
            try
            {
                if (string.Equals(property.GetValue(node) as string, title, StringComparison.Ordinal))
                    return true;
            }
            catch (Exception)
            {
                // A getter that throws names nothing.
            }
        }
        return false;
    }

    /// <summary>The objects a node holds: its class-typed fields, and the first items of a list field. System types are not walked.</summary>
    private static IEnumerable<object> Children(object node)
    {
        foreach (var field in Fields(node.GetType()))
        {
            if (!field.FieldType.IsClass || field.FieldType == typeof(string))
                continue;
            var value = field.GetValue(node);
            if (value is null)
                continue;
            if (value is System.Collections.IEnumerable items && value is not string)
            {
                var count = 0;
                foreach (var item in items)
                {
                    if (item is not null && !IsSystem(item))
                        yield return item;
                    if (++count >= MaxListItems)
                        break;
                }
            }
            else if (!IsSystem(value))
                yield return value;
        }
    }

    private static bool IsSystem(object value) => value.GetType().FullName?.StartsWith("System.", StringComparison.Ordinal) == true;

    /// <summary>The first field of <paramref name="target"/> (not of the owner's type) that carries a writable shown flag, set off.</summary>
    private static object? TurnOffField(object? target, string owner)
    {
        if (target is null)
            return null;
        foreach (var field in Fields(target.GetType()))
        {
            if (!field.FieldType.IsClass || field.FieldType == typeof(string))
                continue;
            var value = field.GetValue(target);
            if (value is not null && !IsOwner(value, owner) && SetShown(value, false))
                return value;
        }
        return null;
    }

    /// <summary>
    /// Plan 2063 (diagnostic, read by the harness): the object graph under a window's draw target, four links deep: each object's type, its bool
    /// members named like a shown flag, and each list's first items. One line per object.
    /// </summary>
    public static List<string> Describe(object root)
    {
        var lines = new List<string>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(object Node, string Path, int Depth)>();
        queue.Enqueue((root, "root", 0));
        seen.Add(root);
        while (queue.Count > 0 && lines.Count < 400)
        {
            var (node, path, depth) = queue.Dequeue();
            var flags = new List<string>();
            foreach (var field in Fields(node.GetType()))
                if (field.FieldType == typeof(bool) && IsShownName(field.Name))
                    flags.Add($"{field.Name}={field.GetValue(node)}");
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (property.PropertyType == typeof(bool) && IsShownName(property.Name) && property.CanRead && property.GetIndexParameters().Length == 0)
                    try
                    {
                        flags.Add($"{property.Name}={property.GetValue(node)}");
                    }
                    catch (Exception)
                    {
                        // A getter that throws shows no value.
                    }
            lines.Add($"{path} : {node.GetType().FullName} [{string.Join(", ", flags)}]");
            if (depth >= 4)
                continue;
            foreach (var field in Fields(node.GetType()))
            {
                if (!field.FieldType.IsClass || field.FieldType == typeof(string))
                    continue;
                var value = field.GetValue(node);
                if (value is null)
                    continue;
                if (value is System.Collections.IEnumerable items)
                {
                    var i = 0;
                    foreach (var item in items)
                    {
                        if (item is not null && !IsSystem(item) && seen.Add(item))
                            queue.Enqueue((item, $"{path}.{field.Name}[{i}]", depth + 1));
                        if (++i >= 40)
                            break;
                    }
                }
                else if (!IsSystem(value) && seen.Add(value))
                    queue.Enqueue((value, $"{path}.{field.Name}", depth + 1));
            }
        }
        return lines;
    }

    private static bool IsShownName(string name) =>
        name is "enabled" or "Enabled" or "visible" or "Visible" or "isVisible" or "IsVisible" or "shown" or "show"
        || name.StartsWith("show", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Flight", StringComparison.Ordinal)
        || name.StartsWith("enabled", StringComparison.Ordinal);

    private static bool IsOwner(object value, string owner) =>
        owner.Length > 0 && string.Equals(value.GetType().FullName, owner, StringComparison.Ordinal);

    /// <summary>Reads the shown state of <paramref name="target"/>, or null when it has none.</summary>
    public static bool? ShownOf(object target)
    {
        var member = Member(target.GetType());
        return member switch
        {
            PropertyInfo p when p.CanRead && p.PropertyType == typeof(bool) => (bool)p.GetValue(target)!,
            FieldInfo f when f.FieldType == typeof(bool) => (bool)f.GetValue(target)!,
            _ => null,
        };
    }

    private static bool SetShown(object target, bool value)
    {
        switch (Member(target.GetType()))
        {
            case PropertyInfo p when p.CanWrite && p.PropertyType == typeof(bool) && p.GetSetMethod(true) is not null:
                p.SetValue(target, value);
                return true;
            case FieldInfo f when f.FieldType == typeof(bool) && !f.IsInitOnly && !f.IsLiteral:
                f.SetValue(target, value);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The shown member of a type: the first of <see cref="ShownMembers"/> that the type (or a base) has as a property or field.</summary>
    private static MemberInfo? Member(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
        foreach (var name in ShownMembers)
            for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            {
                var property = t.GetProperty(name, flags | BindingFlags.DeclaredOnly);
                if (property is not null)
                    return property;
                var field = t.GetField(name, flags | BindingFlags.DeclaredOnly);
                if (field is not null)
                    return field;
            }
        return null;
    }

    private static FieldInfo[] Fields(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return type.GetFields(flags);
    }
}
