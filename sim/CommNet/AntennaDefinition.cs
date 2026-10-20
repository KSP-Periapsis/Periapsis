// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Science;

namespace Periapsis.Sim.CommNet;

/// <summary>What an antenna is for (the install's <c>antennaType</c> text, commnet step 01).</summary>
public enum AntennaType
{
    /// <summary>The short-range antenna built into command parts (38 of the 49 transmitter blocks of the install).</summary>
    Internal,

    /// <summary>Reaches the home network and relays; cannot carry other vessels' signals.</summary>
    Direct,

    /// <summary>Reaches the home network and other vessels, and carries their signals on.</summary>
    Relay,
}

/// <summary>
/// One antenna as the part's config states it (commnet step 01, <c>docs/38</c>). Power is a range in metres; combinability and its exponent are the config's own values where it
/// states them and <see cref="CommNetTuning"/>'s labelled <c>[H]</c> defaults where it does not.
/// </summary>
/// <param name="Type">Internal, direct or relay.</param>
/// <param name="PowerMetres"><c>antennaPower</c>.</param>
/// <param name="Combinable">Whether this antenna adds to others of its type (stated, else the tuning default).</param>
/// <param name="CombinableExponent">The exponent of the combination (stated, else the tuning default).</param>
/// <param name="CombinableStated">True when the config carries <c>antennaCombinable</c>.</param>
/// <param name="ExponentStated">True when the config carries <c>antennaCombinableExponent</c>.</param>
/// <param name="PacketSizeMits"><c>packetSize</c>.</param>
/// <param name="PacketIntervalSeconds"><c>packetInterval</c>.</param>
/// <param name="PacketResourceCost"><c>packetResourceCost</c>, in charge per packet.</param>
public sealed record AntennaDefinition(
    AntennaType Type,
    double PowerMetres,
    bool Combinable,
    double CombinableExponent,
    bool CombinableStated,
    bool ExponentStated,
    double PacketSizeMits,
    double PacketIntervalSeconds,
    double PacketResourceCost)
{
    /// <summary>Reads the type text; false for a text that is not one of the three (the census reports every such text).</summary>
    public static bool TryParseType(string? text, out AntennaType type)
    {
        switch (text?.Trim().ToUpperInvariant())
        {
            case "INTERNAL":
                type = AntennaType.Internal;
                return true;
            case "DIRECT":
                type = AntennaType.Direct;
                return true;
            case "RELAY":
                type = AntennaType.Relay;
                return true;
            default:
                type = AntennaType.Internal;
                return false;
        }
    }

    /// <summary>
    /// The antenna of a transmitter module, or null when its type text is not recognised. Absent combinability and exponent take <paramref name="tuning"/>'s defaults (the current
    /// table when null).
    /// </summary>
    public static AntennaDefinition? From(DataTransmitterModule module, CommNetTuning? tuning = null)
    {
        Guard.ThrowIfNull(module);
        if (!TryParseType(module.AntennaType, out var type))
            return null;
        tuning ??= CommNetTuning.Current;
        return new AntennaDefinition(
            type, module.AntennaPower,
            module.Combinable ?? tuning.DefaultCombinable, module.CombinableExponent ?? tuning.DefaultCombinableExponent,
            module.Combinable is not null, module.CombinableExponent is not null,
            module.PacketSizeMits, module.PacketIntervalSeconds, module.PacketResourceCost);
    }

    /// <summary>The lower-case word for a type: <c>internal</c>, <c>direct</c>, <c>relay</c>.</summary>
    public static string TypeWord(AntennaType type) => type switch
    {
        AntennaType.Direct => "direct",
        AntennaType.Relay => "relay",
        _ => "internal",
    };
}

/// <summary>A range in metres written in the unit that reads best (m, km, Mm, Gm, Tm).</summary>
public static class AntennaUnits
{
    /// <summary>"5 km", "500 km", "2 Gm", "100 Gm": up to three significant digits, no trailing zeros, the unit chosen so the number is 1 to 999.</summary>
    public static string Format(double metres)
    {
        if (double.IsNaN(metres) || double.IsInfinity(metres))
            return "n/a";
        var abs = System.Math.Abs(metres);
        var (divisor, unit) = abs >= 1e12 ? (1e12, "Tm") : abs >= 1e9 ? (1e9, "Gm") : abs >= 1e6 ? (1e6, "Mm") : abs >= 1e3 ? (1e3, "km") : (1.0, "m");
        var scaled = metres / divisor;
        var digits = System.Math.Abs(scaled) >= 100 ? "0" : System.Math.Abs(scaled) >= 10 ? "0.#" : "0.##";
        return scaled.ToString(digits, CultureInfo.InvariantCulture) + " " + unit;
    }
}
