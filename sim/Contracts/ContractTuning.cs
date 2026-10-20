// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Contracts;

/// <summary>One contract tuning value with its source (plan 421): <c>[C]</c> read from the install, <c>[H]</c> a stand-in the owner's observation will replace.</summary>
public sealed record ContractTuningRow(string Id, double Value, string Source, string Note);

/// <summary>
/// The numbers behind the generator and the engine (plan 421). Everything the install states is read from its <see cref="ContractsCatalogue"/> where it lives; everything it does not state is a
/// default here, in one place, labelled in <see cref="Rows"/> so an owner observation can correct it. Tests set the properties to fixed values.
/// </summary>
public sealed class ContractTuning
{
    public ContractTuning(ContractsCatalogue catalogue)
    {
        Catalogue = catalogue;
        OfferTarget = (int)System.Math.Round(catalogue.Setting("AverageAvailableContracts", 10.0));
        WeightDefault = catalogue.Setting("WeightDefault", 30.0);
        WeightMinimum = catalogue.Setting("WeightMinimum", 10.0);
        WeightMaximum = catalogue.Setting("WeightMaximum", 90.0);
        WeightAcceptDelta = catalogue.Setting("WeightAcceptDelta", 12.0);
        WeightDeclineDelta = catalogue.Setting("WeightDeclineDelta", -8.0);
        WeightWithdrawReadDelta = catalogue.Setting("WeightWithdrawReadDelta", -2.0);
        WeightWithdrawSeenDelta = catalogue.Setting("WeightWithdrawSeenDelta", -1.0);
        SubjectsToRepeat = (int)System.Math.Round(catalogue.Find(ContractTypes.Test)?.Number("SubjectsToRepeat", 6.0) ?? 6.0);
        HomeMilestoneFraction = catalogue.Find(ContractTypes.Progression)?.Number("PassiveBaseRatio", 0.2) ?? 0.2;
        // The only prestige tables in the file are the comet and rover types'; the comet detection's three rows (funds 1, 2, 3; science 1, 1.5, 2; reputation 1, 1.5, 2) stand in for every type.
        if (catalogue.Find("CometDetection") is { } comet)
        {
            PrestigeFunds[ContractPrestige.Significant] = comet.Tiers.TryGetValue("Significant", out var s) && s.TryGetValue("FundsMultiplier", out var sf) ? sf : PrestigeFunds[ContractPrestige.Significant];
            PrestigeFunds[ContractPrestige.Exceptional] = comet.Tiers.TryGetValue("Exceptional", out var e) && e.TryGetValue("FundsMultiplier", out var ef) ? ef : PrestigeFunds[ContractPrestige.Exceptional];
            PrestigeScience[ContractPrestige.Significant] = comet.Tiers.TryGetValue("Significant", out s) && s.TryGetValue("ScienceMultiplier", out var ss) ? ss : PrestigeScience[ContractPrestige.Significant];
            PrestigeScience[ContractPrestige.Exceptional] = comet.Tiers.TryGetValue("Exceptional", out e) && e.TryGetValue("ScienceMultiplier", out var es) ? es : PrestigeScience[ContractPrestige.Exceptional];
            PrestigeReputation[ContractPrestige.Significant] = comet.Tiers.TryGetValue("Significant", out s) && s.TryGetValue("ReputationMultiplier", out var sr) ? sr : PrestigeReputation[ContractPrestige.Significant];
            PrestigeReputation[ContractPrestige.Exceptional] = comet.Tiers.TryGetValue("Exceptional", out e) && e.TryGetValue("ReputationMultiplier", out var er) ? er : PrestigeReputation[ContractPrestige.Exceptional];
        }
    }

    public ContractsCatalogue Catalogue { get; }

    /// <summary>How many offers Mission Control tries to hold (the data's average).</summary>
    public int OfferTarget { get; set; }

    /// <summary>Offers made at least when anything is eligible, however low the target (<c>[H]</c>: a game must never be left with nothing to do).</summary>
    public int MinimumOffers { get; set; } = 2;

    /// <summary>How many offers of one type Mission Control holds at once, so a type with many subjects (part tests) does not crowd the list out (<c>[H]</c>; the install gives per-type caps of 1 or 9999 only).</summary>
    public int MaxOffersPerType { get; set; } = 3;

    /// <summary>The shortest time between two generation runs, days (<c>[H]</c>).</summary>
    public double GenerationIntervalDays { get; set; } = 1.0;

    public double WeightDefault { get; set; }

    public double WeightMinimum { get; set; }

    public double WeightMaximum { get; set; }

    public double WeightAcceptDelta { get; set; }

    public double WeightDeclineDelta { get; set; }

    public double WeightWithdrawReadDelta { get; set; }

    public double WeightWithdrawSeenDelta { get; set; }

