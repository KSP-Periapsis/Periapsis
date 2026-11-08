// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1395: the registry that maps a plugin module name to behaviour (docs/12 section 3, plan 1387 follow-up F4). A name with a <see cref="ModuleBehaviourDefinition"/> counts as supported
/// (<see cref="ModuleSupport"/>), so it leaves the unsupported-module report; a name without one stays inert as before. Stock modules are not registered here and are not rewritten: the registry
/// only <i>adds</i> to a part, either a stock node equivalent to a plugin node (<see cref="Adapt"/>, built into <see cref="PartDefinition.SourceNode"/>) or a stepped behaviour
/// (<see cref="BehavioursOf"/>, run by the session each electrical step).
/// <para>
/// A mod's module is added with <see cref="Register"/> (one call, one definition class). The built-in set is <see cref="BuiltIn"/>; a later content-file route (data-only definitions) would
/// register through the same call.
/// </para>
/// </summary>
public static class ModuleBehaviourRegistry
{
    private static readonly object Gate = new();
    private static Dictionary<string, ModuleBehaviourDefinition> _byName = BuiltIn();

    // Stepped behaviours by definition (a bound definition is a cached instance, plan 1390, so the table is built once per definition).
    private static readonly ConditionalWeakTable<PartDefinition, IReadOnlyList<IModuleBehaviour>> Behaviours = new();

    private static Dictionary<string, ModuleBehaviourDefinition> BuiltIn()
    {
        var map = new Dictionary<string, ModuleBehaviourDefinition>(StringComparer.Ordinal);
        // Plan 1522, 1533: every module is a mod's, from the installed mod support (mods/<ModName>/Sim, found by ModPlugins); the core has none of its own.
        foreach (var mod in Periapsis.Data.Mods.ModPlugins.Installed)
            foreach (var definition in mod.Modules)
                map[definition.Name] = definition;
        return map;
    }

    // Plan 1403: the state drivers and the engine hold of a definition, read once per definition.
    private static readonly ConditionalWeakTable<PartDefinition, IReadOnlyList<GlowDriverSpec>> GlowDrivers = new();
    private static readonly ConditionalWeakTable<PartDefinition, double?[]> EngineHolds = new();

