// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 688 (docs/41 §3.4, §7): makes a new asteroid from the game's seed and a running count, deterministically (the same seed and count give the same rock on every machine).
/// The ranges are the ones saved asteroids show ([P]); the draws inside them and the mass are ours ([H]); the rock is made <i>unloaded</i> as the original's are: a name, an orbit,
/// a <c>DISCOVERY</c> node and a stub part, no module state until it is loaded in flight (260 of 269 saved asteroids are exactly that, docs/41 §3.3).
/// </summary>
public static class AsteroidGenerator
{
    /// <summary>A splitmix64 stream: one number per call, the same on every runtime.</summary>
    internal struct Stream
    {
        private ulong _state;

        public Stream(int gameSeed, int index)
        {
            _state = unchecked(((ulong)(uint)gameSeed << 32 | (uint)index) * 0x9E3779B97F4A7C15UL + 0x2545F4914F6CDD1DUL);
        }

        public ulong NextBits()
        {
            _state = unchecked(_state + 0x9E3779B97F4A7C15UL);
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public double Next() => (NextBits() >> 11) * (1.0 / 9007199254740992.0);

        public double Between(double low, double high) => low + (high - low) * Next();
    }

    /// <summary>
    /// The size class a draw lands in, by <see cref="SpaceObjectRules.SizeWeights"/> [P].
    /// </summary>
    public static int PickSize(double unit)
    {
        double total = 0;
        foreach (var w in SpaceObjectRules.SizeWeights)
            total += w;
        var target = unit * total;
        for (var i = 0; i < SpaceObjectRules.SizeWeights.Length; i++)
        {
            target -= SpaceObjectRules.SizeWeights[i];
            if (target < 0)
                return i;
        }
        return SpaceObjectRules.SizeClassCount - 1;
    }

    /// <summary>
    /// Makes asteroid number <paramref name="index"/> of a game: found at <paramref name="universalTime"/> on a heliocentric orbit about the home body's own distance from the star.
    /// </summary>
    /// <param name="gameSeed">The save's <c>GameSeed</c>.</param>
    /// <param name="index">The running count of spawned objects (stored in the save; never reused).</param>
    /// <param name="universalTime">When it appears; its orbit's epoch and the start of its lifetime.</param>
    /// <param name="starBodyId">The body the orbit is about (the root of the body tree).</param>
    /// <param name="homeSemiMajorAxis">The home body's semi-major axis about the star, metres.</param>
    public static AsteroidState Generate(int gameSeed, int index, double universalTime, int starBodyId, double homeSemiMajorAxis)
    {
        var s = new Stream(gameSeed, index);
        var size = PickSize(s.Next());
        var sma = homeSemiMajorAxis * s.Between(SpaceObjectRules.SmaRatioMin, SpaceObjectRules.SmaRatioMax);
        var ecc = SpaceObjectRules.EccentricityMax * Square(s.Next());
        var inclination = SpaceObjectRules.InclinationMaxDegrees * Square(s.Next());
        var lpe = s.Between(0.0, 360.0);
        var lan = s.Between(0.0, 360.0);
        var mna = s.Between(0.0, 2.0 * System.Math.PI);
        var lifetime = s.Between(SpaceObjectRules.LifetimeMinSeconds, SpaceObjectRules.RefTimeSeconds);
        var name = NameFrom(ref s);
        var pid = HexId(ref s);
        var persistent = (uint)(s.NextBits() >> 32);
        var partUid = (uint)(s.NextBits() >> 32);

        var orbit = OrbitalElements.FromSaveDegrees(sma, ecc, inclination, lpe, lan, mna, universalTime, starBodyId);
        var node = BuildNode(name, pid, persistent, partUid, orbit, size, lifetime, universalTime);
        if (!AsteroidState.TryFromNode(node, out var state) || state is null)
            throw new InvalidOperationException("The generated asteroid does not read back.");
        return state;
    }

