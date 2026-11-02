// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>The state an asteroid's modules keep once it has been loaded in flight (docs/41 §3.3); null on an asteroid never loaded.</summary>
/// <param name="Seed">The <c>ModuleAsteroid</c> seed (a 31-bit integer) the rock's shape is made from.</param>
/// <param name="PrefabBaseUrl">The <c>prefabBaseURL</c> (<c>Procedural/PA_A</c>..): which base shape the original used; kept as read.</param>
/// <param name="CurrentMassTonnes"><c>ModuleAsteroidInfo.currentMass</c>.</param>
/// <param name="MassThresholdTonnes"><c>ModuleAsteroidInfo.massThreshold</c>: the non-ore mass, below which drilling stops [P].</param>
/// <param name="Abundance"><c>ModuleAsteroidResource.abundance</c>.</param>
/// <param name="DisplayAbundance"><c>ModuleAsteroidResource.displayAbundance</c>: the ore share shown to the player, 0.84 to 0.89 in the saves.</param>
public readonly record struct AsteroidModuleState(
    int Seed,
    string PrefabBaseUrl,
    double CurrentMassTonnes,
    double MassThresholdTonnes,
    double Abundance,
    double DisplayAbundance);

/// <summary>
/// Plan 688 (docs/41 §3): one saved asteroid vessel. The vessel's <c>VESSEL</c> node is kept whole and written back as read (<see cref="Node"/>), so every key the original wrote
/// that this build does not use (the part's 50 keys, <c>VESSELMODULES</c>, the module <c>EVENTS</c>) round-trips; the fields here are the ones the game reads. Changing the discovery
/// state (<see cref="WithDiscovery"/>) edits a copy of the node and nothing else.
/// </summary>
public sealed class AsteroidState
{
    private AsteroidState(ConfigNode node, string name, string pid, OrbitalElements orbit, string partName, double partMass,
        int discoveryState, double lastObserved, double lifetime, double refTime, int sizeClass, AsteroidModuleState? module, CometInfo? comet = null)
    {
        Comet = comet;
        Node = node;
        Name = name;
        Pid = pid;
        Orbit = orbit;
        PartName = partName;
        PartMassTonnes = partMass;
        DiscoveryState = discoveryState;
        LastObservedTime = lastObserved;
        Lifetime = lifetime;
        RefTime = refTime;
        SizeClass = sizeClass;
        Module = module;
    }

    /// <summary>The <c>VESSEL</c> node as read (or as generated, in the original's shape).</summary>
    public ConfigNode Node { get; }

    /// <summary>The vessel's <c>name</c>: <c>Ast. XXX-nnn</c> in all 269 saved ones.</summary>
    public string Name { get; }

    /// <summary>The vessel's <c>pid</c>.</summary>
    public string Pid { get; }

    /// <summary>The orbit as saved (the star for 257 of 269, the home body for 12).</summary>
    public OrbitalElements Orbit { get; }

    /// <summary>The part's <c>name</c>.</summary>
    public string PartName { get; }

    /// <summary>The part's <c>mass</c> in tonnes: 150 until the rock has been loaded, then its real mass.</summary>
    public double PartMassTonnes { get; }

    /// <summary><c>DISCOVERY.state</c>: 1 untracked, 29 tracked, -1 (loaded in flight) [C]; the bit meanings are [H] (<see cref="SpaceObjectRules.IsTracked"/>).</summary>
    public int DiscoveryState { get; }

    /// <summary><c>DISCOVERY.lastObservedTime</c>: the universal time the clock of <see cref="Lifetime"/> counts from.</summary>
    public double LastObservedTime { get; }

    /// <summary><c>DISCOVERY.lifetime</c> in seconds; infinity for the 38 saved objects that never run out.</summary>
    public double Lifetime { get; }

    /// <summary><c>DISCOVERY.refTime</c>.</summary>
    public double RefTime { get; }

    /// <summary><c>DISCOVERY.size</c>: 0..8 for the classes A..I.</summary>
    public int SizeClass { get; }

    /// <summary>The loaded module state, or null for an object never loaded (260 of 269 saved).</summary>
    public AsteroidModuleState? Module { get; }

    /// <summary>Plan 799: what makes this object a comet (its <c>COMET</c> node), or null for an asteroid.</summary>
    public CometInfo? Comet { get; }

