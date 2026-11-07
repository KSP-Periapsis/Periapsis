// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Data.Science;

namespace Periapsis.Sim.Science;

/// <summary>
/// The six situations a science subject is in (plan 404, <c>docs/33</c> section 5). The values are the situation bits of
/// <see cref="ScienceSituationMask"/>, so a situation indexes an experiment's masks directly.
/// </summary>
public enum ScienceSituation
{
    Landed = 1,
    Splashed = 2,
    FlyingLow = 4,
    FlyingHigh = 8,
    InSpaceLow = 16,
    InSpaceHigh = 32,
}

/// <summary>Names and bits of <see cref="ScienceSituation"/>.</summary>
public static class ScienceSituationNames
{
    /// <summary>The situation as a mask bit.</summary>
    public static ScienceSituationMask ToMask(this ScienceSituation situation) => (ScienceSituationMask)(int)situation;

    /// <summary>
    /// The token the install result keys and subject ids use for the situation (<c>docs/14</c> 7.22.5): <c>SrfLanded</c>,
    /// <c>SrfSplashed</c>, <c>FlyingLow</c>, <c>FlyingHigh</c>, <c>InSpaceLow</c>, <c>InSpaceHigh</c>.
    /// </summary>
    public static string Token(this ScienceSituation situation) => situation switch
    {
        ScienceSituation.Landed => "SrfLanded",
        ScienceSituation.Splashed => "SrfSplashed",
        ScienceSituation.FlyingLow => "FlyingLow",
        ScienceSituation.FlyingHigh => "FlyingHigh",
        ScienceSituation.InSpaceLow => "InSpaceLow",
        _ => "InSpaceHigh",
    };

    /// <summary>Plain words for a readout ("landed", "flying low", "in space high").</summary>
    public static string Words(this ScienceSituation situation) => situation switch
    {
        ScienceSituation.Landed => OwnText.Get("#PERI_sit_landed"),
        ScienceSituation.Splashed => OwnText.Get("#PERI_sit_splashed"),
        ScienceSituation.FlyingLow => OwnText.Get("#PERI_sit_flying_low"),
        ScienceSituation.FlyingHigh => OwnText.Get("#PERI_sit_flying_high"),
        ScienceSituation.InSpaceLow => OwnText.Get("#PERI_sit_space_low"),
        _ => OwnText.Get("#PERI_sit_space_high"),
    };
}
