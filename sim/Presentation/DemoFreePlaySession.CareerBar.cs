// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 427: what the career top bar shows, read from the session's own accounts (funds, the science ledger, reputation, the strategy engine).</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The top bar's content now (see <see cref="CareerSummary"/>): nothing in sandbox, science alone in a science game, all three in a career game.</summary>
    public CareerSummary BuildCareerSummary() =>
        CareerSummary.Build(_gameMode, _funds?.Balance ?? 0.0, ScienceBalance, Reputation?.Value ?? 0.0, Reputation?.Log ?? System.Array.Empty<ReputationLogEntry>(), Strategies);
}
