// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Science;

namespace Periapsis.Sim.CommNet;

/// <summary>What one group of antennas of a type adds up to.</summary>
/// <param name="Count">Active antennas in the group.</param>
/// <param name="CombinableCount">How many of them combine.</param>
/// <param name="StrongestMetres">The strongest single antenna's power.</param>
/// <param name="CombinedMetres">The group's power under the combination rule: at least the strongest, at most the plain sum.</param>
public readonly record struct AntennaGroupPower(int Count, int CombinableCount, double StrongestMetres, double CombinedMetres)
{
    /// <summary>The empty group.</summary>
    public static readonly AntennaGroupPower None = new(0, 0, 0.0, 0.0);
}

/// <summary>
/// The combination of antennas (commnet step 01; plan 444 took the rule from the wiki's CommNet page, <c>[P]</c>, <see cref="CommNetTuning.WikiCommNetUrl"/>): the combinable antennas
/// form one set with the strongest P and the sum S of their powers, the set's power is <c>P x (S / P)^e</c> with e the power-weighted mean of their
/// <c>antennaCombinableExponent</c> (a plain sum when e is 1; two identical antennas of exponent 0.75 give 2^0.75, about 1.68 times one); a non-combinable antenna never adds and
/// stands alone; the group's power is the best of the set and the single non-combinable antennas.
/// </summary>
public static class AntennaCombination
{
    /// <summary>The combined power of one type's active antennas (they are assumed to share the type; the caller groups them).</summary>
    public static AntennaGroupPower Combine(IReadOnlyList<AntennaDefinition> antennas)
    {
        Guard.ThrowIfNull(antennas);
        if (antennas.Count == 0)
            return AntennaGroupPower.None;
        var strongest = 0.0;
        var setStrongest = 0.0;
        var setSum = 0.0;
        var setExponentWeighted = 0.0;
        var set = 0;
        var loneBest = 0.0;
        foreach (var a in antennas)
        {
            if (a.PowerMetres <= 0)
                continue;
            strongest = System.Math.Max(strongest, a.PowerMetres);
            if (a.Combinable)
            {
                set++;
                setSum += a.PowerMetres;
                setExponentWeighted += a.PowerMetres * a.CombinableExponent;
                setStrongest = System.Math.Max(setStrongest, a.PowerMetres);
            }
            else
            {
                loneBest = System.Math.Max(loneBest, a.PowerMetres);
            }
        }
        var combinedSet = set == 0 ? 0.0 : setStrongest * System.Math.Pow(setSum / setStrongest, setExponentWeighted / setSum);
        return new AntennaGroupPower(antennas.Count, set, strongest, System.Math.Max(combinedSet, loneBest));
    }
}

/// <summary>One part of a vessel with its transmitter modules and the state that decides whether they work.</summary>
/// <param name="PartId">The part's instance id.</param>
/// <param name="PartName">The part's name.</param>
/// <param name="Modules">Its <c>ModuleDataTransmitter</c> blocks in module order.</param>
/// <param name="IsDeployable">True for an antenna that must be extended before it works (a <c>ModuleDeployableAntenna</c> with an animation).</param>
/// <param name="IsExtended">True when a deployable antenna is fully extended (ignored when not deployable).</param>
public sealed record VesselAntennaPart(string PartId, string PartName, IReadOnlyList<DataTransmitterModule> Modules, bool IsDeployable, bool IsExtended);

/// <summary>One antenna of a vessel, working or not.</summary>
/// <param name="PartId">The part's instance id.</param>
/// <param name="PartName">The part's name.</param>
/// <param name="ModuleIndex">Which of the part's transmitter modules.</param>
/// <param name="Definition">The antenna.</param>
/// <param name="Active">False for a retracted deployable antenna.</param>
public sealed record VesselAntenna(string PartId, string PartName, int ModuleIndex, AntennaDefinition Definition, bool Active);

/// <summary>A vessel's antennas, grouped by type, with each group's combined power.</summary>
public sealed class VesselAntennaSummary
{
    /// <summary>Every antenna of the vessel, working or not, in part order.</summary>
    public IReadOnlyList<VesselAntenna> Antennas { get; }

    /// <summary>Transmitter modules whose type text was not recognised (none in the install).</summary>
    public int Unrecognised { get; }

