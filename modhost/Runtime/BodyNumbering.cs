// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1688: the original's body numbering (<c>flightGlobalsIndex</c>), which mods index <c>FlightGlobals.Bodies</c> by and which a save's
/// <c>ORBIT { REF = n }</c> records. The names are data literals a mod's configs and saves must match, not project text.
/// <para>
/// Evidence (the reference install's saves, every <c>REF</c> beside the vessel it belongs to): 0 holds only heliocentric asteroids, 1 the home
/// body's satellites and pad debris, 2 "Mun Orbit 1" / "MunLander", 3 "Minmus - Flats", 5 "Eve relay 5", 6 the "EVA on Duna" scenario's crew,
/// 8 the "Jool Aerobrake" scenario, 13 "Exploring Gilly", 16 "Prospecting Eeloo" <c>[C]</c> (9 of 17). The other eight (4, 7, 9 to 12, 14, 15)
/// appear in no save the install carries with a telling name and are the public body order <c>[P]</c>.
/// </para>
/// </summary>
public static class BodyNumbering
{
    private static readonly string[] Stock =
    {
        "Sun", "Kerbin", "Mun", "Minmus", "Moho", "Eve", "Duna", "Ike", "Jool", "Laythe", "Vall", "Bop", "Tylo", "Gilly", "Pol", "Dres", "Eeloo",
    };

    /// <summary>The stock system's size: a body outside it is numbered after these, in the order the host first names it (as an added system
    /// appends its bodies after the stock ones [P]).</summary>
    public static int StockCount => Stock.Length;

    /// <summary>The original's index of a stock body, or -1.</summary>
    public static int StockIndexOf(string name) => System.Array.IndexOf(Stock, name);
}