    /// <summary>How many other test subjects must be completed before a completed one is offered again (the data's <c>SubjectsToRepeat</c>, read as that).</summary>
    public int SubjectsToRepeat { get; set; }

    /// <summary>Share of a milestone's base reward paid for a milestone at the home body (the data's <c>PassiveBaseRatio</c>, <c>[H]</c> reading of the name).</summary>
    public double HomeMilestoneFraction { get; set; }

    /// <summary>The funds multiplier by prestige (<c>[H]</c> stand-in, see the constructor).</summary>
    public Dictionary<ContractPrestige, double> PrestigeFunds { get; } = new() { [ContractPrestige.Trivial] = 1.0, [ContractPrestige.Significant] = 1.5, [ContractPrestige.Exceptional] = 2.0 };

    public Dictionary<ContractPrestige, double> PrestigeScience { get; } = new() { [ContractPrestige.Trivial] = 1.0, [ContractPrestige.Significant] = 1.5, [ContractPrestige.Exceptional] = 2.0 };

    public Dictionary<ContractPrestige, double> PrestigeReputation { get; } = new() { [ContractPrestige.Trivial] = 1.0, [ContractPrestige.Significant] = 1.5, [ContractPrestige.Exceptional] = 2.0 };

    /// <summary>How strongly an agent's mentality bends a contract's stakes (commercial: funds up, stern: reputation up, easy-going: reputation down), times the mentality's weight in <c>Agents.cfg</c> (<c>[H]</c>: the file's comments give the direction, not the size).</summary>
    public double MentalityStrength { get; set; } = 0.25;

    /// <summary>The share of a contract's failure penalty charged for cancelling it once accepted (<c>[H]</c>: the failure penalty in full).</summary>
    public double CancelPenaltyFraction { get; set; } = 1.0;

    /// <summary>The share of the reputation failure value charged for declining an offer (<c>[H]</c>: none; the difficulty's decline multiplier scales it).</summary>
    public double DeclineReputationFraction { get; set; }

    /// <summary>Probability that a satellite contract asks for an extra part when one is eligible (<c>[H]</c>).</summary>
    public double SatellitePartChance { get; set; } = 0.5;

    /// <summary>The stranded person's orbit above the atmosphere (or the surface, with none), as a share of the body's radius (<c>[H]</c>).</summary>
    public double RescueAltitudeRadiusFraction { get; set; } = 0.15;

    /// <summary>Seconds in a day: the home body's day, as the date display counts it.</summary>
    public double DaySeconds { get; set; } = TrackingStationModel.DaySeconds;

    public IReadOnlyList<ContractTuningRow> Rows() => new[]
    {
        new ContractTuningRow("offerTarget", OfferTarget, "[C]", "AverageAvailableContracts of Contracts.cfg."),
        new ContractTuningRow("minimumOffers", MinimumOffers, "[H]", "Offers made whenever a type is eligible, whatever the target. No data."),
        new ContractTuningRow("maxOffersPerType", MaxOffersPerType, "[H]", "A type holds at most this many offers at once (the install's per-type caps are 1 or 9999). Owner observation: how the list is spread over types."),
        new ContractTuningRow("generationIntervalDays", GenerationIntervalDays, "[H]", "How often offers are topped up. No data; owner observation of how fast the list refills."),
        new ContractTuningRow("weightDefault", WeightDefault, "[C]", "WeightDefault; min, max, accept, decline and withdraw deltas are read from the same file."),
        new ContractTuningRow("subjectsToRepeat", SubjectsToRepeat, "[C]", "SubjectsToRepeat of the Test type, read as: another test must be done this many times before a completed one is offered again."),
        new ContractTuningRow("homeMilestoneFraction", HomeMilestoneFraction, "[H]", "PassiveBaseRatio of the Progression block read as the share paid for a milestone at the home body. The name is the only evidence."),
        new ContractTuningRow("prestigeFundsSignificant", PrestigeFunds[ContractPrestige.Significant], "[H]", "The comet detection type's Significant funds multiplier stands in for every type; owner observation of rewards by prestige."),
        new ContractTuningRow("prestigeFundsExceptional", PrestigeFunds[ContractPrestige.Exceptional], "[H]", "As above."),
        new ContractTuningRow("cancelPenaltyFraction", CancelPenaltyFraction, "[H]", "Cancelling costs the failure penalties in full. Owner observation: the cancel penalty shown."),
        new ContractTuningRow("declineReputationFraction", DeclineReputationFraction, "[H]", "Declining costs no reputation by default; the difficulty page has a decline penalty multiplier, its base size is unknown. Owner observation."),
        new ContractTuningRow("satellitePartChance", SatellitePartChance, "[H]", "How often a satellite contract asks for an extra part."),
        new ContractTuningRow("rescueAltitudeRadiusFraction", RescueAltitudeRadiusFraction, "[H]", "Where the stranded person is put, as a share of the body radius above the atmosphere."),
    };
}
