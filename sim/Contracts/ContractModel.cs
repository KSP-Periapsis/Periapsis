// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Periapsis.Sim.Contracts;

/// <summary>Where a contract is in its life (plan 421).</summary>
public enum ContractState
{
    /// <summary>In Mission Control's list, not yet accepted.</summary>
    Offered,

    /// <summary>Accepted; its parameters are being checked.</summary>
    Active,

    /// <summary>Every parameter was met.</summary>
    Completed,

    /// <summary>A parameter failed (a person was lost, a vessel was destroyed).</summary>
    Failed,

    /// <summary>The player gave an accepted contract up.</summary>
    Cancelled,

    /// <summary>The player turned an offer down.</summary>
    Declined,

    /// <summary>An offer that was not accepted in time and went away.</summary>
    Withdrawn,

    /// <summary>An accepted contract whose deadline passed.</summary>
    DeadlineExpired,
}

/// <summary>How hard a contract is (the install's three words: <c>Trivial</c>, <c>Significant</c>, <c>Exceptional</c>).</summary>
public enum ContractPrestige
{
    Trivial,

    Significant,

    Exceptional,
}

/// <summary>What a parameter asks (plan 421).</summary>
public enum ParameterKind
{
    /// <summary>Be in a situation at a body: land, splash down, orbit, fly by, leave the atmosphere.</summary>
    ReachSituation,

    /// <summary>Plant a flag at a body.</summary>
    PlantFlag,

    /// <summary>Transmit or recover science from a body (in space around it, or from its surface).</summary>
    ReturnScience,

    /// <summary>Have a part aboard and activate it in a stated body and situation, within stated limits.</summary>
    TestPart,

    /// <summary>Put a vessel in an orbit within a deviation.</summary>
    ReachOrbit,

    /// <summary>Have a part aboard the vessel (a satellite's extra requirement).</summary>
    HasPart,

    /// <summary>Bring a stranded person home alive.</summary>
    RescuePerson,
}

public enum ParameterState
{
    Incomplete,

    Complete,

    Failed,
}

/// <summary>The situations a vessel can be in, in the order of the install's situation bits (<c>docs/36</c> section 4.2).</summary>
public enum ContractSituation
{
    Landed,

    Splashed,

    PreLaunch,

    Flying,

    SubOrbital,

    Orbiting,

    Escaping,
}

/// <summary>What a <see cref="ParameterKind.ReachSituation"/> parameter wants.</summary>
public enum SituationGoal
{
    /// <summary>Be within the body's sphere of influence, not on it or in its air (a fly-by).</summary>
    Flyby,

    /// <summary>Be landed on the body.</summary>
    Landed,

    /// <summary>Be splashed down in the body's sea.</summary>
    Splashed,

    /// <summary>Be in a bound orbit around the body.</summary>
    Orbit,

    /// <summary>Be above the atmosphere (sub-orbital or higher) at the body.</summary>
    Space,

    /// <summary>Be in flight in the body's air.</summary>
    Flying,
}

/// <summary>Where science has to come from for a <see cref="ParameterKind.ReturnScience"/> parameter.</summary>
public enum ScienceScope
{
    Space,

    Surface,
}

/// <summary>One limit of a part test, resolved when the contract was made (the constraints of the part's test module that apply to this prestige, body and situation).</summary>
public sealed class ParamConstraint
{
    [JsonProperty("type")]
    public string Type { get; set; } = "";

    /// <summary><c>LT</c> or <c>GT</c> for a numeric bound; null otherwise.</summary>
    [JsonProperty("test", NullValueHandling = NullValueHandling.Ignore)]
    public string? Test { get; set; }

    [JsonProperty("number", NullValueHandling = NullValueHandling.Ignore)]
    public double? Number { get; set; }

    [JsonProperty("text", NullValueHandling = NullValueHandling.Ignore)]
    public string? Text { get; set; }
}

