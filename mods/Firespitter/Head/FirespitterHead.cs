// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.Firespitter.Head;

/// <summary>Plan 1532 (ADR-019): Firespitter's head registration: the <c>firespitter</c> harness scenario (plan 1484).</summary>
public sealed class FirespitterHead : IPeriapsisModHead
{
    /// <inheritdoc />
    public string Name => "Firespitter";

    /// <inheritdoc />
    public IReadOnlyList<ModHarnessScenario> Scenarios { get; } = new[]
    {
        new ModHarnessScenario(FirespitterCheck.Scenario, FirespitterCheck.ScenarioSeconds, host => new FirespitterCheck(host)),
    };
}
