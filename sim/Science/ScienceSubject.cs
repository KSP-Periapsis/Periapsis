// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Science;

namespace Periapsis.Sim.Science;

/// <summary>Why an experiment can or cannot run here (plan 404).</summary>
public enum ExperimentAvailability
{
    Available,
    WrongSituation,
    NeedsAtmosphere,
    NeedsNoAtmosphere,
}

/// <summary>
/// The key a science result is filed under (plan 404, <c>docs/33</c> section 6): experiment, body, situation and, where the
/// experiment is biome-bound in that situation, the biome. <see cref="Id"/> is <c>experiment@BodyNameSituationBiome</c>, the
/// shape of the install result keys (body, situation token, biome key) behind an <c>@</c>.
/// </summary>
/// <param name="ExperimentId">The experiment id.</param>
/// <param name="BodyName">The body name (a data literal).</param>
/// <param name="Situation">The situation.</param>
/// <param name="BiomeKey">The biome name with spaces removed, or null when the subject carries no biome.</param>
public readonly record struct ScienceSubject(string ExperimentId, string BodyName, ScienceSituation Situation, string? BiomeKey)
{
    /// <summary>The subject id string.</summary>
    public string Id => ExperimentId + "@" + BodyName + Situation.Token() + BiomeKey;

    public override string ToString() => Id;
}

/// <summary>Builds subjects from experiment definitions (plan 404).</summary>
public static class ScienceSubjects
{
    /// <summary>
    /// The subject of <paramref name="experiment"/> at a body, situation and biome. The biome is part of it only when the
    /// experiment's <c>biomeMask</c> has the situation's bit and a biome is known (<paramref name="biomeKey"/> not empty).
    /// </summary>
    public static ScienceSubject Build(ExperimentDefinition experiment, string bodyName, ScienceSituation situation, string? biomeKey)
    {
        Guard.ThrowIfNull(experiment);
        var useBiome = experiment.BiomeBoundIn(situation.ToMask()) && !string.IsNullOrEmpty(biomeKey);
        return new ScienceSubject(experiment.Id, bodyName, situation, useBiome ? biomeKey!.Replace(" ", "") : null);
    }

    /// <summary>Whether <paramref name="experiment"/> can run in <paramref name="situation"/> over a body with or without an atmosphere.</summary>
    public static ExperimentAvailability Availability(ExperimentDefinition experiment, ScienceSituation situation, bool bodyHasAtmosphere)
    {
        Guard.ThrowIfNull(experiment);
        if (!experiment.RunsIn(situation.ToMask()))
            return ExperimentAvailability.WrongSituation;
        if (experiment.RequireAtmosphere && !bodyHasAtmosphere)
            return ExperimentAvailability.NeedsAtmosphere;
        if (experiment.RequireNoAtmosphere && bodyHasAtmosphere)
            return ExperimentAvailability.NeedsNoAtmosphere;
        return ExperimentAvailability.Available;
    }
}