/// <summary>One thing a contract asks for, with its state (plan 421). The target fields used depend on <see cref="Kind"/>.</summary>
public sealed class ContractParameter
{
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("kind")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ParameterKind Kind { get; set; }

    [JsonProperty("state")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ParameterState State { get; set; }

    /// <summary>The dictionary key of the parameter's line and its arguments (<c>&lt;&lt;1&gt;&gt;</c>, <c>&lt;&lt;2&gt;&gt;</c>, ...).</summary>
    [JsonProperty("titleKey")]
    public string TitleKey { get; set; } = "";

    [JsonProperty("titleArgs")]
    public List<string> TitleArgs { get; set; } = new();

    [JsonProperty("body", NullValueHandling = NullValueHandling.Ignore)]
    public string? Body { get; set; }

    [JsonProperty("goal", NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(StringEnumConverter))]
    public SituationGoal? Goal { get; set; }

    [JsonProperty("scope", NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(StringEnumConverter))]
    public ScienceScope? Scope { get; set; }

    /// <summary>The part to test or to have aboard.</summary>
    [JsonProperty("part", NullValueHandling = NullValueHandling.Ignore)]
    public string? PartName { get; set; }

    [JsonProperty("testSituation", NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(StringEnumConverter))]
    public ContractSituation? TestSituation { get; set; }

    [JsonProperty("constraints")]
    public List<ParamConstraint> Constraints { get; set; } = new();

    /// <summary>The part must be used by staging (a stage fired it).</summary>
    [JsonProperty("useStaging")]
    public bool UseStaging { get; set; }

    [JsonProperty("periapsis", NullValueHandling = NullValueHandling.Ignore)]
    public double? PeriapsisAltitude { get; set; }

    [JsonProperty("apoapsis", NullValueHandling = NullValueHandling.Ignore)]
    public double? ApoapsisAltitude { get; set; }

    [JsonProperty("inclination", NullValueHandling = NullValueHandling.Ignore)]
    public double? InclinationDegrees { get; set; }

    [JsonProperty("altitudeTolerance", NullValueHandling = NullValueHandling.Ignore)]
    public double? AltitudeTolerance { get; set; }

    [JsonProperty("angleTolerance", NullValueHandling = NullValueHandling.Ignore)]
    public double? AngleTolerance { get; set; }

    [JsonProperty("person", NullValueHandling = NullValueHandling.Ignore)]
    public string? PersonName { get; set; }

    /// <summary>Vessels (and, for a test, activated parts as <c>vessel|part id</c>) that existed when the contract was accepted and so do not count; an entry is dropped when it is no longer seen.</summary>
    [JsonProperty("excluded")]
    public List<string> Excluded { get; set; } = new();

    /// <summary>A short live note for the tracker ("activated: no", "periapsis 71 km"); display only.</summary>
    [JsonProperty("detail", NullValueHandling = NullValueHandling.Ignore)]
    public string? Detail { get; set; }

    /// <summary>The vessel that met the parameter, when it was one (display only).</summary>
    [JsonProperty("metBy", NullValueHandling = NullValueHandling.Ignore)]
    public string? MetBy { get; set; }
}

/// <summary>
/// What a contract pays or costs, before the difficulty's multipliers (<see cref="Periapsis.Sim.Career.CareerRewards"/> applies them): the advance on accepting, the completion reward in the three
/// currencies, the failure penalties and the decline penalty (all as positive magnitudes).
/// </summary>
public sealed class ContractRewards
{
    [JsonProperty("advanceFunds")]
    public double AdvanceFunds { get; set; }

    [JsonProperty("rewardFunds")]
    public double RewardFunds { get; set; }

    [JsonProperty("rewardScience")]
    public double RewardScience { get; set; }

    [JsonProperty("rewardReputation")]
    public double RewardReputation { get; set; }

    [JsonProperty("failureFunds")]
    public double FailureFunds { get; set; }

