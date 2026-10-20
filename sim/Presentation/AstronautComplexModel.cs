// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Sim.Crew;

namespace Periapsis.Sim.Presentation;

/// <summary>One person on the roster as the Astronaut Complex lists them (plan 408).</summary>
/// <param name="Name">The person's name.</param>
/// <param name="Role">Pilot, Engineer, Scientist or Tourist.</param>
/// <param name="Level">0 to 5 (5 for everybody when the game has no experience).</param>
/// <param name="Stars">Five places, filled up to the level.</param>
/// <param name="Status">Available, Assigned, Outside, Dead or Missing.</param>
/// <param name="Detail">The level's points and the flights behind them, for the row's tooltip.</param>
/// <param name="FireRefusal">Why the person cannot be dismissed, or null when they can.</param>
public sealed record ComplexCrewRow(string Name, string Role, int Level, string Stars, string Status, string Detail, string? FireRefusal);

/// <summary>One applicant on offer (plan 408).</summary>
/// <param name="Index">The index to pass to <see cref="DemoFreePlaySession.Hire"/>.</param>
/// <param name="Name">The applicant's name.</param>
/// <param name="Role">Their trait.</param>
/// <param name="Traits">Courage and stupidity as percentages.</param>
/// <param name="HireRefusal">Why they cannot be hired now, or null.</param>
public sealed record ComplexApplicantRow(int Index, string Name, string Role, string Traits, string? HireRefusal);

/// <summary>
/// What the Astronaut Complex window shows (plan 408, career step 11): the roster with levels and the applicants with the price of the next hire. Shared by every head; the window only draws it.
/// A game that does not hire (sandbox, science) lists the roster and no applicants.
/// </summary>
/// <param name="Header">The line above the lists.</param>
/// <param name="Hires">True when this game hires and dismisses.</param>
/// <param name="Crew">The roster, in order.</param>
/// <param name="Applicants">Who is on offer now.</param>
/// <param name="Signature">Equal for two states that draw the same.</param>
public sealed record AstronautComplexModel(string Header, bool Hires, IReadOnlyList<ComplexCrewRow> Crew, IReadOnlyList<ComplexApplicantRow> Applicants, string Signature)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The status word of a member.</summary>
    public static string StatusWord(CrewStatus status) => status switch
    {
        CrewStatus.Available => "Available",
        CrewStatus.Assigned => "Assigned",
        CrewStatus.Eva => "Outside",
        CrewStatus.Lost => "Dead",
        _ => "Missing",
    };

    /// <summary>Builds the model from the session.</summary>
    public static AstronautComplexModel Build(DemoFreePlaySession session)
    {
        var rows = new List<ComplexCrewRow>();
        foreach (var m in session.Roster.Members.Where(m => m.IsPlayerCrew))
        {
            var s = session.ExperienceOf(m);
            rows.Add(new ComplexCrewRow(m.Name, m.Role.ToString(), s.Level, s.Stars, StatusWord(m.Status), Detail(session, m, s), session.FireRefusal(m.Name)));
        }
        var applicants = new List<ComplexApplicantRow>();
        var list = session.Applicants();
        for (var i = 0; i < list.Count; i++)
        {
            var a = list[i];
            var traits = "Courage " + Percent(a.Courage) + ", stupidity " + Percent(a.Stupidity);
            applicants.Add(new ComplexApplicantRow(i, a.Name, a.Role.ToString(), traits, session.HireRefusal(i)));
        }
        var hires = session.CrewHiringAllowed;
        var header = "Crew " + rows.Count.ToString(Inv) + (session.EffectiveCrewCapacity is { } capacity ? " of " + capacity.ToString(Inv) : "")
            + (hires ? "  |  next hire " + session.Hiring.NextCost.ToString("#,##0", Inv) + " funds" + (session.CrewFunds is { } funds ? "  |  funds " + funds.Balance.ToString("#,##0", Inv) : "") : "  |  no hiring in this game")
            + (session.CrewExperienceEnabled ? "" : "  |  everyone is top level");
        var signature = string.Join(";", rows.Select(r => r.Name + r.Level + r.Status)) + "|" + string.Join(";", applicants.Select(a => a.Name + a.HireRefusal)) + "|" + header;
        return new AstronautComplexModel(header, hires, rows, applicants, signature);
    }

    private static string Percent(double? fraction) =>
        fraction is { } f ? System.Math.Round(f * 100.0, System.MidpointRounding.AwayFromZero).ToString("0", Inv) + " %" : "?";

    private static string Detail(DemoFreePlaySession session, CrewMember member, CrewExperienceSummary s)
    {
        var text = "Level " + s.Level.ToString(Inv) + ", " + s.Points.ToString("0.##", Inv) + " points"
            + (s.NextLevelPoints is { } next ? " (next level at " + next.ToString("0.##", Inv) + ")" : "");
        if (!session.CrewExperienceEnabled)
            return text + "\nThis game gives everyone the top level.";
        var career = CrewFlightLog.Career(member);
        if (career.Count == 0)
            return text + "\nNo flights recovered yet.";
        var lines = career.Where(e => e.Event != FlightEvents.ExitVessel && e.Event != FlightEvents.BoardVessel)
            .GroupBy(e => e.Flight)
            .Select(g => "Flight " + g.Key.ToString(Inv) + ": " + string.Join(", ", g.Select(e => e.ValueText)))
            .TakeLast(8);
        return text + "\n" + string.Join("\n", lines);
    }
}
