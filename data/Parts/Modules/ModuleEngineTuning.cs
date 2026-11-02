// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1398: how a registered module's numeric setting reaches the stock engine path. A part keeps the setting in its saved module node (<see cref="PartDefinition.WithSavedB9"/> reads it from the
/// part's kept modules, as the part switch's choice is read); <see cref="Tune"/> then writes the module's <see cref="EngineTuning"/>s into copies of the part's engine module nodes
/// (<c>maxThrust</c>, the vacuum key of <c>atmosphereCurve</c>, and <see cref="EcRateKey"/>), so thrust, Isp, flow, electric charge draw, the part window and the Δv figures all read the part as the
/// setting leaves it. Stock engines and parts with no saved setting are never touched (the node's own values are the default setting's).
/// </summary>
public static class ModuleEngineTuning
{
    /// <summary>The key written into a tuned engine module: electric charge per second at full flow (read by the engine parser).</summary>
    public const string EcRateKey = "periapsisEcRateAtFull";

    /// <summary>Whether a module name keeps its node in the part's saved modules (it has a numeric setting).</summary>
    public static bool KeepsNode(string moduleName) =>
        ModuleBehaviourRegistry.TryGet(moduleName, out var d) && d.SettingKey is not null;

    /// <summary>
    /// The saved settings of the part's registered modules, keyed <c>Module/Key</c>, read from <paramref name="kept"/>; null when none is saved.
    /// </summary>
    public static IReadOnlyDictionary<string, double>? ReadSettings(ConfigNode partNode, IReadOnlyList<ConfigNode>? kept)
    {
        if (kept is null || kept.Count == 0)
            return null;
        Dictionary<string, double>? found = null;
        foreach (var module in partNode.Nodes)
        {
            if (NameOf(module) is not { } name || !ModuleBehaviourRegistry.TryGet(name, out var def) || def.SettingKey is not { } key)
                continue;
            foreach (var node in kept)
                if (string.Equals(NameOf(node), name, StringComparison.Ordinal) && Read(node, key) is { } value)
                    (found ??= new Dictionary<string, double>(StringComparer.Ordinal))[name + "/" + key] = value;
        }
        return found;
    }