    /// <summary>The built-in antennas of command parts, combined.</summary>
    public AntennaGroupPower Internal { get; }

    /// <summary>The direct antennas, combined.</summary>
    public AntennaGroupPower Direct { get; }

    /// <summary>The relay antennas, combined.</summary>
    public AntennaGroupPower Relay { get; }

    /// <summary>The direct and relay antennas combined as one set: the power of the vessel's own link (plan 444: a vessel relaying for others counts only its relay antennas, its own link counts both).</summary>
    public AntennaGroupPower Own { get; }

    internal VesselAntennaSummary(IReadOnlyList<VesselAntenna> antennas, int unrecognised, AntennaGroupPower internalPower, AntennaGroupPower direct, AntennaGroupPower relay, AntennaGroupPower own)
    {
        Antennas = antennas;
        Unrecognised = unrecognised;
        Internal = internalPower;
        Direct = direct;
        Relay = relay;
        Own = own;
    }

    /// <summary>True when at least one relay antenna works: the vessel can carry other vessels' signals (step 03).</summary>
    public bool HasRelay => Relay.Count > 0 && Relay.CombinedMetres > 0;

    /// <summary>The group of a type.</summary>
    public AntennaGroupPower Of(AntennaType type) => type switch
    {
        AntennaType.Direct => Direct,
        AntennaType.Relay => Relay,
        _ => Internal,
    };

    /// <summary>The power of the vessel's own link: the direct and relay antennas combined, or the built-in antenna when that is stronger.</summary>
    public double BestCombinedMetres => System.Math.Max(Internal.CombinedMetres, Own.CombinedMetres);

    /// <summary>One line for the debug readout: <c>direct 500 km (2 antennas, 2 combine) | relay 2 Gm | internal 5 km</c>, <c>none</c> for an empty group.</summary>
    public string DebugLine => string.Join(" | ", new[] { Describe(AntennaType.Direct), Describe(AntennaType.Relay), Describe(AntennaType.Internal) });

    private string Describe(AntennaType type)
    {
        var group = Of(type);
        var word = AntennaDefinition.TypeWord(type);
        if (group.Count == 0)
            return word + " none";
        var detail = group.Count == 1 ? "" : string.Format(CultureInfo.InvariantCulture, " ({0} antennas, {1} combine)", group.Count, group.CombinableCount);
        return word + " " + AntennaUnits.Format(group.CombinedMetres) + detail;
    }
}

/// <summary>A vessel's antenna power (commnet step 01).</summary>
public static class VesselAntennas
{
    /// <summary>
    /// Summarises the antennas of a vessel's parts. A deployable antenna works only when extended; an antenna of any other part always works. A part without a transmitter module has no
    /// antenna (the install gives every command part its own internal one, so no part is assumed a minimal one <c>[VERIFY: a bare probe core's range in play]</c>).
    /// </summary>
    public static VesselAntennaSummary Summarise(IEnumerable<VesselAntennaPart> parts, CommNetTuning? tuning = null)
    {
        Guard.ThrowIfNull(parts);
        var all = new List<VesselAntenna>();
        var unrecognised = 0;
        var internalSet = new List<AntennaDefinition>();
        var directSet = new List<AntennaDefinition>();
        var relaySet = new List<AntennaDefinition>();
        foreach (var part in parts)
        {
            for (var i = 0; i < part.Modules.Count; i++)
            {
                if (AntennaDefinition.From(part.Modules[i], tuning) is not { } definition)
                {
                    unrecognised++;
                    continue;
                }
                var active = !part.IsDeployable || part.IsExtended;
                all.Add(new VesselAntenna(part.PartId, part.PartName, i, definition, active));
                if (!active)
                    continue;
                (definition.Type switch { AntennaType.Direct => directSet, AntennaType.Relay => relaySet, _ => internalSet }).Add(definition);
            }
        }
        var ownSet = new List<AntennaDefinition>(directSet);
        ownSet.AddRange(relaySet);
        return new VesselAntennaSummary(all, unrecognised, AntennaCombination.Combine(internalSet), AntennaCombination.Combine(directSet), AntennaCombination.Combine(relaySet),
            AntennaCombination.Combine(ownSet));
    }
}