    /// <summary>Plan 799: true for a comet.</summary>
    public bool IsComet => Comet is not null;

    /// <summary>True when somebody tracks it [H].</summary>
    public bool IsTracked => SpaceObjectRules.IsTracked(DiscoveryState);

    /// <summary>The universal time an untracked object runs out [P]; infinity when tracked or with an infinite lifetime.</summary>
    public double ExpiresAt => IsTracked || double.IsInfinity(Lifetime) ? double.PositiveInfinity : LastObservedTime + Lifetime;

    /// <summary>True when an untracked object's lifetime has run out at <paramref name="universalTime"/> [P].</summary>
    public bool IsExpired(double universalTime) => universalTime >= ExpiresAt;

    /// <summary>The size class's letter (A..I).</summary>
    public char SizeLetter => SpaceObjectRules.Letter(SizeClass);

    /// <summary>The seed the rock's shape is made from: the module's when it has been loaded, else one made from the vessel's id so every rock still has a fixed shape.</summary>
    public int ShapeSeed => Module?.Seed ?? StableSeed(Pid);

    /// <summary>The rock's mass in tonnes: the saved <c>currentMass</c> once it has been loaded, else the rule of <see cref="SpaceObjectRules.MassTonnes"/> [H] (the stub part's 150 t is a placeholder, docs/41 §1).</summary>
    public double MassTonnes => Module?.CurrentMassTonnes
        ?? (Comet is { } comet ? SpaceObjectRules.MassTonnesOfRadius(comet.RadiusMetres, SpaceObjectRules.Fill01(ShapeSeed)) : SpaceObjectRules.MassTonnes(SizeClass, SpaceObjectRules.Fill01(ShapeSeed)));

    /// <summary>The ore share of the rock (0..1): the saved <c>displayAbundance</c> once loaded, else one the shape seed gives (<see cref="SpaceObjectRules.OreFraction"/>).</summary>
    public double OreFraction => Module?.DisplayAbundance ?? SpaceObjectRules.OreFraction(ShapeSeed);

    /// <summary>The rock's radius in metres: its class's [H].</summary>
    public double RadiusMetres => Comet?.RadiusMetres ?? SpaceObjectRules.Radius(SizeClass);

