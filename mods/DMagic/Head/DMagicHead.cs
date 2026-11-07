// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.DMagic.Head;

/// <summary>Plan 1532 (ADR-019): DMagic Orbital Science's head registration: the <c>dmagic</c> script of the science harness scenario (plan 1476).</summary>
public sealed class DMagicHead : IPeriapsisModHead
{
    /// <inheritdoc />
    public string Name => "DMagic Orbital Science";

    /// <inheritdoc />
    public IReadOnlyList<ModScienceScript> ScienceScripts { get; } = new[]
    {
        new ModScienceScript(DMagicScienceScript.Name, DMagicScienceScript.WriteCraft, DMagicScienceScript.Build),
    };
}
