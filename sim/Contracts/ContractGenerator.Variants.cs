// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Contracts;

/// <summary>
/// Plan 783: the contract variants the install defines and the generator did not offer (expanding a station or an outpost, a mobile outpost, an asteroid station: <c>Contracts.cfg</c> blocks <c>Station</c> and <c>Base</c>),
/// and field research (our own design, owner wish of 2026-10-29: gather the science of experiments at a place the player has not collected from yet).
/// </summary>
public sealed partial class ContractGenerator
{
    private static bool IsExpansion(Contract c) => c.Parameters.Any(p => p.ExpandKey is not null);

    /// <summary>True when the vessel is an asset the install's contextual offers count: a station in orbit (<paramref name="station"/>) or an outpost on the ground, a vessel of that type the player has.</summary>
    private static bool IsAssetOf(VesselObservation v, bool station) =>
        !v.IsPerson && string.Equals(v.VesselType, station ? "Station" : "Base", StringComparison.OrdinalIgnoreCase)
        && v.Situation == (station ? ContractSituation.Orbiting : ContractSituation.Landed);

    /// <summary>
    /// The install's variant of a new build, drawn at its chance for the prestige (<c>TrivialMobileChance</c>, <c>SignificantMobileChance</c>, <c>ExceptionalMobileChance</c> for an outpost, the same with <c>Asteroid</c> for a
    /// station; <c>AllowMobile</c> and <c>AllowAsteroid</c> switch them off). An asteroid station needs a part that can grab a rock unlocked, a mobile outpost a motorized wheel; nothing is drawn when the player has none.
    /// </summary>
    private static bool VariantOffered(ContractTypeDef def, ContractWorldInfo world, ContractPrestige prestige, bool station, ContractRandom rng)
    {
        if (!def.Flag(station ? "AllowAsteroid" : "AllowMobile", true))
            return false;
        var percent = def.Number(prestige + (station ? "AsteroidChance" : "MobileChance"));
        if (percent <= 0.0)
            return false;
        var possible = station ? world.UnlockedPartHasModule?.Invoke("ModuleGrappleNode") ?? true : world.CapabilityUnlocked(ContractCapabilities.Motorized);
        return possible && rng.NextDouble() * 100.0 < percent;
    }

