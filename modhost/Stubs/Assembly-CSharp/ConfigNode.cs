// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Plan 1610 (ADR-020): the config node a compiled mod reads and writes (loader literal; members from DMagic.dll's references and the
/// published ConfigNode page). A name, an ordered list of key/value pairs (keys may repeat) and an ordered list of child nodes, as the
/// text format of <c>docs/01</c> stores them. The host converts it to and from our <c>Periapsis.Data.Config.ConfigNode</c>.
/// Numbers are written with the invariant culture and the shortest round-trip form <c>[H]</c> (the original's formatting is not documented).
/// </summary>
public partial class ConfigNode
{
    /// <summary>
    /// Plan 1768: the stand-in class a mod's <c>Assembly.Location</c> call is retargeted to (<c>ModAssemblyRewriter</c>; the receiver is the Assembly
    /// object). Forwards to <see cref="StandInAssemblyLocation"/>.
    /// </summary>
    public string get_Location() => StandInAssemblyLocation.Location(System.Runtime.CompilerServices.Unsafe.As<System.Reflection.Assembly>((object)this));

    /// <summary>Plan 1768: <c>Assembly.CodeBase</c>, the same receiver (see <see cref="get_Location"/>).</summary>
    public string get_CodeBase() => StandInAssemblyLocation.CodeBase(System.Runtime.CompilerServices.Unsafe.As<System.Reflection.Assembly>((object)this));

    /// <summary>
    /// Plan 1899: the stock <c>ConfigNode.ParseEnum(Type, string)</c> Kopernicus's enum parser calls (a missing method failed Eeloo's load with
    /// "Method not found"). The value's name (or number) as a member of the enum; the enum's first member when the text names none [H: the stock fallback].
    /// </summary>
    public static Enum ParseEnum(Type enumType, string value)
    {
        if (value is not null && Enum.TryParse(enumType, value.Trim(), true, out var parsed) && parsed is Enum e)
            return e;
        var values = Enum.GetValues(enumType);
        return values.Length > 0 ? (Enum)values.GetValue(0)! : (Enum)Enum.ToObject(enumType, 0);
    }

    /// <summary>
    /// Plan 2020: a value as a config text (its member's name, as the stock writes it). The config editor saves its enum fields this way; the call was
    /// missing and the editor's window threw while drawing a field.
    /// </summary>
    public static string WriteEnum(Enum value) => value?.ToString() ?? "";

    /// <summary>A key/value pair.</summary>
    public class Value
    {
        public string name;
        public string value;
        public string comment;

        public Value(string name, string value)
        {
            this.name = name;
            this.value = value;
        }
    }

    private readonly List<Value> _values = new List<Value>();
    private readonly List<ConfigNode> _nodes = new List<ConfigNode>();

    public string name = "";
    public string id = "";
    public string comment;

    public ConfigNode()
    {
    }

    public ConfigNode(string name) => this.name = name ?? "";

    public ConfigNode(string name, string vcomment) : this(name) => comment = vcomment;

    /// <summary>The pairs, in order (the host's way in).</summary>
    public List<Value> Values => _values;

    /// <summary>The child nodes, in order (the host's way in).</summary>
    public List<ConfigNode> Nodes => _nodes;

    public int CountValues => _values.Count;

    public int CountNodes => _nodes.Count;

    public bool HasData => _values.Count > 0 || _nodes.Count > 0;

    // ---- values ---------------------------------------------------------------------------------------------------------------------

    public bool HasValue(string name) => _values.Exists(v => v.name == name);

    public bool HasValue() => _values.Count > 0;

    public string GetValue(string name) => _values.Find(v => v.name == name)?.value;

    public string GetValue(string name, int index)
    {
        var i = 0;
        foreach (var v in _values)
            if (v.name == name && i++ == index)
                return v.value;
        return null;
    }

    public string[] GetValues(string name) => _values.FindAll(v => v.name == name).ConvertAll(v => v.value).ToArray();

    public string[] GetValues() => _values.ConvertAll(v => v.value).ToArray();

    /// <summary>Plan 1622: a list, as the corpus DLLs bind it (modsigs: <c>List`1&lt;String&gt; GetValuesList(String)</c>; the array return was a guess).</summary>
    public List<string> GetValuesList(string name) => _values.FindAll(v => v.name == name).ConvertAll(v => v.value);

