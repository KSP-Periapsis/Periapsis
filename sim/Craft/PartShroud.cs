// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The shroud switch of a part (plan 930): a part whose <c>ModuleJettison</c> names shroud objects (engines, the engine plates) has "Shroud" on its part menu; the player's choice is the
/// module's persistent <c>shroudHideOverride</c> (True hides the shroud; the default shows it while something is mounted under the part). <c>[P]</c>: the field's name is the module's own
/// persistent field as a saved craft shows it; the install's part configs do not state the default.
/// </summary>
public static class PartShroud
{
    /// <summary>The module's name in a part config and in a craft.</summary>
    public const string ModuleName = "ModuleJettison";

    /// <summary>The persistent field that hides the shroud.</summary>
    public const string HideKey = "shroudHideOverride";

    /// <summary>True when the part has at least one shroud object (a jettison name) the player may hide.</summary>
    public static bool Has(PartDefinition? definition)
    {
        if (definition is null || !EnginePartData.TryParseJettison(definition, out var jettisons))
            return false;
        foreach (var jettison in jettisons)
            if (jettison.JettisonNames.Length > 0)
                return true;
        return false;
    }
}
