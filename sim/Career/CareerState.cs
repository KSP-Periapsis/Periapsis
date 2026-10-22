// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Newtonsoft.Json;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Career;

/// <summary>
/// What a science or career game has earned and unlocked (plan 402, career step 01: the skeleton). The one object the later career steps add their fields to (funds in step 02,
/// facility levels in 03, the experiment archive and science in 04-06, unlocked tech nodes in 07, reputation in 08, contracts in 09, hired crew in 11, strategies in 12); it is saved
/// beside <c>game.json</c> as <c>career.json</c> (<see cref="CareerStore"/>), not in each save point. Sandbox has none: a missing file reads as <see cref="CareerState.Empty"/>.
/// </summary>
public sealed class CareerState : Periapsis.Sim.Science.IScienceBalance
{
    /// <summary>The version of the file layout; a later step that changes the layout bumps it and reads the older one.</summary>
    public const int CurrentVersion = 1;

    [JsonProperty("version")]
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Funds in hand (career only; the game's starting funds at creation). Step 02 spends and earns it.</summary>
    [JsonProperty("funds")]
    public double Funds { get; set; }

    /// <summary>Plan 415: the balance right after the current flight's launch charge, put back by a revert to launch; null outside a flight.</summary>
    [JsonProperty("launchFundsAfter", NullValueHandling = NullValueHandling.Ignore)]
    public double? LaunchFundsAfter { get; set; }

    /// <summary>Plan 415: what the current flight's launch charged, given back by a revert to the building.</summary>
    [JsonProperty("launchCharge")]
    public double LaunchCharge { get; set; }

    /// <summary>Science points in hand (science and career; the starting science at creation). Steps 05-07 earn and spend it.</summary>
    [JsonProperty("science")]
    public double Science { get; set; }

    /// <summary>The science balance as the ledger sees it (<see cref="Science"/>): the ledger banks into the career state (plan 402 wires plan 406's seam).</summary>
    [JsonIgnore]
    public double Points
    {
        get => Science;
        set => Science = value;
    }

    /// <summary>The science ledger's text (plan 406's <c>science.cfg</c> node), folded into this file; null until the first science event. A game with only the old <c>science.cfg</c> is read from that file.</summary>
    [JsonProperty("scienceArchive", NullValueHandling = NullValueHandling.Ignore)]
    public string? ScienceArchiveText { get; set; }

    /// <summary>The tech state's text (plan 407's <c>tech.cfg</c> node), folded into this file; null until the first change. A game with only the old <c>tech.cfg</c> is read from that file.</summary>
    [JsonProperty("techState", NullValueHandling = NullValueHandling.Ignore)]
    public string? TechStateText { get; set; }

    /// <summary>Reputation (career only; the starting reputation at creation). Step 08 moves it.</summary>
    [JsonProperty("reputation")]
    public double Reputation { get; set; }

    /// <summary>Plan 421: the last reputation changes with their reasons (display only; <see cref="ReputationTuning.LogLength"/> entries, oldest first).</summary>
    [JsonProperty("reputationLog")]
    public List<ReputationLogEntry> ReputationLog { get; set; } = new();

    /// <summary>Plan 421: the reputation at the current flight's launch, put back by a revert; null outside a flight.</summary>
    [JsonProperty("launchReputation", NullValueHandling = NullValueHandling.Ignore)]
    public double? LaunchReputation { get; set; }

    /// <summary>Plan 519: the reputation log as it stood at the current flight's launch; a revert puts it back instead of adding a line.</summary>
    [JsonProperty("launchReputationLog", NullValueHandling = NullValueHandling.Ignore)]
    public List<ReputationLogEntry>? LaunchReputationLog { get; set; }

    /// <summary>Plan 519: the id of the newest message at the current flight's launch; a revert deletes what was posted after it.</summary>
    [JsonProperty("launchMessageId", NullValueHandling = NullValueHandling.Ignore)]
    public long? LaunchMessageId { get; set; }

    /// <summary>Plan 421: the contracts, the milestones reached and the generator's state (<c>Periapsis.Sim.Contracts.ContractBook</c>); null until the first contract is offered.</summary>
    [JsonProperty("contracts", NullValueHandling = NullValueHandling.Ignore)]
    public Periapsis.Sim.Contracts.ContractBook? Contracts { get; set; }

    /// <summary>Plan 421: the contract book (as JSON) at the current flight's launch, put back by a revert; null outside a flight.</summary>
    [JsonProperty("launchContracts", NullValueHandling = NullValueHandling.Ignore)]
    public string? LaunchContracts { get; set; }

    /// <summary>Tech nodes researched, by id (step 07).</summary>
    [JsonProperty("unlockedTechNodes")]
    public List<string> UnlockedTechNodes { get; set; } = new();

    /// <summary>People hired at the Astronaut Complex so far (plan 408); the next hire costs more for each.</summary>
    [JsonProperty("crewHired")]
    public int CrewHired { get; set; }

    /// <summary>How many times the applicant list was renewed (plan 408); with the game's seed it fixes who is on offer.</summary>
    [JsonProperty("applicantRound")]
    public int ApplicantRound { get; set; }

    /// <summary>
    /// Plan 417: each building's level (1 to 3) by its roster node name (<see cref="FacilityBuildings"/>). Null in a game written before the field existed: <see cref="FacilityLevels"/> then reads
    /// the game's stored tier for every building. A new career game is written with every building at level 1. Facility levels do not revert with a flight.
    /// </summary>
    [JsonProperty("facilityLevels", NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<string, int>? FacilityLevels { get; set; }

    /// <summary>Plan 424: the strategies in force, in the order they were activated (<see cref="StrategyEngine"/>). A strategy that is not in force has no entry. Strategies do not revert with a flight.</summary>
    [JsonProperty("strategies")]
    public List<StrategyEntry> Strategies { get; set; } = new();

    /// <summary>The state of a game with nothing earned: all zero, no collection filled.</summary>
    public static CareerState Empty() => new();

    /// <summary>
    /// The state a new game of <paramref name="mode"/> starts with: the difficulty's starting values for the systems the mode has (funds in career, science in science and career,
    /// reputation in career), zero for the others.
    /// </summary>
    public static CareerState ForNewGame(string? mode, GameDifficulty difficulty)
    {
        var flags = GameModeRules.Flags(mode);
        var state = new CareerState
        {
            Funds = flags.Funds ? difficulty.StartingFunds : 0,
            Science = flags.Science ? difficulty.StartingScience : 0,
            Reputation = flags.Reputation ? difficulty.StartingReputation : 0,
        };
        // Plan 417: a career game starts with every building at level 1 (the original's start); the other modes keep no levels.
        if (flags.FacilityLevels)
        {
            state.FacilityLevels = new Dictionary<string, int>();
            foreach (var building in FacilityBuildings.All)
                state.FacilityLevels[building] = FacilityBuildings.MinLevel;
        }
        return state;
    }
}
