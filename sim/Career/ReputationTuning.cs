// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;

namespace Periapsis.Sim.Career;

/// <summary>One reputation tuning value with where it comes from (plan 421): <c>[C]</c> read from the install, <c>[P]</c> probable from data, <c>[H]</c> a stand-in awaiting an owner observation.</summary>
public sealed record ReputationTuningRow(string Id, double Value, string Source, string Note);

/// <summary>
/// The reputation range and penalties (plan 421, career step 08). The install holds no reputation range or curve (<c>docs/36</c> section 6): the strategies file names the floor once (a strategy that
/// needs exactly -1000), and the difficulty page allows a starting value up to 1000. Everything else here is a labelled stand-in so the values can be corrected without touching the rules.
/// </summary>
public static class ReputationTuning
{
    /// <summary>The lowest reputation: the strategies file has one strategy that requires exactly this value, so it is the floor (<c>[P]</c>).</summary>
    public const double Minimum = -1000.0;

    /// <summary>The highest reputation: symmetric with the floor and the top of the difficulty page's starting-value range (<c>[H]</c>; the strategies file's highest requirement is 950).</summary>
    public const double Maximum = 1000.0;

    /// <summary>How many log entries are kept.</summary>
    public const int LogLength = 20;

    /// <summary>The penalty for a person lost with their vessel when the catalogue cannot be read (<c>[H]</c>).</summary>
    public const double FallbackCrewLoss = 15.0;

    /// <summary>
    /// The reputation lost when a person dies: the recovery contract's reputation failure value in the install's <c>Contracts.cfg</c> (<c>[H]</c>: losing a person is what failing a rescue means;
    /// the file gives no crew death penalty).
    /// </summary>
    public static double CrewLossPenalty(ContractsCatalogue? catalogue) =>
        catalogue?.Find("Recovery") is { } recovery && recovery.HasBlock("Reputation", "BaseFailure") ? recovery.Block("Reputation", "BaseFailure") : FallbackCrewLoss;

    public static IReadOnlyList<ReputationTuningRow> Rows(ContractsCatalogue? catalogue) => new[]
    {
        new ReputationTuningRow("minimum", Minimum, "[P]", "The floor: the strategies file has a strategy requiring exactly -1000. Owner observation: the displayed range."),
        new ReputationTuningRow("maximum", Maximum, "[H]", "Symmetric with the floor and the difficulty page's range. Owner observation: the displayed range."),
        new ReputationTuningRow("crewLossPenalty", CrewLossPenalty(catalogue), "[H]", "The recovery contract's reputation failure value from Contracts.cfg, taken as the cost of losing a person. Owner observation: the loss shown after a crew death."),
        new ReputationTuningRow("missingCrewPenalty", 0.0, "[H]", "A person who goes missing and returns costs nothing (0). Owner observation."),
    };
}