    /// <summary>The cache key of a settings table (stable for equal values).</summary>
    public static string KeyOf(IReadOnlyDictionary<string, double> settings) =>
        string.Join("\u001e", settings.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "\u001f" + p.Value.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>The part's config with its engine modules tuned to <paramref name="settings"/> (the input node is never edited; the node itself when nothing applies).</summary>
    public static ConfigNode Tune(ConfigNode partNode, IReadOnlyDictionary<string, double> settings)
    {
        var tunings = new List<EngineTuning>();
        foreach (var module in partNode.Nodes)
            if (NameOf(module) is { } name && ModuleBehaviourRegistry.TryGet(name, out var def) && def.SettingKey is { } key && settings.TryGetValue(name + "/" + key, out var value))
                tunings.AddRange(def.EngineTunings(module, value));
        if (tunings.Count == 0)
            return partNode;

        var children = new List<ConfigElement>(partNode.Children.Count);
        var engineIndex = 0;
        foreach (var child in partNode.Children)
        {
            if (child is ConfigNode node && IsEngine(node))
            {
                var index = engineIndex++;
                var changed = node;
                foreach (var tuning in tunings)
                    if (tuning.EngineIndex == index)
                        changed = Apply(changed, tuning);
                children.Add(changed);
            }
            else
                children.Add(child);
        }
        return new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
    }

    /// <summary>
    /// The kept module nodes with <paramref name="key"/> of module <paramref name="moduleName"/> set to <paramref name="value"/> (a node is added when the part kept none; the input list is never edited).
    /// </summary>
    public static IReadOnlyList<ConfigNode> WithSetting(IReadOnlyList<ConfigNode>? kept, string moduleName, string key, double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        var result = new List<ConfigNode>();
        var done = false;
        foreach (var node in kept ?? Array.Empty<ConfigNode>())
        {
            if (!done && string.Equals(NameOf(node), moduleName, StringComparison.Ordinal))
            {
                var children = node.Children.Where(c => !(c is ConfigPair p && string.Equals(p.Key, key, StringComparison.Ordinal))).ToList();
                children.Add(new ConfigPair(key, text));
                result.Add(new ConfigNode(node.Name, children) { SourceFile = node.SourceFile, Line = node.Line });
                done = true;
            }
            else
                result.Add(node);
        }
        if (!done)
            result.Add(new ConfigNode("MODULE", new ConfigElement[] { new ConfigPair("name", moduleName), new ConfigPair(key, text) }));
        return result;
    }

    private static ConfigNode Apply(ConfigNode engine, EngineTuning tuning)
    {
        var children = new List<ConfigElement>(engine.Children.Count + 2);
        var wroteCurve = false;
        foreach (var child in engine.Children)
        {
            if (child is ConfigPair p && ((tuning.MaxThrustKn is not null && p.Key == "maxThrust") || (tuning.EcRateAtFull is not null && p.Key == EcRateKey)))
                continue;
            if (child is ConfigNode curve && string.Equals(curve.Name, "atmosphereCurve", StringComparison.Ordinal) && !wroteCurve && (tuning.VacuumIsp is not null || tuning.AtmosphereKeys is not null))
            {
                children.Add(RewriteCurve(curve, tuning));
                wroteCurve = true;
                continue;
            }
            children.Add(child);
        }
        if (tuning.MaxThrustKn is { } thrust)
            children.Add(new ConfigPair("maxThrust", thrust.ToString("R", CultureInfo.InvariantCulture)));
        if (tuning.EcRateAtFull is { } ec)
            children.Add(new ConfigPair(EcRateKey, ec.ToString("R", CultureInfo.InvariantCulture)));
        if (!wroteCurve && (tuning.VacuumIsp is not null || tuning.AtmosphereKeys is not null))
            children.Add(RewriteCurve(new ConfigNode("atmosphereCurve"), tuning));
        return new ConfigNode(engine.Name, children) { SourceFile = engine.SourceFile, Line = engine.Line };
    }

    private static ConfigNode RewriteCurve(ConfigNode curve, EngineTuning tuning)
    {
        var children = new List<ConfigElement>();
        if (tuning.AtmosphereKeys is { } keys)
        {
            foreach (var (time, isp) in keys)
                children.Add(new ConfigPair("key", time.ToString("R", CultureInfo.InvariantCulture) + " " + isp.ToString("R", CultureInfo.InvariantCulture)));
        }
        else
        {
            var wrote = false;
            foreach (var child in curve.Children)
            {
                if (child is ConfigPair p && string.Equals(p.Key, "key", StringComparison.Ordinal)
                    && p.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: >= 2 } fields
                    && double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var time) && System.Math.Abs(time) < 1e-9)
                {
                    children.Add(new ConfigPair("key", "0 " + tuning.VacuumIsp!.Value.ToString("R", CultureInfo.InvariantCulture)));
                    wrote = true;
                }
                else
                    children.Add(child);
            }
            if (!wrote)
                children.Insert(0, new ConfigPair("key", "0 " + tuning.VacuumIsp!.Value.ToString("R", CultureInfo.InvariantCulture)));
        }
        return new ConfigNode("atmosphereCurve", children) { SourceFile = curve.SourceFile, Line = curve.Line };
    }

    private static bool IsEngine(ConfigNode node) =>
        NameOf(node) is "ModuleEngines" or "ModuleEnginesFX";

    private static string? NameOf(ConfigNode node)
    {
        if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
            return null;
        var values = node.GetValues("name");
        return values.Count == 0 ? null : values[0].Trim();
    }

    private static double? Read(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;
    }
}