    [JsonProperty("failureReputation")]
    public double FailureReputation { get; set; }

    [JsonProperty("declineReputation")]
    public double DeclineReputation { get; set; }
}

/// <summary>One contract (plan 421): an offer, an accepted contract or a finished one, with its texts as dictionary keys and arguments so a screen renders them in the player's language.</summary>
public sealed class Contract
{
    [JsonProperty("id")]
    public int Id { get; set; }

    /// <summary>The install's contract type (<c>Flag</c>, <c>Test</c>, <c>Satellite</c>, <c>Science</c>, <c>Recovery</c>) or <c>Progression</c> for a milestone.</summary>
    [JsonProperty("type")]
    public string TypeName { get; set; } = "";

    [JsonProperty("state")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ContractState State { get; set; }

    [JsonProperty("prestige")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ContractPrestige Prestige { get; set; }

    /// <summary>The issuing agency's name (a key of <c>Agents.cfg</c>).</summary>
    [JsonProperty("agent")]
    public string Agent { get; set; } = "";

    [JsonProperty("body", NullValueHandling = NullValueHandling.Ignore)]
    public string? Body { get; set; }

    [JsonProperty("titleKey")]
    public string TitleKey { get; set; } = "";

    [JsonProperty("titleArgs")]
    public List<string> TitleArgs { get; set; } = new();

    [JsonProperty("synopsisKey")]
    public string SynopsisKey { get; set; } = "";

    [JsonProperty("synopsisArgs")]
    public List<string> SynopsisArgs { get; set; } = new();

    [JsonProperty("completeKey")]
    public string CompleteKey { get; set; } = "";

    [JsonProperty("completeArgs")]
    public List<string> CompleteArgs { get; set; } = new();

    [JsonProperty("parameters")]
    public List<ContractParameter> Parameters { get; set; } = new();

    [JsonProperty("rewards")]
    public ContractRewards Rewards { get; set; } = new();

    [JsonProperty("seed")]
    public int Seed { get; set; }

    [JsonProperty("offeredUt")]
    public double OfferedUt { get; set; }

    /// <summary>When an unaccepted offer goes away.</summary>
    [JsonProperty("expireUt", NullValueHandling = NullValueHandling.Ignore)]
    public double? ExpireUt { get; set; }

    /// <summary>The time the player gets once the contract is accepted, seconds (the data's deadline days).</summary>
    [JsonProperty("deadlineSeconds", NullValueHandling = NullValueHandling.Ignore)]
    public double? DeadlineSeconds { get; set; }

    [JsonProperty("acceptedUt", NullValueHandling = NullValueHandling.Ignore)]
    public double? AcceptedUt { get; set; }

    [JsonProperty("deadlineUt", NullValueHandling = NullValueHandling.Ignore)]
    public double? DeadlineUt { get; set; }

    [JsonProperty("finishedUt", NullValueHandling = NullValueHandling.Ignore)]
    public double? FinishedUt { get; set; }

    /// <summary>The offer showed up in Mission Control's list (the data lowers a type's weight by one when such an offer goes away unaccepted).</summary>
    [JsonProperty("seen")]
    public bool Seen { get; set; }

    /// <summary>The player opened the offer's details (the data lowers a type's weight by two when such an offer goes away).</summary>
    [JsonProperty("read")]
    public bool Read { get; set; }

    /// <summary>A person put in space for a rescue (the host removes it again if the contract does not finish).</summary>
    [JsonProperty("spawned", NullValueHandling = NullValueHandling.Ignore)]
    public string? SpawnedPerson { get; set; }

    [JsonIgnore]
    public bool IsMilestone => string.Equals(TypeName, ContractTypes.Progression, StringComparison.Ordinal);

    [JsonIgnore]
    public bool IsFinished => State is ContractState.Completed or ContractState.Failed or ContractState.Cancelled or ContractState.Declined or ContractState.Withdrawn or ContractState.DeadlineExpired;
}

/// <summary>The contract type names of the install that the engine generates, and the milestone type.</summary>
public static class ContractTypes
{
    public const string Progression = "Progression";

    public const string Flag = "Flag";

    public const string Test = "Test";

    public const string Satellite = "Satellite";

    public const string Science = "Science";

    public const string Recovery = "Recovery";

    /// <summary>The types the generator offers (the others are read and counted but not offered yet).</summary>
    public static readonly string[] Generated = { Flag, Test, Satellite, Science, Recovery };
}

/// <summary>
/// Everything the contracts engine keeps, saved in <c>career.json</c> (plan 421): the contracts in every state, the milestones reached, the tests completed (for the repeat rule), the per-type weights, and
/// the generator's seed, round and next run. A snapshot of it is what a revert to launch puts back.
/// </summary>
public sealed class ContractBook
{
    public const int CurrentVersion = 1;

    /// <summary>How many finished contracts are kept; the oldest go first.</summary>
    public const int ArchiveLimit = 100;

    [JsonProperty("version")]
    public int Version { get; set; } = CurrentVersion;

    [JsonProperty("nextId")]
    public int NextId { get; set; } = 1;

    [JsonProperty("contracts")]
    public List<Contract> Contracts { get; set; } = new();

    /// <summary>The milestones reached, as <c>Kind</c> or <c>Kind:Body</c> (<c>Launch</c>, <c>Space</c>, <c>Orbit:Name</c>, <c>Flyby:Name</c>, <c>Land:Name</c>, <c>Splash:Name</c>, <c>Flag:Name</c>, <c>Science:Name</c>).</summary>
    [JsonProperty("milestones")]
    public List<string> Milestones { get; set; } = new();

    /// <summary>Completed test subjects, oldest first (the repeat rule reads the tail).</summary>
    [JsonProperty("completedTests")]
    public List<string> CompletedTests { get; set; } = new();

    [JsonProperty("weights")]
    public Dictionary<string, double> Weights { get; set; } = new(StringComparer.Ordinal);

    [JsonProperty("seed")]
    public int Seed { get; set; }

    [JsonProperty("round")]
    public int Round { get; set; }

    [JsonProperty("nextGenerationUt")]
    public double NextGenerationUt { get; set; }

    public Contract? Find(int id) => Contracts.FirstOrDefault(c => c.Id == id);

    public IEnumerable<Contract> OfferedContracts => Contracts.Where(c => c.State == ContractState.Offered);

    public IEnumerable<Contract> ActiveContracts => Contracts.Where(c => c.State == ContractState.Active);

    /// <summary>Finished contracts, most recent last.</summary>
    public IEnumerable<Contract> Archive => Contracts.Where(c => c.IsFinished);

    public bool Has(string milestone) => Milestones.Contains(milestone, StringComparer.Ordinal);

    private static readonly JsonSerializerSettings Settings = new() { Formatting = Formatting.None, NullValueHandling = NullValueHandling.Ignore };

    /// <summary>The book as JSON text (the launch snapshot).</summary>
    public string ToJson() => JsonConvert.SerializeObject(this, Settings);

    public static ContractBook FromJson(string json) => JsonConvert.DeserializeObject<ContractBook>(json, Settings) ?? new ContractBook();

    public ContractBook Clone() => FromJson(ToJson());

    /// <summary>Replaces everything in this book with <paramref name="other"/>'s (the engine keeps its reference; a revert restores a snapshot into it).</summary>
    public void CopyFrom(ContractBook other)
    {
        Version = other.Version;
        NextId = other.NextId;
        Contracts = other.Contracts;
        Milestones = other.Milestones;
        CompletedTests = other.CompletedTests;
        Weights = other.Weights;
        Seed = other.Seed;
        Round = other.Round;
        NextGenerationUt = other.NextGenerationUt;
    }
}
