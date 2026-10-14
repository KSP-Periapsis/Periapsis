// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Reads the <c>CrewCapacity</c> key from a <see cref="PartDefinition"/> (plan 071a §3).
/// The value is the number of seats in the part — a community reading of the reference,
/// labelled [P]. See docs/observations/QUEUE.md for the observation that will confirm or
/// refute it.
/// </summary>
public static class PartCrewCapacity
{
    /// <summary>
    /// Return the crew capacity (number of seats) for the given part definition.
    /// Missing, unparseable, or negative → 0.
    /// </summary>
    public static int Read(PartDefinition? definition)
    {
        if (definition is null)
            return 0;

        var values = definition.SourceNode.GetValues("CrewCapacity");
        if (values.Count == 0)
            return 0;

        if (int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            && v > 0)
            return v;

        return 0;
    }
}
