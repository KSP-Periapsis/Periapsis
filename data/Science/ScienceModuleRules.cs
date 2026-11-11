// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;

namespace Periapsis.Data.Science;

/// <summary>
/// Plan 1476 <b>[P]</b>: the situation rules a plugin experiment module adds to the stock experiment run. A plugin module's stock equivalent (a mod project's module definition) writes one
/// <c>periapsisRule</c> into the <c>ModuleScienceExperiment</c> node it makes, and the session reads it back through <see cref="Periapsis.Data.Science.ScienceExperimentModule.Rule"/>. The rules are generic
/// situation rules and say nothing of a mod (plan 1532 moved the mod's numbers into its own project): a rule that widens the "in space low" band of the body to a multiple of its space threshold, one that reports
/// "splashed" in the sea and "in space high" everywhere else with a depth word on the biome, and one that needs an atmosphere or a listed set of bodies.
/// </summary>
public static partial class ScienceModuleRules
{
    /// <summary>The config key a stock equivalent writes (ours; no shipped config uses it).</summary>
    public const string RuleKey = "periapsisRule";

    /// <summary>The config key (ours) a stock equivalent writes when the plugin module files only a share of the experiment's full result (plan 1613); absent means 1.</summary>
    public const string ResultScaleKey = "periapsisResultScale";

    /// <summary>Rule prefix: <c>space-scale:5</c> multiplies the body's space threshold (the in space low / high boundary) by 5.</summary>
    public const string SpaceScalePrefix = "space-scale:";

    /// <summary>Rule: splashed in the sea, in space high otherwise; the biome carries <see cref="ShallowSuffix"/> (<c>[H]</c>: the depth of a part is not simulated, so a floating part is shallow).</summary>
    public const string Bathymetry = "bathymetry";

    /// <summary>Rule prefix: <c>atmosphere-or-bodies:A,B</c> needs an atmosphere on the body or one of the listed body names (data literals: the rule matches the body's own name).</summary>
    public const string AtmosphereOrBodiesPrefix = "atmosphere-or-bodies:";

    /// <summary>The depth word the bathymetry biome gets for a part at the surface.</summary>
    public const string ShallowSuffix = "Shallow";

    /// <summary>The rule text for <see cref="AtmosphereOrBodiesPrefix"/> and <paramref name="bodies"/>.</summary>
    public static string AtmosphereOrBodies(IEnumerable<string> bodies) => AtmosphereOrBodiesPrefix + string.Join(",", bodies);

    /// <summary>The factor of the body's space threshold a rule asks for (1 when the rule says none).</summary>
    public static double SpaceScale(string? rule)
    {
        if (rule is not null && rule.StartsWith(SpaceScalePrefix, StringComparison.Ordinal)
            && double.TryParse(rule.AsSpan(SpaceScalePrefix.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && f > 0.0 && !double.IsInfinity(f))
            return f;
        return 1.0;
    }

    /// <summary>True for the bathymetry rule.</summary>
    public static bool IsBathymetry(string? rule) => string.Equals(rule, Bathymetry, StringComparison.Ordinal);

    /// <summary>Why a rule refuses the experiment over this body, or null when it does not.</summary>
    public static string? BodyRefusal(string? rule, string bodyName, bool bodyHasAtmosphere)
    {
        if (rule is null || !rule.StartsWith(AtmosphereOrBodiesPrefix, StringComparison.Ordinal) || bodyHasAtmosphere)
            return null;
        return Array.IndexOf(rule.Substring(AtmosphereOrBodiesPrefix.Length).Split(','), bodyName) >= 0 ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_sr_not_on_body");
    }
}
