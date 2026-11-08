// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plans 408 and 415: connects the session's hiring and funds to the game's <c>career.json</c>: the hired count and applicant round are read at the start and written at every hire, and in a
/// career game the session gets its <see cref="FundsAccount"/> over <see cref="CareerState.Funds"/> (a hire, a launch, a recovery and an entry purchase all go through it, and each change saves).
/// </summary>
public static class CrewCareerLink
{
    /// <summary>A stable seed from the game's folder name, so a reload shows the same applicants.</summary>
    public static int SeedOf(string? slug)
    {
        var hash = 17;
        foreach (var c in slug ?? "")
            hash = unchecked(hash * 31 + c);
        return hash;
    }

    /// <summary>Binds the session to the open career state (call after <see cref="CareerFiles.Open"/>); a game with no state keeps the session's defaults.</summary>
    public static void Bind(DemoFreePlaySession session, string? slug)
    {
        session.ApplicantSeed = SeedOf(slug);
        if (CareerFiles.State is not { } state)
            return;
        session.Hiring.Hired = state.CrewHired;
        session.Hiring.Round = state.ApplicantRound;
        session.Hiring.Changed += () =>
        {
            state.CrewHired = session.Hiring.Hired;
            state.ApplicantRound = session.Hiring.Round;
            CareerFiles.Save();
        };
        if (session.GameMode == Periapsis.Sim.Save.GameModeRules.Career)
            session.Funds = new FundsAccount(state, () => session.Difficulty, CareerFiles.Save);
        // Plan 421: reputation and contracts, for a mode that has them (career), after the funds they pay into.
        session.BindContracts(state, SeedOf(slug), CareerFiles.Save);
        // Plan 1586: why a configured contract was not offered (or shows an unfilled value) goes to the log, once each.
        if (session.Contracts is { } contracts)
            contracts.ConfigLog = message => Godot.GD.Print("[Periapsis.Godot] contracts: " + message);
        // Plan 424: strategies, after the reward pipeline they join.
        session.BindStrategies(state, CareerFiles.Save);
    }
}
