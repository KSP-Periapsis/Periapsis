// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed <c>ModuleResourceIntake</c> block from a part definition (plan 091). Read from the reference
/// install's part files (<c>analysis-tools/intakecensus.py</c>, 2026-10-09): 12 of 489 live parts carry the
/// module, and on 12 of 12 <c>resourceName = IntakeAir</c>, <c>area</c> (0.001 to 0.03) and <c>intakeSpeed</c>
/// (5 to 75) are present; a <c>machCurve</c> node is present on 11 of 12.
/// </summary>
/// <remarks>
/// The key names and values are <c>[C]</c> (read from the files). What the sim does with them is not this
/// type's concern; the production rule that uses <see cref="Area"/>, <see cref="IntakeSpeed"/> and
/// <see cref="MachCurve"/> is <c>[H]</c> (plan 091). That the x axis of <see cref="MachCurve"/> is Mach number
/// is <c>[H]</c>.
/// </remarks>
/// <param name="ResourceName">The resource the intake gathers. Defaults to <see cref="DefaultResourceName"/> when absent.</param>
/// <param name="Area">The <c>area</c> key, unitless in the config. 0 when absent.</param>
/// <param name="IntakeSpeed">The <c>intakeSpeed</c> key, m/s. 0 when absent.</param>
/// <param name="MachCurve">The <c>machCurve</c> node, or null when the part has none.</param>
public sealed record IntakeSpec(
    string ResourceName,
    double Area,
    double IntakeSpeed,
    HermiteCurve? MachCurve)
{
    /// <summary>The module's name in a part's <c>MODULE { name = ... }</c>; a byte-matched literal.</summary>
    public const string ModuleName = "ModuleResourceIntake";

    /// <summary>The resource all 12 stock intakes gather.</summary>
    public const string DefaultResourceName = "IntakeAir";

    /// <summary>
    /// Parse the first <c>ModuleResourceIntake</c> on <paramref name="definition"/>. Returns false when the
    /// part has none.
    /// </summary>
    public static bool TryParse(PartDefinition definition, out IntakeSpec? spec)
    {
        Guard.ThrowIfNull(definition);
        spec = null;

        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = child.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;

            var resource = DefaultResourceName;
            var res = child.GetValues("resourceName");
            if (res.Count > 0 && !string.IsNullOrWhiteSpace(res[0]))
                resource = res[0].Trim();

            spec = new IntakeSpec(
                resource,
                ReadDouble(child, "area"),
                ReadDouble(child, "intakeSpeed"),
                ModuleCurves.TryRead(child, "machCurve"));
            return true;
        }

        return false;
    }

    private static double ReadDouble(ConfigNode node, string key)
    {
        var vals = node.GetValues(key);
        return vals.Count > 0
               && double.TryParse(vals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? v
            : 0;
    }
}

/// <summary>
/// Reads a keyframe curve child node (<c>machCurve</c>, <c>velCurve</c>, <c>atmCurve</c>) of a part module
/// into a <see cref="HermiteCurve"/>. Tolerant like the wheel curve reader: a 4-field key keeps its tangents,
/// a 2- or 3-field key is read as <c>time value</c> (the corpus has 3-field keys the strict
/// <see cref="CurveNode"/> parser rejects).
/// </summary>
public static class ModuleCurves
{
    /// <summary>The curve under <paramref name="curveName"/> in <paramref name="module"/>, or null when absent or empty.</summary>
    public static HermiteCurve? TryRead(ConfigNode module, string curveName)
    {
        Guard.ThrowIfNull(module);
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, curveName, StringComparison.Ordinal))
                continue;

            var keys = new List<Keyframe>();
            foreach (var value in child.GetValues("key"))
            {
                var f = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 2 || !TryNum(f[0], out var t) || !TryNum(f[1], out var v))
                    continue;
                if (f.Length >= 4 && TryNum(f[2], out var inT) && TryNum(f[3], out var outT))
                    keys.Add(Keyframe.Explicit(t, v, inT, outT));
                else
                    keys.Add(Keyframe.Implicit(t, v));
            }

            if (keys.Count == 0)
                return null;
            // HermiteCurve requires ascending time; a stable sort keeps document order for ties.
            var ordered = keys.Select((k, i) => (k, i)).OrderBy(p => p.k.Time).ThenBy(p => p.i)
                .Select(p => p.k).ToList();
            return new HermiteCurve(ordered);
        }

        return null;
    }

    private static bool TryNum(string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