    // ---- expansion --------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The chance of an expansion offer around a body is the install's <c>ContextualChance</c> (75 %) times the share of <c>ContextualAssets</c> (2) the player has there: a body with one station gives half of it.
    /// The offer asks one of those stations (outposts) for more seats and, at the harder prestiges, a capability it lacks. The vessel is told by its id, and no other vessel counts. Null when the roll fails or there
    /// is nothing to expand (the new build is then offered instead).
    /// </summary>
    private Contract? MakeExpansion(ContractBook book, ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng, double rep, bool station)
    {
        var maxChance = def.Number("ContextualChance");
        if (maxChance <= 0.0)
            return null;
        // [H]: an outpost on the home body is not built, so one there is not expanded either (plan 636's rule for new outposts).
        var assets = world.FleetNow.Where(v => IsAssetOf(v, station) && world.Find(v.Body) is { IsSun: false } b && (station || !b.IsHome)
            // Owner, 2026-10-31: only a station with a docking port (ModuleDockingNode) is asked to be enlarged; outposts are unaffected.
            && (!station || v.Can(ContractCapabilities.DockingPort))).ToList();
        var free = assets.Where(v => !Duplicate(book, def.Name, c => c.Parameters.Any(p => string.Equals(p.ExpandKey, v.Key, StringComparison.Ordinal)))).ToList();
        if (free.Count == 0)
            return null;
        var bodyName = rng.Pick(free.Select(v => v.Body).Distinct().ToList());
        var share = System.Math.Min(1.0, assets.Count(v => v.Body == bodyName) / System.Math.Max(1.0, def.Number("ContextualAssets", 1.0)));
        if (rng.NextDouble() * 100.0 >= maxChance * share)
            return null;
        var vessel = rng.Pick(free.Where(v => v.Body == bodyName).ToList());
        var body = world.Find(bodyName)!;
        var prestige = PickPrestige(allowed, rep, rng);
        var added = _tuning.ExpandCrew.TryGetValue(prestige, out var wantedCrew) ? wantedCrew : 2;
        // A capability the vessel lacks and the player has a part for: none on one star, one on two, two on three ([H], one fewer than a new build asks).
        var missing = ContractCapabilities.All.Where(c => !vessel.Can(c) && world.CapabilityUnlocked(c)).ToList();
        var extraCaps = System.Math.Min(missing.Count, System.Math.Max(0, (_tuning.BuildCapabilities.TryGetValue(prestige, out var wantedCaps) ? wantedCaps : 1) - 1));
        var capabilities = new List<string>();
        while (capabilities.Count < extraCaps)
        {
            var pick = rng.Pick(missing);
            missing.Remove(pick);
            capabilities.Add(pick);
        }
        capabilities.Sort(StringComparer.Ordinal);
        var seats = vessel.CrewCapacity + added;
        var vesselWord = "@" + (station ? ContractTextKeys.StationWord : ContractTextKeys.OutpostWord);
        var contract = new Contract
        {
            Body = body.Name,
            Prestige = prestige,
            TitleKey = station ? ContractTextKeys.ExpandStationTitle : ContractTextKeys.ExpandBaseTitle,
            TitleArgs = station ? new List<string> { vessel.Name } : new List<string> { vessel.Name, body.Name },
            SynopsisKey = station ? ContractTextKeys.ExpandStationSynopsis : ContractTextKeys.ExpandBaseSynopsis,
            SynopsisArgs = new List<string> { body.Name, vessel.Name },
            CompleteKey = station ? ContractTextKeys.ExpandStationComplete : ContractTextKeys.ExpandBaseComplete,
            CompleteArgs = new List<string> { vessel.Name },
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.BuildVessel,
            Body = body.Name,
            VesselType = station ? "Station" : "Base",
            Goal = station ? SituationGoal.Orbit : SituationGoal.Landed,
            Count = seats,
            Capabilities = capabilities,
            ExpandKey = vessel.Key,
            ExpandName = vessel.Name,
            AddedSeats = added,
            TitleKey = ContractTextKeys.EnsureParameter,
            TitleArgs = new List<string> { vesselWord, Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cp_can_seat", Id(seats)) },
        });
        // Plan 789: the install's request rows (a part, a resource, a crew trait) are asked of an expansion too, as "this much more than the vessel holds"; the companion parameters are checked on the named vessel alone
        // (the evaluation takes the anchor's vessel first), and what they ask is priced as in a new build.
        double sciMult = 1.0, repMult = 1.0;
        var request = PickBuildRequest(def, world, prestige, rng, vessel);
        if (request is not null && rng.NextDouble() < _tuning.BuildRequestChance)
        {
            AddRequestParameters(contract, request, world, vesselWord, prestige.ToString(), vessel);
            foreach (var row in contract.Parameters)
            {
                if (row.Kind == ParameterKind.HasResource)
                    row.Asked = System.Math.Max(0.0, (row.Amount ?? 0.0) - System.Math.Round(vessel.ResourceAmount(row.ResourceName ?? "")));
                else if (row.Kind == ParameterKind.HasCrewTrait)
                    row.Asked = System.Math.Max(1, (row.Count ?? 1) - vessel.TraitsAboard.Count(t => string.Equals(t, row.Trait, StringComparison.OrdinalIgnoreCase)));
            }
            sciMult = request.Row.TierNumber(prestige.ToString(), "ScienceMultiplier", 1.0);
            repMult = request.Row.TierNumber(prestige.ToString(), "ReputationMultiplier", 1.0);
        }
        var requiredTonnes = contract.Parameters.Where(p => p.Kind == ParameterKind.HasResource).Sum(p => System.Math.Max(0.0, (p.Amount ?? 0.0) - vessel.ResourceAmount(p.ResourceName ?? "")) * _tuning.ResourceTonnesPerUnit);
        var partRequests = contract.Parameters.Count(p => p.Kind == ParameterKind.HasPart);
        var crewRequests = contract.Parameters.Where(p => p.Kind == ParameterKind.HasCrewTrait).Sum(p => System.Math.Max(1, (p.Count ?? 1) - vessel.TraitsAboard.Count(t => string.Equals(t, p.Trait, StringComparison.OrdinalIgnoreCase))));
        contract.Rewards = Priced(def, prestige, Pricing.ExpansionPay(body, station, added, Pricing.CapabilityUnits(capabilities), requiredTonnes, partRequests, crewRequests), PlaceFactor(body, landing: !station), sciMult, repMult);
        return contract;
    }

    // ---- field research ---------------------------------------------------------------------------------------------------------------

    /// <summary>The science situations the player has been in at <paramref name="body"/> (the progress tree's milestones, <c>[H]</c>): landed and flying where they landed, splashed at home, space low and high where they orbited.</summary>
    public static List<ScienceSituation> ReachableScienceSituations(ContractBook book, ContractBodyInfo body)
    {
        var list = new List<ScienceSituation>();
        var landed = body.IsHome || book.Has("Land:" + body.Name);
        if (landed && body.HasSurface)
            list.Add(ScienceSituation.Landed);
        if (landed && body.IsHome)
            list.Add(ScienceSituation.Splashed);
        if (landed && body.HasAtmosphere)
        {
            list.Add(ScienceSituation.FlyingLow);
            list.Add(ScienceSituation.FlyingHigh);
        }
        var orbited = body.IsHome ? book.Has("Space") : book.Has("Orbit:" + body.Name);
        if (orbited)
            list.Add(ScienceSituation.InSpaceLow);
        if (orbited || book.Has("Flyby:" + body.Name))
            list.Add(ScienceSituation.InSpaceHigh);
        return list;
    }

