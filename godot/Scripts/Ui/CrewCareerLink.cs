// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 408: connects the session's hiring to the game's <c>career.json</c>: the hired count and applicant round are read at the start and written at every hire, and a hire is paid from
/// <see cref="Periapsis.Sim.Career.CareerState.Funds"/> (career step 02 owns spending and earning; this only takes the price).
/// </summary>
public static class CrewCareerLink
{
    private sealed class Purse : ICrewFunds
    {
        public double Balance => CareerFiles.State?.Funds ?? 0.0;

        public bool TrySpend(double amount)
        {
            if (CareerFiles.State is not { } state || state.Funds + 1e-9 < amount)
                return false;
            state.Funds -= amount;
            CareerFiles.Save();
            return true;
        }
    }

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
            session.CrewFunds = new Purse();
    }
}
