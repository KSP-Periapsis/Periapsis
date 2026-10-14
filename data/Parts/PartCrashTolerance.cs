// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Reads the <c>crashTolerance</c> key from a <see cref="PartDefinition"/> (plan 062 §A).
/// The value is the impact speed in m/s a part survives — a community reading of the
/// reference, labelled [P]. See docs/observations/QUEUE.md for the observation that will
/// confirm or refute it.
/// </summary>
public static class PartCrashTolerance
{
    /// <summary>
    /// Fallback crash tolerance in m/s, applied when a part has no <c>crashTolerance</c> key
    /// or the value is unparseable. Labelled [H] — a design constant close to the corpus median.
    /// </summary>
    public const double FallbackMetresPerSecond = 9.0;

    /// <summary>
    /// Return the crash tolerance in m/s for the given part definition.
    /// Missing or unparseable → <see cref="FallbackMetresPerSecond"/>.
    /// </summary>
    public static double Read(PartDefinition definition)
    {
        if (definition is null)
            return FallbackMetresPerSecond;

        var values = definition.SourceNode.GetValues("crashTolerance");
        if (values.Count == 0)
            return FallbackMetresPerSecond;

        if (double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && v > 0)
            return v;

        return FallbackMetresPerSecond;
    }
}