    /// <summary>The words a research line gives for a situation.</summary>
    public static string ResearchSituationWords(ScienceSituation situation) => situation switch
    {
        ScienceSituation.Landed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_landed"),
        ScienceSituation.Splashed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_splashed"),
        ScienceSituation.FlyingLow => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_flying_low"),
        ScienceSituation.FlyingHigh => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_flying_high"),
        ScienceSituation.InSpaceLow => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_space_low"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_rs_space_high"),
    };

    /// <summary>
    /// Our own type (plan 783, owner wish of 2026-10-29): gather the science of 1, 2 or 3 different experiments (by stars) at one body, situation and biome, for subjects the ledger still pays for, so contracts steer
    /// progression. At most <see cref="ContractTuning.FieldResearchMaxOffers"/> are offered, one per star level. Each experiment is its own line, done when a result of that subject is transmitted or recovered.
    /// </summary>
    private Contract? MakeFieldResearch(ContractBook book, ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng, double rep)
    {
        if (world.ResearchSubjectsAt is null)
            return null;
        var live = book.Contracts.Where(c => c.TypeName == ContractTypes.FieldResearch && c.State is ContractState.Offered or ContractState.Active).ToList();
        var offered = live.Where(c => c.State == ContractState.Offered).ToList();
        if (offered.Count >= _tuning.FieldResearchMaxOffers)
            return null;
        var levels = allowed.Where(p => offered.All(o => o.Prestige != p)).ToList();
        if (levels.Count == 0)
            return null;
        var prestige = PickPrestige(levels, rep, rng);
        var wanted = 1 + (int)prestige;
        var taken = live.SelectMany(c => c.Parameters).Where(p => p.SubjectId is not null).Select(p => p.SubjectId!).ToHashSet(StringComparer.Ordinal);
        var groups = new List<List<ResearchSubjectOption>>();
        foreach (var body in world.Bodies.Where(b => !b.IsSun && b.Radius > 0.0))
        {
            var situations = ReachableScienceSituations(book, body);
            if (situations.Count == 0)
                continue;
            var options = world.ResearchSubjectsFor(body.Name, situations)
                .Where(o => o.Remaining >= _tuning.FieldResearchMinScience && !taken.Contains(o.SubjectId))
                .ToList();
            foreach (var place in options.GroupBy(o => (o.Body, o.Situation, o.BiomeKey)))
            {
                var experiments = place.GroupBy(o => o.ExperimentId).Select(g => g.First()).ToList();
                if (experiments.Count >= wanted)
                    groups.Add(experiments);
            }
        }
        if (groups.Count == 0)
            return null;
        var group = groups[rng.Next(groups.Count)];
        var picked = new List<ResearchSubjectOption>();
        var pool = group.ToList();
        for (var i = 0; i < wanted; i++)
        {
            var pick = rng.Pick(pool);
            pool.Remove(pick);
            picked.Add(pick);
        }
        var first = picked[0];
        var target = world.Find(first.Body)!;
        var contract = new Contract
        {
            Body = target.Name,
            Prestige = prestige,
            TitleKey = ContractTextKeys.ScienceMilestoneTitle,
            TitleArgs = new List<string> { target.Name },
            SynopsisKey = ContractTextKeys.ScienceMilestoneSynopsis,
            SynopsisArgs = new List<string> { target.Name },
            CompleteKey = ContractTextKeys.ScienceMilestoneComplete,
            CompleteArgs = new List<string> { target.Name },
        };
        foreach (var option in picked)
        {
            contract.Parameters.Add(new ContractParameter
            {
                Id = contract.Parameters.Count + 1,
                Kind = ParameterKind.ResearchSubject,
                Body = target.Name,
                ExperimentId = option.ExperimentId,
                ExperimentTitle = option.ExperimentTitle,
                SubjectId = option.SubjectId,
                MeasuresGain = true,
                BiomeName = option.BiomeName,
                SiteName = ResearchSituationWords(option.Situation),
                Amount = System.Math.Round(option.Remaining * _tuning.FieldResearchValueShare, 1),
                TitleKey = ContractTextKeys.ScienceMilestoneParameter,
                TitleArgs = new List<string> { target.Name },
            });
        }
        var inSpace = first.Situation is ScienceSituation.InSpaceLow or ScienceSituation.InSpaceHigh;
        contract.Rewards = Priced(def, prestige, Pricing.FieldResearchPay(target, first.Situation, picked.Count, first.SiteDistanceMetres), PlaceFactor(target, landing: !inSpace), 1.0, 1.0);
        return contract;
    }
}
