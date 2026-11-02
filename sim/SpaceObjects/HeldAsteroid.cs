// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 697 (docs/41 §9): what a grabbed asteroid is while a craft holds it, read from (and written to) the <c>MODULE</c> nodes of its part.
/// The original keeps a held rock as a <c>PotatoRoid</c> part of the vessel carrying <c>ModuleAsteroid</c>, <c>ModuleAsteroidInfo</c> and <c>ModuleAsteroidResource</c> (docs/41 §3.3);
/// so does this build, which means a held rock rides the existing part save and every split and merge of the part list. The keys the original does not keep
/// (the rock's class, id and discovery clock, which a release needs to give the vessel back) are <c>periapsis</c>-prefixed pairs on the <c>ModuleAsteroid</c> node.
/// </summary>
/// <param name="Name">The vessel name the rock had (<c>ModuleAsteroid.AsteroidName</c>).</param>
/// <param name="Pid">The rock's vessel <c>pid</c>.</param>
/// <param name="PersistentId">The rock's vessel <c>persistentId</c>.</param>
/// <param name="SizeClass">0..8 for the classes A..I.</param>
/// <param name="Seed">The shape seed.</param>
/// <param name="PrefabBaseUrl">The saved <c>prefabBaseURL</c>.</param>
/// <param name="CurrentMassTonnes">The rock's mass now (drilling lowers it).</param>
/// <param name="MassThresholdTonnes">The non-ore mass; drilling stops there [P].</param>
/// <param name="Abundance">The saved <c>abundance</c> (the share of the initial ore left).</param>
/// <param name="DisplayAbundance">The ore share of the rock.</param>
/// <param name="DiscoveryState">The rock's <c>DISCOVERY.state</c>.</param>
/// <param name="LastObservedTime">The rock's <c>DISCOVERY.lastObservedTime</c>.</param>
/// <param name="Lifetime">The rock's <c>DISCOVERY.lifetime</c>.</param>
/// <param name="RefTime">The rock's <c>DISCOVERY.refTime</c>.</param>
public sealed record HeldRock(
    string Name, string Pid, uint PersistentId, int SizeClass, int Seed, string PrefabBaseUrl,
    double CurrentMassTonnes, double MassThresholdTonnes, double Abundance, double DisplayAbundance,
    int DiscoveryState, double LastObservedTime, double Lifetime, double RefTime, CometInfo? Comet = null, bool WasUndisturbed = true)
{
    // WasUndisturbed (plan 1384): the object was undisturbed when this grab took it. A held rock is disturbed from then on; a contract that asks for an undisturbed rock counts only the grab that found it so.
    /// <summary>The ore the rock still holds, tonnes: what is above the non-ore mass [P].</summary>
    public double OreTonnes => System.Math.Max(0.0, CurrentMassTonnes - MassThresholdTonnes);

    /// <summary>The rock's radius in metres (its class's [H]).</summary>
    public double RadiusMetres => Comet?.RadiusMetres ?? SpaceObjectRules.Radius(SizeClass);

    /// <summary>Plan 1090: true when the held rock is a grabbed comet (a release gives the comet back).</summary>
    public bool IsComet => Comet is not null;
}

/// <summary>Plan 697: making a held-rock part from an asteroid vessel, reading one back, and giving the vessel back on a release.</summary>
public static class HeldAsteroid
{
    /// <summary>The instance id of a rock's part in a craft (eight hex digits of the vessel's id, so two held rocks never clash).</summary>
    public static string PartInstanceIdOf(string pid) => "rock_" + (pid.Length >= 8 ? pid.Substring(0, 8) : pid);

    /// <summary>The rock's held state: its saved module state when it has been loaded, else what the rules give it [H] (docs/41 §7), tracked from now on (a grabbed rock is known).</summary>
    public static HeldRock Hold(AsteroidState a, double universalTime)
    {
        var mass = a.MassTonnes;
        var ore = a.OreFraction;
        var m = a.Module;
        var state = SpaceObjectRules.IsTracked(a.DiscoveryState) ? a.DiscoveryState : SpaceObjectRules.StateTracked;
        var observed = SpaceObjectRules.IsTracked(a.DiscoveryState) ? a.LastObservedTime : universalTime;
        return new HeldRock(a.Name, a.Pid, PersistentIdOf(a), a.SizeClass, a.ShapeSeed,
            m?.PrefabBaseUrl ?? "Procedural/PA_" + a.SizeLetter,
            mass, m?.MassThresholdTonnes ?? SpaceObjectRules.ThresholdTonnes(mass, ore),
            m?.Abundance ?? 1.0, ore, state, observed, a.Lifetime, a.RefTime, a.Comet, !a.IsDisturbed);
    }