    /// <summary>
    /// An asteroid of a chosen class on a chosen orbit (a scenario, a test, a script that needs a rock somewhere in particular); the name, ids and lifetime are drawn as <see cref="Generate"/> does.
    /// </summary>
    public static AsteroidState GenerateAt(int gameSeed, int index, double universalTime, OrbitalElements orbit, int size)
    {
        var s = new Stream(gameSeed, index);
        var lifetime = s.Between(SpaceObjectRules.LifetimeMinSeconds, SpaceObjectRules.RefTimeSeconds);
        var name = NameFrom(ref s);
        var pid = HexId(ref s);
        var persistent = (uint)(s.NextBits() >> 32);
        var partUid = (uint)(s.NextBits() >> 32);
        var node = BuildNode(name, pid, persistent, partUid, orbit, size, lifetime, universalTime);
        if (!AsteroidState.TryFromNode(node, out var state) || state is null)
            throw new InvalidOperationException("The generated asteroid does not read back.");
        return state;
    }

    private static double Square(double x) => x * x;

    /// <summary><c>Ast. XXX-nnn</c>: three capitals, a dash, three digits (269 of 269 saved names) [C].</summary>
    internal static string NameFrom(ref Stream s)
    {
        var chars = new char[3];
        for (var i = 0; i < 3; i++)
            chars[i] = (char)('A' + (int)(s.NextBits() % 26));
        var digits = (int)(s.NextBits() % 1000);
        return "Ast. " + new string(chars) + "-" + digits.ToString("000", CultureInfo.InvariantCulture);
    }

    internal static string HexId(ref Stream s)
    {
        var a = s.NextBits();
        var b = s.NextBits();
        return a.ToString("x16", CultureInfo.InvariantCulture) + b.ToString("x16", CultureInfo.InvariantCulture);
    }

    /// <param name="held">Plan 697: a rock that was held (and is let go): its part carries the module state and its mass, and its discovery state and clock are the ones it had.</param>
    internal static ConfigNode BuildNode(string name, string pid, uint persistentId, uint partUid, OrbitalElements orbit, int size, double lifetime, double ut, HeldRock? held = null, CometInfo? comet = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var vessel = new ConfigNode("VESSEL");
        void Pair(ConfigNode n, string k, string v) => n.Add(new ConfigPair(k, v));
        Pair(vessel, "pid", pid);
        Pair(vessel, "persistentId", persistentId.ToString(inv));
        Pair(vessel, "name", name);
        Pair(vessel, "type", SpaceObjectRules.VesselType);
        Pair(vessel, "sit", SpaceObjectRules.Situation);
        Pair(vessel, "landed", "False");
        Pair(vessel, "splashed", "False");
        Pair(vessel, "met", "0");
        Pair(vessel, "lct", ConfigWriter.FormatFloat(ut));
        Pair(vessel, "lastUT", "-1");
        Pair(vessel, "root", "0");
        Pair(vessel, "prst", "False");
        Pair(vessel, "ref", "0");
        Pair(vessel, "ctrl", "False");
        vessel.Add(Periapsis.Sim.Config.OrbitConfigMap.ToNode(orbit));

        var part = new ConfigNode("PART");
        Pair(part, "name", comet is null ? SpaceObjectRules.PartName : CometRules.PartName);
        Pair(part, "uid", partUid.ToString(inv));
        Pair(part, "mid", partUid.ToString(inv));
        Pair(part, "persistentId", ((uint)unchecked(partUid * 2654435761u)).ToString(inv));
        Pair(part, "parent", "0");
        Pair(part, "position", "0,0,0");
        Pair(part, "rotation", "0,0,0,1");
        Pair(part, "mass", ConfigWriter.FormatFloat(held?.CurrentMassTonnes ?? SpaceObjectRules.StubMassTonnes));
        if (held is not null)
            foreach (var module in HeldAsteroid.ModulesOf(held))
                part.Add(module);
        vessel.Add(part);

        var discovery = new ConfigNode("DISCOVERY");
        Pair(discovery, "state", (held?.DiscoveryState ?? SpaceObjectRules.StateUntracked).ToString(inv));
        Pair(discovery, "lastObservedTime", ConfigWriter.FormatFloat(ut));
        Pair(discovery, "lifetime", ConfigWriter.FormatFloat(lifetime));
        Pair(discovery, "refTime", ConfigWriter.FormatFloat(held?.RefTime ?? SpaceObjectRules.RefTimeSeconds));
        Pair(discovery, "size", size.ToString(inv));
        vessel.Add(discovery);
        if (comet is { } info)
            vessel.Add(info.ToNode());
        return vessel;
    }
}
