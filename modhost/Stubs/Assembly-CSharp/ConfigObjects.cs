// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Plan 1627: marks a field or property that <see cref="ConfigNode.LoadObjectFromConfig"/> and <see cref="ConfigNode.CreateConfigFromObject"/> read and
/// write (SCANsat, SmokeScreen). Named arguments other than these would make the attribute unreadable [H: the corpus sets none that the census sees].
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true)]
public class Persistent : Attribute
{
    /// <summary>The value or node name ("" = the member's own name).</summary>
    public string name = "";

    /// <summary>False: the member is not written [P].</summary>
    public bool isPersistant = true;

    /// <summary>For a list: the item's value or node name.</summary>
    public string collectionIndex = "";

    public bool link;

    public int linkID;

    /// <summary>Plan 1642 (the autopilot mod): the save pass the member belongs to (a named argument); kept, not filtered on [H].</summary>
    public int pass;

    public Persistent()
    {
    }
}

public partial class ConfigNode
{
    /// <summary>
    /// Plan 2110: a new object of <typeparamref name="T"/> loaded from <paramref name="node"/>: through its own <see cref="IConfigNode.Load"/> when it has one,
    /// else its <see cref="Persistent"/> members (<see cref="LoadObjectFromConfig"/>) [H: which of the two the original prefers; Procedural Parts' bell config
    /// has the first, which itself calls the second].
    /// </summary>
    public static T CreateObjectFromConfig<T>(ConfigNode node) where T : new()
    {
        var made = new T();
        if (made is IConfigNode configNode)
            configNode.Load(node);
        else
            LoadObjectFromConfig(made, node);
        return made;
    }

    /// <summary>
    /// Plan 1627: loads every <see cref="Persistent"/> member of <paramref name="obj"/> from <paramref name="node"/>: a value for a number, text, enum,
    /// vector, colour or quaternion; a node for any other class (loaded the same way); a list from every value or node of its holder node (written as
    /// <c>Item</c> [P: the name in SCANsat's own palette file]; a <c>collectionIndex</c> picks one name). A missing value keeps the
    /// member. Calls <see cref="IPersistenceLoad.PersistenceLoad"/> afterwards. Returns false only for a null object or node [P].
    /// </summary>
    public static bool LoadObjectFromConfig(object obj, ConfigNode node)
    {
        if (obj == null || node == null)
            return false;
        foreach (var (member, attr, type) in PersistentMembers(obj.GetType()))
        {
            var key = string.IsNullOrEmpty(attr.name) ? member.Name : attr.name;
            if (IsList(type, out var itemType))
            {
                var list = (IList)(Get(member, obj) ?? Activator.CreateInstance(type));
                list.Clear();
                var itemKey = string.IsNullOrEmpty(attr.collectionIndex) ? null : attr.collectionIndex;
                var holder = node.GetNode(key);
                if (holder == null)
                    continue;
                if (IsSimple(itemType))
                {
                    foreach (var s in itemKey is null ? holder.GetValues() : holder.GetValues(itemKey))
                        if (TryParseSimple(s, itemType, out var v))
                            list.Add(v);
                }
                else
                {
                    foreach (var n in itemKey is null ? holder.GetNodes() : holder.GetNodes(itemKey))
                    {
                        var item = Activator.CreateInstance(itemType);
                        LoadObjectFromConfig(item, n);
                        list.Add(item);
                    }
                }
                Set(member, obj, list);
            }
            else if (IsSimple(type))
            {
                var s = node.GetValue(key);
                if (s != null && TryParseSimple(s, type, out var v))
                    Set(member, obj, v);
            }
            else
            {
                var n = node.GetNode(key);
                if (n == null)
                    continue;
                var inner = Get(member, obj) ?? Activator.CreateInstance(type);
                // Plan 2110: a member that reads its own node (a FloatCurve's keys, Procedural Parts' bell atmosphere curve) loads through it, not through persistent members.
                if (inner is IConfigNode own)
                    own.Load(n);
                else
                    LoadObjectFromConfig(inner, n);
                Set(member, obj, inner);
            }
        }
        (obj as IPersistenceLoad)?.PersistenceLoad();
        return true;
    }