    /// <summary>Plan 1384: the size classes of the rocks of a part list that were undisturbed when grabbed (what an undisturbed-asteroid contract counts).</summary>
    public static List<int>? UndisturbedRockClasses(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        List<int>? classes = null;
        foreach (var part in Rocks(parts))
            if (TryRead(part, out var rock) && rock.WasUndisturbed)
                (classes ??= new List<int>()).Add(rock.SizeClass);
        return classes;
    }

    private static uint PersistentIdOf(AsteroidState a) =>
        uint.TryParse(First(a.Node, "persistentId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : (uint)AsteroidState.StableSeed(a.Pid);

    /// <summary>The part a craft carries for a held rock: its mass, no pose (the merge places it), and the three modules.</summary>
    public static CraftAssemblyPart PartFor(HeldRock rock) =>
        new(PartInstanceIdOf(rock.Pid), SpaceObjectRules.PartName, new Pose(Vec3.Zero, Quat.Identity), rock.CurrentMassTonnes * 1000.0,
            KeptModules: ModulesOf(rock));

    /// <summary>True when the part is a held rock (the asteroid part carrying its module state).</summary>
    public static bool IsRock(in CraftAssemblyPart part) =>
        string.Equals(part.PartName, SpaceObjectRules.PartName, StringComparison.Ordinal) && Module(part, "ModuleAsteroid") is not null;

    /// <summary>The part of a vessel that is a held rock, or null.</summary>
    public static CraftAssemblyPart? FindRock(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (parts is null)
            return null;
        foreach (var p in parts)
            if (IsRock(p))
                return p;
        return null;
    }

    /// <summary>Every held rock of a part list.</summary>
    public static IEnumerable<CraftAssemblyPart> Rocks(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (parts is null)
            yield break;
        foreach (var p in parts)
            if (IsRock(p))
                yield return p;
    }

    /// <summary>Reads the held rock a part carries; false when the part is not one or a module key is missing or unreadable.</summary>
    public static bool TryRead(in CraftAssemblyPart part, out HeldRock rock)
    {
        rock = null!;
        if (!IsRock(part))
            return false;
        var asteroid = Module(part, "ModuleAsteroid");
        var info = Module(part, "ModuleAsteroidInfo");
        var resource = Module(part, "ModuleAsteroidResource");
        if (asteroid is null || info is null || resource is null)
            return false;
        if (!Int(asteroid, "seed", out var seed) || !Int(asteroid, "periapsisSize", out var size)
            || !Dbl(info, "currentMass", out var mass) || !Dbl(info, "massThreshold", out var threshold)
            || !Dbl(resource, "abundance", out var abundance) || !Dbl(resource, "displayAbundance", out var display))
            return false;
        Int(asteroid, "periapsisState", out var state);
        Dbl(asteroid, "periapsisObserved", out var observed);
        var lifetime = Dbl(asteroid, "periapsisLifetime", out var life) ? life : double.PositiveInfinity;
        var refTime = Dbl(asteroid, "periapsisRefTime", out var reference) ? reference : double.PositiveInfinity;
        _ = uint.TryParse(First(asteroid, "periapsisPersistentId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var persistent);
        CometInfo? comet = null;
        var cometNode = asteroid.Nodes.FirstOrDefault(n => string.Equals(n.Name, CometRules.NodeName, StringComparison.Ordinal));
        if (CometInfo.TryFromNode(cometNode, out var readComet))
            comet = readComet;
        rock = new HeldRock(First(asteroid, "AsteroidName") ?? "", First(asteroid, "periapsisPid") ?? "", persistent, size, seed,
            First(asteroid, "prefabBaseURL") ?? "", mass, threshold, abundance, display, state, observed, lifetime, refTime, comet,
            !string.Equals(First(asteroid, "periapsisDisturbedAtGrab"), "True", StringComparison.Ordinal));
        return true;
    }

    /// <summary>The part with its rock's mass replaced (a drill took ore): the module's <c>currentMass</c> and the part's mass in kilograms, nothing else.</summary>
    public static CraftAssemblyPart WithMassTonnes(in CraftAssemblyPart part, double currentMassTonnes)
    {
        var modules = new List<ConfigNode>();
        foreach (var m in part.KeptModules ?? Array.Empty<ConfigNode>())
        {
            if (string.Equals(First(m, "name"), "ModuleAsteroidInfo", StringComparison.Ordinal))
            {
                var copy = AsteroidState.CloneNode(m);
                SetPair(copy, "currentMass", ConfigWriter.FormatFloat(currentMassTonnes));
                modules.Add(copy);
            }
            else
                modules.Add(m);
        }
        return part with { MassKg = currentMassTonnes * 1000.0, KeptModules = modules };
    }

    /// <summary>The asteroid vessel a released rock becomes again: its saved identity and module state, on the orbit it was let go on.</summary>
    public static AsteroidState ToAsteroid(HeldRock rock, OrbitalElements orbit)
    {
        var node = AsteroidGenerator.BuildNode(rock.Name, rock.Pid, rock.PersistentId, (uint)AsteroidState.StableSeed(rock.Pid + "part"), orbit, rock.SizeClass,
            rock.Lifetime, rock.LastObservedTime, rock, rock.Comet);
        if (!AsteroidState.TryFromNode(node, out var state) || state is null)
            throw new InvalidOperationException("The released asteroid does not read back.");
        // Plan 1384: it was held, so it is disturbed for good (a drill only ever works on a held rock, and a held rock only moves under physics as part of a vessel).
        return state.WithDisturbed();
    }

    /// <summary>The three module nodes of a held rock, in the original's key names plus the <c>periapsis</c> ones a release needs.</summary>
    public static List<ConfigNode> ModulesOf(HeldRock r)
    {
        var inv = CultureInfo.InvariantCulture;
        static void Pair(ConfigNode n, string k, string v) => n.Add(new ConfigPair(k, v));

        var asteroid = new ConfigNode("MODULE");
        Pair(asteroid, "name", "ModuleAsteroid");
        Pair(asteroid, "isEnabled", "True");
        Pair(asteroid, "stagingEnabled", "True");
        Pair(asteroid, "seed", r.Seed.ToString(inv));
        Pair(asteroid, "AsteroidName", r.Name);
        Pair(asteroid, "prefabBaseURL", r.PrefabBaseUrl);
        Pair(asteroid, "periapsisPid", r.Pid);
        Pair(asteroid, "periapsisPersistentId", r.PersistentId.ToString(inv));
        Pair(asteroid, "periapsisSize", r.SizeClass.ToString(inv));
        Pair(asteroid, "periapsisState", r.DiscoveryState.ToString(inv));
        Pair(asteroid, "periapsisObserved", ConfigWriter.FormatFloat(r.LastObservedTime));
        Pair(asteroid, "periapsisLifetime", ConfigWriter.FormatFloat(r.Lifetime));
        Pair(asteroid, "periapsisRefTime", ConfigWriter.FormatFloat(r.RefTime));
        Pair(asteroid, "periapsisDisturbedAtGrab", r.WasUndisturbed ? "False" : "True");
        if (r.Comet is { } comet)
            asteroid.Add(comet.ToNode()); // plan 1090: a grabbed comet keeps its type, class, seed and radius for the release

        var info = new ConfigNode("MODULE");
        Pair(info, "name", "ModuleAsteroidInfo");
        Pair(info, "isEnabled", "True");
        Pair(info, "currentMass", ConfigWriter.FormatFloat(r.CurrentMassTonnes));
        Pair(info, "massThreshold", ConfigWriter.FormatFloat(r.MassThresholdTonnes));

        var resource = new ConfigNode("MODULE");
        Pair(resource, "name", "ModuleAsteroidResource");
        Pair(resource, "isEnabled", "True");
        Pair(resource, "abundance", ConfigWriter.FormatFloat(r.Abundance));
        Pair(resource, "displayAbundance", ConfigWriter.FormatFloat(r.DisplayAbundance));
        Pair(resource, "resourceName", "Ore");
        return new List<ConfigNode> { asteroid, info, resource };
    }

    private static ConfigNode? Module(in CraftAssemblyPart part, string name)
    {
        if (part.KeptModules is null)
            return null;
        foreach (var m in part.KeptModules)
            if (string.Equals(First(m, "name"), name, StringComparison.Ordinal))
                return m;
        return null;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 ? values[0].Trim() : null;
    }

    private static bool Int(ConfigNode node, string key, out int value)
    {
        value = 0;
        return int.TryParse(First(node, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool Dbl(ConfigNode node, string key, out double value)
    {
        value = 0;
        return double.TryParse(First(node, key), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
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
