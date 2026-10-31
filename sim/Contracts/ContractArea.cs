// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Contracts;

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
public sealed record ContractArea(string Body, string Biome, ContractAreaSituation Situation)
{
    /// <summary>The area of the first unfinished line of the contract that names a biome, or null when the contract has no place.</summary>
    public static ContractArea? Of(Contract contract)
    {
        foreach (var p in contract.Parameters)
        {
            if (p.Kind != ParameterKind.ResearchSubject || p.State != ParameterState.Incomplete || string.IsNullOrEmpty(p.BiomeName))
                continue;
            var body = string.IsNullOrEmpty(p.Body) ? contract.Body : p.Body;
            if (string.IsNullOrEmpty(body))
                continue;
            return new ContractArea(body!, p.BiomeName!, SituationOf(p.SiteName));
        }
        return null;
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

    /// <summary>"Splashed down in Deserts" for the overlay's row.</summary>
    public string Describe() => (Situation switch
    {
        ContractAreaSituation.Splashed => "Splashed down in ",
        ContractAreaSituation.Landed => "Landed in ",
        _ => "",
    }) + Biome;
}
