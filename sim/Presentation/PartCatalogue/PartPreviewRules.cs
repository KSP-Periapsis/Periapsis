// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// How the editor's catalogue shows a part (plan 353). Parts stand with their stack axis up, as the assembly building holds them; a part that belongs at the front of a plane, whose
/// face is the point of it, lies along the build axis instead, nose forward, as the spaceplane hangar holds it, so the picture shows the cockpit looking forward and not a cockpit
/// standing on its tail. [H]: the install's config names no such property, so the set is the cockpits, found by name (the stock <c>Mark1Cockpit</c>, <c>mk2Cockpit_Standard</c>,
/// <c>mk2Cockpit_Inline</c>, <c>mk3Cockpit_Shuttle</c>); a mod's part named alike follows.
/// </summary>
public static class PartPreviewRules
{
    /// <summary>True for a part the catalogue picture shows lying nose forward (a cockpit).</summary>
    public static bool LiesNoseForward(PartDefinition part) => part.Name.Contains("cockpit", StringComparison.OrdinalIgnoreCase);
}
