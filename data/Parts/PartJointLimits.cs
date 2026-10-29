// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 729: a part's attachment strength, the <c>breakingForce</c> and <c>breakingTorque</c> keys of its config. The install has them on about a third of its stock parts
/// (20 to 2048, mostly 50 to 300), the rest say nothing. The unit is not in the files; the sim reads the force as kilonewtons and the torque as kilonewton metres <c>[H]</c>
/// (the same reading plan 503 gives a servo's limits). A part without the key returns null, and the sim then uses its own default.
/// </summary>
public static class PartJointLimits
{
    /// <summary>The part's <c>breakingForce</c>, or null when it has none (or an unreadable or non-positive one).</summary>
    public static double? ReadForce(PartDefinition definition) => Read(definition, "breakingForce");

    /// <summary>The part's <c>breakingTorque</c>, or null when it has none.</summary>
    public static double? ReadTorque(PartDefinition definition) => Read(definition, "breakingTorque");

    private static double? Read(PartDefinition definition, string key)
    {
        if (definition is null)
            return null;
        var values = definition.SourceNode.GetValues(key);
        if (values.Count == 0)
            return null;
        return double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && !double.IsInfinity(v) ? v : null;
    }
}
