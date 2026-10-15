// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// The project's role names for the stock bodies (<c>docs/06-terminology.md</c> section 3), by body id: what the part window says
/// when a panel is eclipsed, what the transfer tool lists. Shared by both presentation heads.
/// </summary>
public static class BodyRoleNames
{
    /// <summary>The role name of a body, or <c>"body N"</c> for an id outside the stock set.</summary>
    public static string Of(int bodyId)
    {
        switch (bodyId)
        {
            case 1: return "the star";
            case 2: return "the inner scorched world";
            case 3: return "the veiled world";
            case 4: return "the veiled world's captured moon";
            case 5: return "the home body";
            case 6: return "the home body's major moon";
            case 7: return "the home body's minor moon";
            case 8: return "the rust world";
            case 9: return "the rust world's moon";
            case 10: return "the lone belt world";
            case 11: return "the ocean moon";
            case 12: return "the ice moon";
            case 13: return "the great moon";
            case 14: return "the tumbling moon";
            case 15: return "the polar moon";
            default: return "body " + bodyId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
