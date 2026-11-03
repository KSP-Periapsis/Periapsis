// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The crew factor of a converter or drill module (plan 1458): the module's <c>UseSpecialistBonus</c>, <c>SpecialistBonusBase</c>, <c>SpecialistEfficiencyFactor</c> and
/// <c>ExperienceEffect</c> keys (the install: base 0.05 and factor 0.2 on all 14 modules that use it; the two fuel cells say <c>UseSpecialistBonus = false</c>).
/// The rate is <c>Base</c> with nobody aboard who has the effect, else <c>Base + Factor x (level + 1)</c> of the highest-level such person: 25 % at level 0 to 125 % at level 5
/// (<c>[P]</c>, the public wiki's Engineer page, https://wiki.kerbalspaceprogram.com/wiki/Engineer, and the Drill-O-Matic and Convert-O-Tron 250 pages; the formula is the install's keys).
/// </summary>
/// <param name="Effect">The <c>ExperienceEffect</c>: the name of an <c>EFFECT</c> in a trait of <c>Traits.cfg</c> (<c>ConverterSkill</c>, <c>DrillSkill</c>); which trait carries it is the trait file's to say.</param>
/// <param name="Base">The rate with nobody aboard who has the effect.</param>
/// <param name="Factor">The rate added per level step.</param>
public sealed record SpecialistBonus(string Effect, double Base, double Factor)
{
    /// <summary>The install's base (<c>SpecialistBonusBase</c>), for fixtures.</summary>
    public const double StockBase = 0.05;

    /// <summary>The install's factor (<c>SpecialistEfficiencyFactor</c>), for fixtures.</summary>
    public const double StockFactor = 0.2;

    /// <summary>The factor for a best level (0 to 5) of a person with the effect, or <see cref="Base"/> for nobody.</summary>
    public double Multiplier(int? level) => level is { } l ? Base + Factor * (Math.Clamp(l, 0, 5) + 1) : Base;

    /// <summary>The module's bonus, or null when it names none: no <c>UseSpecialistBonus = true</c>, or no <c>ExperienceEffect</c> to say whose skill counts (then there is no crew factor).</summary>
    public static SpecialistBonus? Read(ConfigNode module)
    {
        Guard.ThrowIfNull(module);
        if (module.GetValues("UseSpecialistBonus") is not { Count: > 0 } use || !string.Equals(use[0].Trim(), "true", StringComparison.OrdinalIgnoreCase))
            return null;
        if (module.GetValues("ExperienceEffect") is not { Count: > 0 } effect || string.IsNullOrWhiteSpace(effect[0]))
            return null;
        return new SpecialistBonus(effect[0].Trim(), Number(module, "SpecialistBonusBase", StockBase), Number(module, "SpecialistEfficiencyFactor", StockFactor));
    }

    private static double Number(ConfigNode node, string key, double fallback) =>
        node.GetValues(key) is { Count: > 0 } v && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : fallback;
}
