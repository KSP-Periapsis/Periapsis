// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;

namespace Periapsis.Data.Science;

/// <summary>
/// Plan 1476 <b>[P]</b>: the situation rules a plugin experiment module adds to the stock experiment run. A plugin module's stock equivalent (<c>DMagicScienceModules</c>) writes one
/// <c>periapsisRule</c> into the <c>ModuleScienceExperiment</c> node it makes, and the session reads it back through <see cref="Periapsis.Data.Science.ScienceExperimentModule.Rule"/>. The rules are
/// those of DMagic Orbital Science's published source (https://github.com/DMagic1/Orbital-Science, <c>Source/Part Modules</c>, read as text; no binary opened): the recon scope and the SIGINT
/// dish widen the "in space low" band of the body (to 5 and 10 times its space threshold), the bathymetry sensor reports "splashed" in the sea and "in space high" everywhere else with a depth
/// word on the biome, the bio drill needs an atmosphere or one of seven bodies its code names.
/// </summary>
public static class ScienceModuleRules
{
    /// <summary>The config key a stock equivalent writes (ours; no shipped config uses it).</summary>
    public const string RuleKey = "periapsisRule";

    /// <summary>Rule prefix: <c>space-scale:5</c> multiplies the body's space threshold (the in space low / high boundary) by 5.</summary>
    public const string SpaceScalePrefix = "space-scale:";

    /// <summary>Rule: splashed in the sea, in space high otherwise; the biome carries <see cref="ShallowSuffix"/> (<c>[H]</c>: the depth of a part is not simulated, so a floating part is shallow).</summary>
    public const string Bathymetry = "bathymetry";

    /// <summary>Rule: the body has an atmosphere or is one of <see cref="BioDrillBodies"/>.</summary>
    public const string AtmosphereOrListedBody = "atmosphere-or-listed-body";

    /// <summary>The depth word the bathymetry biome gets for a part at the surface.</summary>
    public const string ShallowSuffix = "Shallow";

    /// <summary>The bodies the bio drill's published code names besides any body with an atmosphere. Data literals: the rule matches the body's own name.</summary>
    public static readonly string[] BioDrillBodies = { "Eve", "Kerbin", "Duna", "Laythe", "Bop", "Vall", "Slate" };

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
        if (!string.Equals(rule, AtmosphereOrListedBody, StringComparison.Ordinal) || bodyHasAtmosphere)
            return null;
        return Array.IndexOf(BioDrillBodies, bodyName) >= 0 ? null : "not on this body";
    }
}
