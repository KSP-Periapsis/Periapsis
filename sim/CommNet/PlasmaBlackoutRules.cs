// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>
/// Plan 661: when re-entry plasma cuts the radio link (the game option <c>plasmaBlackout</c>, <see cref="CommNetOptions.PlasmaBlackout"/>). The input is the plasma level of
/// <c>AeroFxLevels.Plasma</c> (plan 646/657, 0 to 1), not the drawn node. The blackout starts at <see cref="OnLevel"/> and ends below <see cref="OffLevel"/>, so a craft at the edge of
/// the sheet does not flip the link every solve.
/// </summary>
public static class PlasmaBlackoutRules
{
    /// <summary>
    /// [H] The level the blackout starts at. Plan 657 puts a low-orbit re-entry's faint glow from about 50 km (level near 0.1) to clear by 45 km (near 0.7 and up); 0.35 starts the
    /// blackout once the sheet is clearly there, so it covers the bright part of the re-entry and not the first faint violet.
    /// </summary>
    public const double OnLevel = 0.35;

    /// <summary>[H] The level the blackout ends below (the lower edge of the hysteresis band): the sheet is fading and the antenna sees the sky again.</summary>
    public const double OffLevel = 0.15;

    /// <summary>The blackout state after one reading: on at <see cref="OnLevel"/> and above, off below <see cref="OffLevel"/>, unchanged between them. Always off with the option off.</summary>
    public static bool Next(bool optionOn, bool current, double plasmaLevel)
    {
        if (!optionOn)
            return false;
        if (plasmaLevel >= OnLevel)
            return true;
        if (plasmaLevel < OffLevel)
            return false;
        return current;
    }

    /// <summary>The text the HUD and the transmission refusal give for the blackout.</summary>
    public const string Reason = "radio blackout (re-entry plasma)";
}
