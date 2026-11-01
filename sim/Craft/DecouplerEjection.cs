// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Separation push of a decoupler, from its part definition's <c>ejectionForce</c> key on a
/// <c>ModuleDecouple</c> / <c>ModuleAnchoredDecoupler</c> module.
/// </summary>
/// <remarks>
/// [P] <c>ejectionForce</c> is an impulse in kilogram-force seconds (kgf·s). The unit is not
/// determinable from the data files; it comes from public player documentation (the community
/// wiki), supplied by the user. So a radial decoupler's 250 is 250 × g₀ ≈ 2,452 N·s, about
/// 0.4 m/s on a 6 t booster. An earlier cut guessed kN over one 0.02 s tick, which gave twice
/// that. The impulse is applied once, split equal and opposite between the pieces
/// (<c>World.DecouplerSplit</c>).
/// </remarks>
public static class DecouplerEjection
{
    /// <summary>Standard gravity, N per kgf.</summary>
    public const double NewtonsPerKilogramForce = 9.80665;

    private static readonly string[] DecouplerModules = { "ModuleDecouple", "ModuleAnchoredDecoupler" };

    /// <summary>Ejection impulse in N·s, or 0 when the part declares none.</summary>
    public static double ImpulseNewtonSeconds(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || System.Array.IndexOf(DecouplerModules, names[0].Trim()) < 0)
                continue;
            var raw = module.GetValues("ejectionForce");
            if (raw.Count > 0
                && double.TryParse(raw[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var kgfSeconds)
                && kgfSeconds > 0)
                return kgfSeconds * NewtonsPerKilogramForce;
        }
        return 0;
    }

    /// <summary>[H] the undock push when a docking port's module names none: the original's own default, 0.1 kN, taken as acting for one second.</summary>
    public const double DefaultUndockImpulseNewtonSeconds = 100.0;

    /// <summary>
    /// Plan 1380: the separation impulse (N·s) of undocking at a docking port: the <c>undockEjectionForce</c> key of its
    /// <c>ModuleDockingNode</c> (kN, [H] acting for one second) when it has one, else <see cref="DefaultUndockImpulseNewtonSeconds"/>.
    /// The installed stock ports carry no such key (0 of 13 modules), so the default is what the stock game gives. 0 for a part with no docking module.
    /// </summary>
    public static double UndockImpulseNewtonSeconds(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleDockingNode", StringComparison.Ordinal))
                continue;
            var raw = module.GetValues("undockEjectionForce");
            if (raw.Count > 0
                && double.TryParse(raw[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var kn)
                && kn >= 0)
                return kn * 1000.0;
            return DefaultUndockImpulseNewtonSeconds;
        }
        return 0;
    }

    /// <summary>Plan 747: what a decoupler's module says about where it cuts: the node id of <c>explosiveNodeID</c> (null when absent) and <c>isOmniDecoupler</c> (both sides separate).</summary>
    public static (string? ExplosiveNodeId, bool Omni) CutSpec(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || System.Array.IndexOf(DecouplerModules, names[0].Trim()) < 0)
                continue;
            var node = module.GetValues("explosiveNodeID");
            var omni = module.GetValues("isOmniDecoupler");
            return (node.Count > 0 && node[0].Trim().Length > 0 ? node[0].Trim() : null,
                omni.Count > 0 && string.Equals(omni[0].Trim(), "true", StringComparison.OrdinalIgnoreCase));
        }
        return (null, false);
    }
}
