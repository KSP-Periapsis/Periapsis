// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Contracts;

/// <summary>A survey waypoint's trigger disc: latitude and longitude in degrees, radius along the surface in metres.</summary>
public readonly record struct ContractAreaDisc(double LatitudeDegrees, double LongitudeDegrees, double RangeMetres);

/// <summary>Which cells of a biome a contract's place covers: all of them, the ones above sea level (landed) or the ones below it (splashed).</summary>
public enum ContractAreaSituation
{
    Any,

    Landed,

    Splashed,
}

/// <summary>
/// The place a contract asks for on a body: a biome and a situation (plan 793, owner 2026-10-31). Only a field-research line carries one today; the tracking station and the map draw it as an overlay,
/// and "View in tracking station" is offered for any contract that has it.
/// </summary>
public sealed record ContractArea(string Body, string Biome, ContractAreaSituation Situation, IReadOnlyList<ContractAreaDisc>? Discs = null)
{
    /// <summary>
    /// The area of the first unfinished line of the contract that names a biome (any kind of line: a research subject, a situation or part test with a biome), else the discs of its unfinished survey waypoints
    /// on one body, or null when the contract has no place.
    /// </summary>
    public static ContractArea? Of(Contract contract)
    {
        foreach (var p in contract.Parameters)
        {
            if (p.State != ParameterState.Incomplete || string.IsNullOrEmpty(p.BiomeName))
                continue;
            var body = string.IsNullOrEmpty(p.Body) ? contract.Body : p.Body;
            if (string.IsNullOrEmpty(body))
                continue;
            return new ContractArea(body!, p.BiomeName!, SituationOf(p));
        }
        string? surveyBody = null;
        var discs = new List<ContractAreaDisc>();
        foreach (var p in contract.Parameters)
        {
            if (p.Kind is not (ParameterKind.SurveyPoint or ParameterKind.Configured) || p.State != ParameterState.Incomplete || p.Latitude is null || p.Longitude is null)
                continue;
            var body = string.IsNullOrEmpty(p.Body) ? contract.Body : p.Body;
            if (string.IsNullOrEmpty(body) || (surveyBody is not null && !string.Equals(surveyBody, body, StringComparison.Ordinal)))
                continue;
            surveyBody = body;
            discs.Add(new ContractAreaDisc(p.Latitude.Value, p.Longitude.Value, p.RangeMetres ?? 0.0));
        }
        return surveyBody is null ? null : new ContractArea(surveyBody, "", ContractAreaSituation.Any, discs);
    }

    /// <summary>The situation a parameter names: a landing or splashdown goal or test situation, else its words.</summary>
    public static ContractAreaSituation SituationOf(ContractParameter p)
    {
        if (p.Goal == SituationGoal.Splashed || p.TestSituation == ContractSituation.Splashed)
            return ContractAreaSituation.Splashed;
        if (p.Goal == SituationGoal.Landed || p.TestSituation == ContractSituation.Landed)
            return ContractAreaSituation.Landed;
        return SituationOf(p.SiteName);
    }

    /// <summary>Equal when the places are: discs compare by value, in order.</summary>
    public bool Equals(ContractArea? other) =>
        other is not null && Body == other.Body && Biome == other.Biome && Situation == other.Situation
        && ((Discs is null && other.Discs is null) || (Discs is not null && other.Discs is not null && Discs.SequenceEqual(other.Discs)));

    public override int GetHashCode()
    {
        var hash = HashCode.Combine(Body, Biome, Situation);
        if (Discs is not null)
        {
            foreach (var d in Discs)
                hash = HashCode.Combine(hash, d);
        }
        return hash;
    }

    /// <summary>The situation a research line's words name (<see cref="ContractGenerator.ResearchSituationWords"/>); the whole biome for any other.</summary>
    public static ContractAreaSituation SituationOf(string? words)
    {
        if (string.Equals(words, ContractGenerator.ResearchSituationWords(ScienceSituation.Splashed), StringComparison.Ordinal))
            return ContractAreaSituation.Splashed;
        if (string.Equals(words, ContractGenerator.ResearchSituationWords(ScienceSituation.Landed), StringComparison.Ordinal))
            return ContractAreaSituation.Landed;
        return ContractAreaSituation.Any;
    }

    /// <summary>"Splashed down in Deserts" for the overlay's row; "Survey sites (3)" for waypoint discs.</summary>
    public string Describe() => Discs is not null ? Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ca_sites", Discs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)) : Situation switch
    {
        ContractAreaSituation.Splashed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ca_splashed", Biome),
        ContractAreaSituation.Landed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ca_landed", Biome),
        _ => Biome,
    };
}