    /// <summary>Plan 1403: the state-driven animations and colours the part's registered modules add (see <see cref="ModuleBehaviourDefinition.GlowDrivers"/>); empty when none. Shared list.</summary>
    public static IReadOnlyList<GlowDriverSpec> GlowDriversOf(PartDefinition part) => GlowDrivers.GetValue(part, p =>
    {
        List<GlowDriverSpec>? list = null;
        var table = _byName;
        foreach (var child in p.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition))
                foreach (var spec in definition.GlowDrivers(child, p.SourceNode))
                    (list ??= new List<GlowDriverSpec>()).Add(spec);
        return list is null ? Array.Empty<GlowDriverSpec>() : list;
    });

    private static readonly ConditionalWeakTable<PartDefinition, IReadOnlyList<LookConstraintSpec>> LookConstraints = new();

    /// <summary>Plan 1447: the look-at constraints of the part's registered modules (see <see cref="ModuleBehaviourDefinition.LookConstraints"/>); empty when none. Shared list.</summary>
    public static IReadOnlyList<LookConstraintSpec> LookConstraintsOf(PartDefinition part) => LookConstraints.GetValue(part, p =>
    {
        List<LookConstraintSpec>? list = null;
        var table = _byName;
        foreach (var child in p.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition))
                foreach (var spec in definition.LookConstraints(child))
                    (list ??= new List<LookConstraintSpec>()).Add(spec);
        return list is null ? Array.Empty<LookConstraintSpec>() : list;
    });

    private static readonly ConditionalWeakTable<PartDefinition, IReadOnlyList<PropSpinSpec>> PropSpinTable = new();

    /// <summary>Plan 1464: the rotors the part's registered modules spin (see <see cref="ModuleBehaviourDefinition.PropSpins"/>); empty when none. Shared list.</summary>
    public static IReadOnlyList<PropSpinSpec> PropSpinsOf(PartDefinition part) => PropSpinTable.GetValue(part, p =>
    {
        List<PropSpinSpec>? list = null;
        var table = _byName;
        foreach (var child in p.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition))
                foreach (var spec in definition.PropSpins(child, p.SourceNode))
                    (list ??= new List<PropSpinSpec>()).Add(spec);
        return list is null ? Array.Empty<PropSpinSpec>() : list;
    });

    /// <summary>Plan 1525: the climb-rate hold the registered module <paramref name="moduleName"/> is (see <see cref="ModuleBehaviourDefinition.ClimbHold"/>), or null.</summary>
    public static ClimbHoldSpec? ClimbHoldOf(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) ? definition.ClimbHold : null;

    /// <summary>Plan 1525: true when the registered module <paramref name="moduleName"/> reads the scan coverage even when landed (see <see cref="ModuleBehaviourDefinition.ReadsScanWhenLanded"/>).</summary>
    public static bool ReadsScanWhenLanded(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) && definition.ReadsScanWhenLanded;

    /// <summary>Plan 1532: true when the registered module <paramref name="moduleName"/> reads the scan coverage while the vessel is not landed (see <see cref="ModuleBehaviourDefinition.ReadsScanInFlight"/>).</summary>
    public static bool ReadsScanInFlight(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) && definition.ReadsScanInFlight;

    /// <summary>Plan 1533: the stock deployable module the registered module <paramref name="moduleName"/> deploys like (see <see cref="ModuleBehaviourDefinition.DeploysLike"/>), or null.</summary>
    public static string? DeploysLike(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) ? definition.DeploysLike : null;

    /// <summary>Plan 1533: true when the registered module <paramref name="moduleName"/> is an engine of its own (see <see cref="ModuleBehaviourDefinition.IsEngine"/>).</summary>
    public static bool IsEngine(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) && definition.IsEngine;

    /// <summary>Plan 1533: true when the registered module <paramref name="moduleName"/> reads what the part's antenna feed finds (see <see cref="ModuleBehaviourDefinition.ReadsFeed"/>).</summary>
    public static bool ReadsFeed(string moduleName) =>
        _byName.TryGetValue(moduleName, out var definition) && definition.ReadsFeed;

    /// <summary>Plan 1533: the name of the model transforms that are the faces of the part's solar panel, from the first registered module that names them (see <see cref="ModuleBehaviourDefinition.PanelTransformName"/>), or null.</summary>
    public static string? PanelTransformNameOf(PartDefinition part)
    {
        var table = _byName;
        foreach (var child in part.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition) && definition.PanelTransformName(child) is { Length: > 0 } transform)
                return transform;
        return null;
    }

    private static readonly ConditionalWeakTable<PartDefinition, ObjectJettisonSpec?[]> Jettisons = new();

    /// <summary>Plan 1534: the objects the part's first registered module that jettisons some lets go of (see <see cref="ModuleBehaviourDefinition.ObjectJettison"/>), or null. Read once per definition.</summary>
    public static ObjectJettisonSpec? ObjectJettisonOf(PartDefinition part) => Jettisons.GetValue(part, p =>
    {
        var table = _byName;
        foreach (var child in p.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition) && definition.ObjectJettison(child) is { } spec)
                return new[] { spec };
        return new ObjectJettisonSpec?[] { null };
    })[0];

    /// <summary>Plan 1403: the animation position the part's engines wait for after activation, or null when no registered module holds them. The largest of the modules'.</summary>
    public static double? EngineHoldOf(PartDefinition part) => EngineHolds.GetValue(part, p =>
    {
        double? hold = null;
        var table = _byName;
        foreach (var child in p.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition) && definition.EngineHoldPosition(child) is { } h)
                hold = hold is null ? h : Math.Max(hold.Value, h);
        return new[] { hold };
    })[0];

    /// <summary>Adds or replaces the definition of a module name. Definitions registered after part definitions were built apply to definitions built afterwards.</summary>
    public static void Register(ModuleBehaviourDefinition definition)
    {
        lock (Gate)
        {
            var copy = new Dictionary<string, ModuleBehaviourDefinition>(_byName, StringComparer.Ordinal) { [definition.Name] = definition };
            _byName = copy;
        }
    }

    /// <summary>The definition of a module name, or false when the module is not supported.</summary>
    public static bool TryGet(string moduleName, out ModuleBehaviourDefinition definition) => _byName.TryGetValue(moduleName, out definition!);

    /// <summary>Removes the definition of a module name (a test that registered a stand-in cleans up with it; a built-in name goes back to its built-in definition).</summary>
    public static void Unregister(string moduleName)
    {
        lock (Gate)
        {
            var copy = new Dictionary<string, ModuleBehaviourDefinition>(_byName, StringComparer.Ordinal);
            copy.Remove(moduleName);
            if (BuiltIn().TryGetValue(moduleName, out var builtIn))
                copy[moduleName] = builtIn;
            _byName = copy;
        }
    }

    /// <summary>The built-in module names, in ordinal order: what the generated modding reference lists, whatever a mod or a test has registered since.</summary>
    public static IReadOnlyList<string> BuiltInNames => BuiltIn().Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>The module names that have behaviour, in ordinal order.</summary>
    public static IReadOnlyList<string> Names => _byName.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();

    private static string? ModuleName(ConfigNode node)
    {
        if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
            return null;
        var values = node.GetValues("name");
        return values.Count == 0 ? null : values[0].Trim();
    }

    /// <summary>
    /// The part's config with the stock equivalents of its registered plugin modules written after its last child (the node itself when none apply; the input is never edited). Called on the part as
    /// patched and as bound to its part switch subtypes, so a subtype's <c>DATA</c> for a plugin module reaches the stock node it makes.
    /// </summary>
    public static ConfigNode Adapt(ConfigNode partNode)
    {
        List<ConfigNode>? added = null;
        var table = _byName;
        foreach (var child in partNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition))
                foreach (var stock in definition.StockEquivalents(child))
                    (added ??= new List<ConfigNode>()).Add(stock);
        if (added is null)
            return partNode;
        var children = new List<ConfigElement>(partNode.Children);
        children.AddRange(added);
        return new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
    }

    /// <summary>The stepped behaviours of a part definition's registered modules, in module order; empty when it has none. Read once per definition; the list is shared.</summary>
    public static IReadOnlyList<IModuleBehaviour> BehavioursOf(PartDefinition part) => Behaviours.GetValue(part, Build);

    /// <summary>
    /// Plan 1559: the names of the part's modules that wait for the part's deploy animation (<see cref="ModuleBehaviourDefinition.FollowsPartAnimation"/>), or null when none do. A module follows the
    /// animation only on a part that also carries a module that drives it (<see cref="ModuleBehaviourDefinition.DrivesPartAnimation"/>). Read once per definition; the set is shared.
    /// </summary>
    public static IReadOnlySet<string>? DeployGatedModules(PartDefinition part) => GatedCache.GetValue(part, BuildGated).Set;

    /// <summary>
    /// Plan 1571: true when the part's antenna (<c>ModuleDataTransmitter</c>) is tied to the part's deploy animation: the transmitter names a <c>DeployFxModules</c> index and the part carries a module that
    /// drives the animation (<see cref="ModuleBehaviourDefinition.DrivesPartAnimation"/>). Such an antenna relays and transmits only while the part is deployed. Read once per definition.
    /// </summary>
    public static bool TransmitterFollowsPartAnimation(PartDefinition part) => GatedCache.GetValue(part, BuildGated).TransmitterGated;

    private sealed class GatedBox { public IReadOnlySet<string>? Set; public bool TransmitterGated; }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, GatedBox> GatedCache = new();

    private static GatedBox BuildGated(PartDefinition part)
    {
        var table = _byName;
        var driven = false;
        foreach (var child in part.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition) && definition.DrivesPartAnimation(child))
                driven = true;
        if (!driven)
            return new GatedBox();
        HashSet<string>? set = null;
        var transmitterGated = false;
        foreach (var child in part.SourceNode.Nodes)
        {
            if (ModuleName(child) is not { } name)
                continue;
            if (table.TryGetValue(name, out var definition) && definition.FollowsPartAnimation)
                (set ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
            if (string.Equals(name, "ModuleDataTransmitter", StringComparison.Ordinal) && child.GetValues("DeployFxModules").Count > 0)
                transmitterGated = true;
        }
        return new GatedBox { Set = set, TransmitterGated = transmitterGated };
    }

    private static IReadOnlyList<IModuleBehaviour> Build(PartDefinition part)
    {
        List<IModuleBehaviour>? list = null;
        var table = _byName;
        foreach (var child in part.SourceNode.Nodes)
            if (ModuleName(child) is { } name && table.TryGetValue(name, out var definition) && definition.Create(child, part.SourceNode) is { } behaviour)
                (list ??= new List<IModuleBehaviour>()).Add(behaviour);
        return list is null ? Array.Empty<IModuleBehaviour>() : list;
    }

    /// <summary>The number under <paramref name="key"/> of a module node, or <paramref name="fallback"/> (public for the mod projects).</summary>
    public static double Number(ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
    }

    /// <summary>The flag under <paramref name="key"/> of a module node, or <paramref name="fallback"/> (public for the mod projects).</summary>
    public static bool Bool(ConfigNode node, string key, bool fallback)
    {
        var values = node.GetValues(key);
        return values.Count == 0 ? fallback : string.Equals(values[0].Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    public static string? Text(ConfigNode node, string key) =>
        node.GetValues(key) is { Count: > 0 } v && v[0].Trim() is { Length: > 0 } t ? t : null;
}