    /// <summary>Reads one <c>VESSEL</c> node; false when it is not a space object with an orbit and a <c>DISCOVERY</c> node.</summary>
    public static bool TryFromNode(ConfigNode vessel, out AsteroidState? state)
    {
        state = null;
        if (!string.Equals(vessel.Name, "VESSEL", StringComparison.Ordinal)
            || !string.Equals(First(vessel, "type"), SpaceObjectRules.VesselType, StringComparison.Ordinal))
            return false;
        var orbitNode = vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, OrbitConfigMap.NodeName, StringComparison.Ordinal));
        var discovery = vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, "DISCOVERY", StringComparison.Ordinal));
        var part = vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, "PART", StringComparison.Ordinal));
        if (orbitNode is null || discovery is null || part is null)
            return false;
        OrbitalElements orbit;
        try
        {
            orbit = OrbitConfigMap.FromNode(orbitNode);
        }
        catch (Exception)
        {
            return false;
        }

        if (!TryInt(First(discovery, "size"), out var size) || !TryInt(First(discovery, "state"), out var discoveryState))
            return false;
        TryDouble(First(discovery, "lastObservedTime"), out var lastObserved);
        var lifetime = TryDouble(First(discovery, "lifetime"), out var life) ? life : double.PositiveInfinity;
        var refTime = TryDouble(First(discovery, "refTime"), out var reference) ? reference : double.PositiveInfinity;
        TryDouble(First(part, "mass"), out var partMass);
        state = new AsteroidState(vessel, First(vessel, "name") ?? "", First(vessel, "pid") ?? "", orbit, First(part, "name") ?? "", partMass,
            discoveryState, lastObserved, lifetime, refTime, size, ReadModules(part),
            CometInfo.TryFromNode(vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, CometRules.NodeName, StringComparison.Ordinal)), out var comet) ? comet : null);
        return true;
    }

    /// <summary>The same object with another discovery state and observation time, in a copy of the node (the rest of the node untouched). Tracking resets the clock, untracking restarts it [P].</summary>
    public AsteroidState WithDiscovery(int state, double lastObservedTime)
    {
        var copy = CloneNode(Node);
        var discovery = copy.Nodes.First(n => string.Equals(n.Name, "DISCOVERY", StringComparison.Ordinal));
        SetPair(discovery, "state", state.ToString(CultureInfo.InvariantCulture));
        SetPair(discovery, "lastObservedTime", ConfigWriter.FormatFloat(lastObservedTime));
        SetPair(copy, "lct", ConfigWriter.FormatFloat(lastObservedTime));
        return new AsteroidState(copy, Name, Pid, Orbit, PartName, PartMassTonnes, state, lastObservedTime, Lifetime, RefTime, SizeClass, Module, Comet);
    }

    /// <summary>The <c>VESSEL</c> key that records a disturbed space object (plan 1384, an owner design choice, not the original's <c>DISCOVERY.state</c> candidate).</summary>
    public const string DisturbedKey = "periapsisDisturbed";

    /// <summary>
    /// Plan 1384 (owner design choice): true once the object has been grabbed, drilled, docked into a vessel or put under physics by one that thrusted; for good. A node without the key (an
    /// old save, an object nobody touched) is undisturbed.
    /// </summary>
    public bool IsDisturbed => string.Equals(First(Node, DisturbedKey), "True", StringComparison.Ordinal);

    /// <summary>The same object marked disturbed (a copy of the node with the key set); this one when it already is.</summary>
    public AsteroidState WithDisturbed()
    {
        if (IsDisturbed)
            return this;
        var copy = CloneNode(Node);
        SetPair(copy, DisturbedKey, "True");
        return TryFromNode(copy, out var state) && state is not null ? state : throw new InvalidOperationException("The disturbed object does not read back.");
    }

    /// <summary>The same object under another vessel name (a copy of the node with its <c>name</c> changed).</summary>
    public AsteroidState WithName(string name)
    {
        var copy = CloneNode(Node);
        SetPair(copy, "name", name);
        return new AsteroidState(copy, name, Pid, Orbit, PartName, PartMassTonnes, DiscoveryState, LastObservedTime, Lifetime, RefTime, SizeClass, Module, Comet);
    }

    /// <summary>A stable 31-bit seed from text (FNV-1a), the same on every runtime.</summary>
    public static int StableSeed(string text)
    {
        var h = 2166136261u;
        foreach (var c in text)
        {
            h ^= c;
            h *= 16777619u;
        }
        return (int)(h & 0x7FFFFFFF);
    }

    private static AsteroidModuleState? ReadModules(ConfigNode part)
    {
        ConfigNode? asteroid = null, info = null, resource = null;
        foreach (var module in part.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            switch (First(module, "name"))
            {
                case "ModuleAsteroid": asteroid = module; break;
                case "ModuleAsteroidInfo": info = module; break;
                case "ModuleAsteroidResource": resource = module; break;
            }
        }
        if (asteroid is null || info is null || resource is null)
            return null;
        if (!TryInt(First(asteroid, "seed"), out var seed)
            || !TryDouble(First(info, "currentMass"), out var currentMass) || !TryDouble(First(info, "massThreshold"), out var threshold)
            || !TryDouble(First(resource, "abundance"), out var abundance) || !TryDouble(First(resource, "displayAbundance"), out var display))
            return null;
        return new AsteroidModuleState(seed, First(asteroid, "prefabBaseURL") ?? "", currentMass, threshold, abundance, display);
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 ? values[0].Trim() : null;
    }

    private static bool TryInt(string? text, out int value)
    {
        value = 0;
        return text is not null && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryDouble(string? text, out double value)
    {
        value = 0;
        return text is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>A deep copy of a node.</summary>
    public static ConfigNode CloneNode(ConfigNode node)
    {
        var kids = new List<ConfigElement>(node.Children.Count);
        foreach (var child in node.Children)
            kids.Add(child is ConfigNode n ? CloneNode(n) : new ConfigPair(((ConfigPair)child).Key, ((ConfigPair)child).Value));
        return new ConfigNode(node.Name, kids);
    }

    private static void SetPair(ConfigNode node, string key, string value)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            if (node.Children[i] is ConfigPair p && string.Equals(p.Key, key, StringComparison.Ordinal))
            {
                node.Children[i] = new ConfigPair(key, value);
                return;
            }
        }
        node.Add(new ConfigPair(key, value));
    }
}