    public bool TryGetValue(string name, ref string value)
    {
        var v = GetValue(name);
        if (v == null)
            return false;
        value = v;
        return true;
    }

    public bool TryGetValue(string name, ref int value) => TryParse(name, s => (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x), x), ref value);

    public bool TryGetValue(string name, ref float value) => TryParse(name, s => (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x), x), ref value);

    public bool TryGetValue(string name, ref double value) => TryParse(name, s => (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x), x), ref value);

    public bool TryGetValue(string name, ref bool value) => TryParse(name, s => (bool.TryParse(s, out var x), x), ref value);

    // Plan 1835: the unsigned overload the texture loader's config reads call (modsigs: ConfigNode::TryGetValue(String, UInt64&)).
    public bool TryGetValue(string name, ref ulong value) => TryParse(name, s => (ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x), x), ref value);

    private bool TryParse<T>(string name, Func<string, (bool, T)> parse, ref T value)
    {
        var s = GetValue(name);
        if (s == null)
            return false;
        var (ok, x) = parse(s.Trim());
        if (ok)
            value = x;
        return ok;
    }

    public void AddValue(string name, string value) => _values.Add(new Value(name, value ?? ""));

    public void AddValue(string name, string value, string vcomment) => _values.Add(new Value(name, value ?? "") { comment = vcomment });

    public void AddValue(string name, bool value) => AddValue(name, value ? "True" : "False");

    public void AddValue(string name, int value) => AddValue(name, value.ToString(CultureInfo.InvariantCulture));

    public void AddValue(string name, uint value) => AddValue(name, value.ToString(CultureInfo.InvariantCulture));

    public void AddValue(string name, float value) => AddValue(name, value.ToString("R", CultureInfo.InvariantCulture));

    public void AddValue(string name, double value) => AddValue(name, value.ToString("R", CultureInfo.InvariantCulture));

    public void AddValue(string name, object value) => AddValue(name, Format(value));

    /// <summary>The text a value is stored as: booleans as True/False, numbers invariant, anything else its ToString.</summary>
    public static string Format(object value) => value switch
    {
        null => "",
        bool b => b ? "True" : "False",
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        IFormattable x => x.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    public bool SetValue(string name, string newValue, bool createIfNotFound = false)
    {
        var v = _values.Find(x => x.name == name);
        if (v != null)
        {
            v.value = newValue;
            return true;
        }
        if (createIfNotFound)
            AddValue(name, newValue);
        return createIfNotFound;
    }

    /// <summary>
    /// Plan 1757 [H]: the value of the first pair named <paramref name="name"/> whose value is <paramref name="oldValue"/> becomes <paramref name="newValue"/>
    /// (KSP's overload that a mod's rescale path calls; the stand-in lacked it, and the launch of a craft with such a module stalled on the throw).
    /// </summary>
    public bool SetValue(string name, string oldValue, string newValue, bool createIfNotFound = false)
    {
        var v = _values.Find(x => x.name == name && x.value == oldValue);
        if (v != null)
        {
            v.value = newValue;
            return true;
        }
        if (createIfNotFound)
            AddValue(name, newValue);
        return createIfNotFound;
    }

    public bool SetValue(string name, string newValue, int index, bool createIfNotFound = false)
    {
        var i = 0;
        foreach (var v in _values)
            if (v.name == name && i++ == index)
            {
                v.value = newValue;
                return true;
            }
        if (createIfNotFound)
            AddValue(name, newValue);
        return createIfNotFound;
    }

    public bool SetValue(string name, bool value, bool createIfNotFound = false) => SetValue(name, Format(value), createIfNotFound);

    public bool SetValue(string name, int value, bool createIfNotFound = false) => SetValue(name, Format(value), createIfNotFound);

    public bool SetValue(string name, float value, bool createIfNotFound = false) => SetValue(name, Format(value), createIfNotFound);

    public bool SetValue(string name, double value, bool createIfNotFound = false) => SetValue(name, Format(value), createIfNotFound);

    public void RemoveValue(string name)
    {
        var i = _values.FindIndex(v => v.name == name);
        if (i >= 0)
            _values.RemoveAt(i);
    }

    public void RemoveValues(string name) => _values.RemoveAll(v => v.name == name);

    public void RemoveValues() => _values.Clear();

    public void ClearValues() => _values.Clear();

    // ---- nodes --------------------------------------------------------------------------------------------------------------------

    public bool HasNode(string name) => _nodes.Exists(n => n.name == name);

    public bool HasNode() => _nodes.Count > 0;

    public ConfigNode GetNode(string name) => _nodes.Find(n => n.name == name);

    public ConfigNode GetNode(string name, int index)
    {
        var i = 0;
        foreach (var n in _nodes)
            if (n.name == name && i++ == index)
                return n;
        return null;
    }

    public ConfigNode[] GetNodes(string name) => _nodes.FindAll(n => n.name == name).ToArray();

    /// <summary>
    /// Plan 2020: the nodes called <paramref name="name"/> whose value <paramref name="valueName"/> is <paramref name="valueContents"/> (an empty
    /// <paramref name="valueName"/> keeps every node of that name). A mod's object selector filters its configs this way; the call was missing and
    /// the editor's window threw.
    /// </summary>
    public ConfigNode[] GetNodes(string name, string valueName, string valueContents) =>
        _nodes.FindAll(n => n.name == name && (string.IsNullOrEmpty(valueName) || n.GetValue(valueName) == valueContents)).ToArray();

    public ConfigNode[] GetNodes() => _nodes.ToArray();

    public bool TryGetNode(string name, ref ConfigNode node)
    {
        var n = GetNode(name);
        if (n == null)
            return false;
        node = n;
        return true;
    }

    public ConfigNode AddNode(string name)
    {
        var n = new ConfigNode(name);
        _nodes.Add(n);
        return n;
    }

    public ConfigNode AddNode(ConfigNode node)
    {
        _nodes.Add(node);
        return node;
    }

    /// <summary>
    /// Plan 1646: the first child named <paramref name="name"/> is replaced by <paramref name="node"/> (renamed); with none, it is added when
    /// <paramref name="createIfNotFound"/> (the toolbar wrapper's settings save) [P: the published page's "set or create" reading].
    /// </summary>
    public bool SetNode(string name, ConfigNode node, bool createIfNotFound = false)
    {
        if (node == null)
            return false;
        var i = _nodes.FindIndex(n => n.name == name);
        if (i < 0 && !createIfNotFound)
            return false;
        node.name = name;
        if (i < 0)
            _nodes.Add(node);
        else
            _nodes[i] = node;
        return true;
    }

    public ConfigNode AddNode(string name, ConfigNode node)
    {
        node.name = name;
        _nodes.Add(node);
        return node;
    }

    public void RemoveNode(string name)
    {
        var i = _nodes.FindIndex(n => n.name == name);
        if (i >= 0)
            _nodes.RemoveAt(i);
    }

    public void RemoveNode(ConfigNode node) => _nodes.Remove(node);

    public void RemoveNodes(string name) => _nodes.RemoveAll(n => n.name == name);

    public void ClearNodes() => _nodes.Clear();

    public void ClearData()
    {
        _values.Clear();
        _nodes.Clear();
    }

    // ---- copies -------------------------------------------------------------------------------------------------------------------

    public ConfigNode CreateCopy()
    {
        var copy = new ConfigNode(name) { id = id, comment = comment };
        CopyTo(copy);
        return copy;
    }

    public void CopyTo(ConfigNode node)
    {
        foreach (var v in _values)
            node._values.Add(new Value(v.name, v.value) { comment = v.comment });
        foreach (var n in _nodes)
            node._nodes.Add(n.CreateCopy());
    }

    public void CopyTo(ConfigNode node, bool overwrite)
    {
        if (!overwrite)
        {
            CopyTo(node);
            return;
        }
        foreach (var v in _values)
            node.SetValue(v.name, v.value, true);
        foreach (var n in _nodes)
            node._nodes.Add(n.CreateCopy());
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        Write(sb, 0);
        return sb.ToString();
    }

    private void Write(StringBuilder sb, int depth)
    {
        var pad = new string('\t', depth);
        sb.Append(pad).Append(name).Append('\n').Append(pad).Append("{\n");
        foreach (var v in _values)
            sb.Append(pad).Append('\t').Append(v.name).Append(" = ").Append(v.value).Append('\n');
        foreach (var n in _nodes)
            n.Write(sb, depth + 1);
        sb.Append(pad).Append("}\n");
    }
}