    /// <summary>Plan 1627: writes every persistent <see cref="Persistent"/> member of <paramref name="obj"/> into <paramref name="node"/> (the reverse of the load).</summary>
    public static ConfigNode CreateConfigFromObject(object obj, ConfigNode node)
    {
        node ??= new ConfigNode();
        if (obj == null)
            return node;
        (obj as IPersistenceSave)?.PersistenceSave();
        foreach (var (member, attr, type) in PersistentMembers(obj.GetType()))
        {
            if (!attr.isPersistant)
                continue;
            var key = string.IsNullOrEmpty(attr.name) ? member.Name : attr.name;
            var value = Get(member, obj);
            if (value == null)
                continue;
            if (IsList(type, out var itemType))
            {
                var holder = node.AddNode(key);
                var itemKey = string.IsNullOrEmpty(attr.collectionIndex) ? "Item" : attr.collectionIndex;
                foreach (var item in (IList)value)
                {
                    if (IsSimple(itemType))
                        holder.AddValue(itemKey, WriteSimple(item));
                    else
                        CreateConfigFromObject(item, holder.AddNode(itemKey));
                }
            }
            else if (IsSimple(type))
                node.AddValue(key, WriteSimple(value));
            else
                CreateConfigFromObject(value, node.AddNode(key));
        }
        return node;
    }

    public static ConfigNode CreateConfigFromObject(object obj) => CreateConfigFromObject(obj, new ConfigNode());

    private static IEnumerable<(MemberInfo Member, Persistent Attr, Type Type)> PersistentMembers(Type t)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var f in t.GetFields(flags))
        {
            Persistent a;
            try { a = f.GetCustomAttribute<Persistent>(true); } catch { continue; }
            if (a != null)
                yield return (f, a, f.FieldType);
        }
        foreach (var p in t.GetProperties(flags))
        {
            Persistent a;
            try { a = p.GetCustomAttribute<Persistent>(true); } catch { continue; }
            if (a != null && p.CanRead && p.GetIndexParameters().Length == 0)
                yield return (p, a, p.PropertyType);
        }
    }

    private static object Get(MemberInfo m, object o) => m is FieldInfo f ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o);

    private static void Set(MemberInfo m, object o, object v)
    {
        if (m is FieldInfo f)
            f.SetValue(o, v);
        else if (m is PropertyInfo p && p.CanWrite)
            p.SetValue(o, v);
    }

    private static bool IsList(Type t, out Type item)
    {
        item = null;
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
        {
            item = t.GetGenericArguments()[0];
            return true;
        }
        return false;
    }

    private static bool IsSimple(Type t) =>
        t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid) || t == typeof(Vector2) || t == typeof(Vector3)
        || t == typeof(Vector3d) || t == typeof(Vector4) || t == typeof(Quaternion) || t == typeof(Color) || t == typeof(Color32);

    private static bool TryParseSimple(string s, Type t, out object v)
    {
        v = null;
        var c = CultureInfo.InvariantCulture;
        try
        {
            if (t == typeof(string)) v = s;
            else if (t.IsEnum) v = Enum.Parse(t, s.Trim(), true);
            else if (t == typeof(bool)) v = bool.Parse(s.Trim());
            else if (t == typeof(Guid)) v = new Guid(s.Trim());
            else if (t == typeof(Vector2)) v = ParseVector2(s);
            else if (t == typeof(Vector3)) v = ParseVector3(s);
            else if (t == typeof(Vector3d)) v = ParseVector3D(s);
            else if (t == typeof(Vector4)) v = ParseVector4(s);
            else if (t == typeof(Quaternion)) v = ParseQuaternion(s);
            else if (t == typeof(Color)) v = ParseColor(s);
            else if (t == typeof(Color32)) v = ParseColor32(s);
            else v = Convert.ChangeType(s.Trim(), t, c);
            return true;
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            return false;
        }
    }

    private static string WriteSimple(object v) => v switch
    {
        Vector2 a => WriteVector(a),
        Vector3 a => WriteVector(a),
        Vector3d a => WriteVector(a),
        Vector4 a => WriteVector(a),
        Quaternion a => WriteQuaternion(a),
        Color a => WriteColor(a),
        Color32 a => WriteColor(a),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v?.ToString() ?? "",
    };
}
