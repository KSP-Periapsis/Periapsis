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

    /// <summary>
    /// Plan 475: the mass a crewable part's config mass is reduced by, tonnes: its seats times <c>Physics.cfg</c> <c>perSeatReduction</c>, for every seat (command pod or cabin) [P].
    /// <c>perCommandSeatReduction</c> (0.094, "the kerbal, parachute and jetpack") is not used on a part: with it a full Kerbal X pod would weigh 147 kg under its config mass, and the
    /// owner's Munsplorer reading (6,820 m/s with its one command seat filled) needs a net 0. It is read for the EVA person [H], whose 90 kg it is near. 0 for a part with no seats.
    /// </summary>
    public static double SeatReductionTonnes(PartDefinition? definition, double perSeatTonnes) =>
        Read(definition) * perSeatTonnes;
}
