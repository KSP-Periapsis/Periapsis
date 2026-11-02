// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1402: what one scanner module of a part senses (the generic coverage layer, docs/plans/1400-scansat.md). <paramref name="TypeBits"/> is a set of scan-type bits (one bit per kind of map);
/// <paramref name="Fov"/> is the half swath in degrees at <paramref name="BestAlt"/> or above; nothing is sensed below <paramref name="MinAlt"/> or above <paramref name="MaxAlt"/> (metres above the
/// surface); <paramref name="RequireLight"/> needs the surface under the craft sunlit; <paramref name="EcRate"/> is the electric charge drawn per second while scanning. Any mod's scanner module
/// gives its numbers through <see cref="ScannerModuleDefinition.ReadSpec"/>; the sim's coverage layer knows nothing of the mod.
/// </summary>
public sealed record ScannerSpec(int TypeBits, double Fov, double MinAlt, double MaxAlt, double BestAlt, bool RequireLight, string ScanName, double EcRate)
{
    /// <summary>
    /// Why the scanner senses nothing at <paramref name="altitude"/> (metres above the surface) with the ground <paramref name="sunlit"/> or not, or null when it does. <paramref name="soiRadius"/> is the
    /// body's sphere of influence radius above the surface (metres; use <c>double.MaxValue</c> for none): the published rule clamps the floor to 100 km below it and the ceiling to it [P].
    /// </summary>
    public string? Refusal(double altitude, bool sunlit, double soiRadius = double.MaxValue)
    {
        if (RequireLight && !sunlit)
            return "no light";
        if (altitude < System.Math.Min(MinAlt, soiRadius - 100_000.0))
            return "too low";
        if (altitude > System.Math.Min(MaxAlt, soiRadius))
            return "too high";
        return null;
    }

    /// <summary>The half swath in degrees at <paramref name="altitude"/>, before the small-body scale: the listed fov at or above the best altitude, shrinking linearly below it [P].</summary>
    public double FovAt(double altitude, double soiRadius = double.MaxValue)
    {
        var best = System.Math.Min(BestAlt, soiRadius);
        return altitude < best && best > 0.0 ? Fov * altitude / best : Fov;
    }
}

/// <summary>
/// A module definition for a scanner (plan 1402): registered in <see cref="ModuleBehaviourRegistry"/> like any module, and additionally says what the module senses, so the session's scan
/// driver finds every scanner of every mod through one rule.
/// </summary>
public abstract class ScannerModuleDefinition : ModuleBehaviourDefinition
{
    /// <summary>The scanner's numbers from its module node, or null when the node senses nothing.</summary>
    public abstract ScannerSpec? ReadSpec(Periapsis.Data.Config.ConfigNode module);
}

/// <summary>The scanner modules of a part (plan 1402): the specs of its registered scanner modules, in module order.</summary>
public static class ScannerSpecs
{
    private static readonly ConditionalWeakTable<PartDefinition, IReadOnlyList<(string Module, ScannerSpec Spec)>> Cache = new();

    private static readonly IReadOnlyList<(string Module, ScannerSpec Spec)> None = Array.Empty<(string, ScannerSpec)>();

    /// <summary>The scanner specs of a part definition (read once per definition; the list is shared and empty when the part has none).</summary>
    public static IReadOnlyList<(string Module, ScannerSpec Spec)> Of(PartDefinition part) => Cache.GetValue(part, Read);

    private static IReadOnlyList<(string Module, ScannerSpec Spec)> Read(PartDefinition part)
    {
        List<(string, ScannerSpec)>? list = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !ModuleBehaviourRegistry.TryGet(names[0].Trim(), out var definition) || definition is not ScannerModuleDefinition scanner)
                continue;
            if (scanner.ReadSpec(node) is { } spec && spec.TypeBits != 0)
                (list ??= new List<(string, ScannerSpec)>()).Add((scanner.Name, spec));
        }
        return list is null ? None : list;
    }
}
