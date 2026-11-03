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

/// <summary>Plan 484: the difficulty as the original shows it, one to three stars (trivial, significant, exceptional).</summary>
public static class ContractPrestigeRules
{
    /// <summary>The most stars a contract shows.</summary>
    public const int MaxStars = 3;

    /// <summary>One star for trivial, two for significant, three for exceptional.</summary>
    public static int Stars(ContractPrestige prestige) => prestige switch
    {
        ContractPrestige.Significant => 2,
        ContractPrestige.Exceptional => 3,
        _ => 1,
    };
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

    /// <summary>Plan 426: run an experiment at a place on a body (a survey waypoint), within its trigger range and altitude band.</summary>
    SurveyPoint,

    /// <summary>Plan 426: have a new vessel of a type (station, base) in an orbit of a body or landed on it, with a crew capacity and capabilities.</summary>
    BuildVessel,

    /// <summary>Plan 426: have an amount of a resource aboard the vessel.</summary>
    HasResource,

    /// <summary>Plan 426: have crew of a trait aboard the vessel.</summary>
    HasCrewTrait,

    /// <summary>Plan 426: bring named people (a tour's tourists) home alive.</summary>
    ReturnPeople,

    /// <summary>Plan 609: bring a stranded part or craft (put in orbit, or on the ground, when the contract is accepted) home: recovered on the home body, with whatever it was joined to.</summary>
    RecoverPart,

    /// <summary>Plan 783 (our own design, field research): bring back the result of one experiment at one body, situation and biome (the science subject), which the player has not collected yet.</summary>
    ResearchSubject,

    /// <summary>Plan 790 (the install's ARM type): hold a captured asteroid of one size class at a body, in orbit of it or landed on it, that was not held when the contract was accepted.</summary>
    DeliverAsteroid,

    /// <summary>Plan 790 (the install's Sentinel type): have survey telescopes find a number of unknown objects (of one size class, or any).</summary>
    MapAsteroids,

    /// <summary>Plan 1120 (the install's CometDetection type): have survey telescopes find a number of unknown comets.</summary>
    MapComets,

    /// <summary>Plan 1120 (the install's CometSample type): a sample of a comet of one orbit type is transmitted or recovered.</summary>
    SampleComet,

    /// <summary>Plan 1399: a row of a Contract Configurator contract's parameter tree (its text is <see cref="ContractParameter.TitleKey"/> after a <c>=</c>; the tree itself is <see cref="Contract.Config"/>).</summary>
    Configured,
}

/// <summary>Where a survey waypoint's experiment has to be run (plan 426; the install's <c>AllowGround</c>, <c>AllowLow</c> and <c>AllowHigh</c>).</summary>
public enum WaypointBand
{
    /// <summary>On the ground.</summary>
    Ground,

    /// <summary>Above the ground, below the band's threshold (inside the air, or below the threshold of a body without).</summary>
    Low,

    /// <summary>Above the threshold, up to and including orbit.</summary>
    High,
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

    // ---- plan 426: survey waypoints --------------------------------------------------------------------------------------------

    /// <summary>A survey waypoint's latitude in degrees (body-fixed, <c>BodyFixedFrame.ToCartesian</c>'s convention).</summary>
    [JsonProperty("lat", NullValueHandling = NullValueHandling.Ignore)]
    public double? Latitude { get; set; }

    [JsonProperty("lon", NullValueHandling = NullValueHandling.Ignore)]
    public double? Longitude { get; set; }

    /// <summary>How close along the surface the vessel must be, metres.</summary>
    [JsonProperty("range", NullValueHandling = NullValueHandling.Ignore)]
    public double? RangeMetres { get; set; }

    [JsonProperty("band", NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(StringEnumConverter))]
    public WaypointBand? Band { get; set; }

    /// <summary>The altitude (above sea level) that divides low from high, metres.</summary>
    [JsonProperty("threshold", NullValueHandling = NullValueHandling.Ignore)]
    public double? BandThreshold { get; set; }

    /// <summary>The experiment id the waypoint asks for (<c>temperatureScan</c>, <c>evaReport</c>, ...).</summary>
    [JsonProperty("experiment", NullValueHandling = NullValueHandling.Ignore)]
    public string? ExperimentId { get; set; }

    /// <summary>The experiment has to be run by a person outside (an EVA report, a surface sample).</summary>
    [JsonProperty("needsEva")]
    public bool NeedsEva { get; set; }

    /// <summary>The vessel must carry crew (a crew report).</summary>
    [JsonProperty("needsCrew")]
    public bool NeedsCrew { get; set; }

    /// <summary>The waypoint's name for the markers and the lines of the screens.</summary>
    [JsonProperty("site", NullValueHandling = NullValueHandling.Ignore)]
    public string? SiteName { get; set; }

    /// <summary>The title of the experiment, for the tracker's line (a dictionary key or text).</summary>
    [JsonProperty("experimentTitle", NullValueHandling = NullValueHandling.Ignore)]
    public string? ExperimentTitle { get; set; }

    // ---- plan 426: stations, bases, requests and tours ------------------------------------------------------------------------

    /// <summary>The vessel type a build asks for (<c>Station</c> or <c>Base</c>, <c>VesselTypes</c>).</summary>
    [JsonProperty("vesselType", NullValueHandling = NullValueHandling.Ignore)]
    public string? VesselType { get; set; }

    /// <summary>The crew capacity a build asks for, or the number of crew of a trait.</summary>
    [JsonProperty("count", NullValueHandling = NullValueHandling.Ignore)]
    public int? Count { get; set; }

    /// <summary>What the built vessel has to be able to do: <c>antenna</c>, <c>dock</c>, <c>power</c> (see <see cref="ContractCapabilities"/>).</summary>
    [JsonProperty("capabilities")]
    public List<string> Capabilities { get; set; } = new();

    [JsonProperty("resource", NullValueHandling = NullValueHandling.Ignore)]
    public string? ResourceName { get; set; }

    [JsonProperty("amount", NullValueHandling = NullValueHandling.Ignore)]
    public double? Amount { get; set; }

    /// <summary>The crew trait a <see cref="ParameterKind.HasCrewTrait"/> asks for (<c>Pilot</c>, <c>Engineer</c>, <c>Scientist</c>, <c>Tourist</c>).</summary>
    [JsonProperty("trait", NullValueHandling = NullValueHandling.Ignore)]
    public string? Trait { get; set; }

    /// <summary>
    /// Plan 783: the existing station or outpost an expansion contract asks to enlarge, by the vessel's key (<see cref="VesselObservation.Key"/>); null for a new build. An expansion matches that vessel alone, never a
    /// new one, and keeps no list of excluded vessels.
    /// </summary>
    [JsonProperty("expandKey", NullValueHandling = NullValueHandling.Ignore)]
    public string? ExpandKey { get; set; }

    /// <summary>Plan 783: the name of the vessel to expand, for the screens.</summary>
    [JsonProperty("expandName", NullValueHandling = NullValueHandling.Ignore)]
    public string? ExpandName { get; set; }

    /// <summary>
    /// Plan 1080: the seats an expansion's <see cref="ParameterKind.BuildVessel"/> asks to add to the named vessel's. At the accept <see cref="Count"/> is taken again as the seats the vessel has then plus these (the
    /// offer's absolute figure may be stale); null for a contract saved before, which keeps its absolute count.
    /// </summary>
    [JsonProperty("addedSeats", NullValueHandling = NullValueHandling.Ignore)]
    public int? AddedSeats { get; set; }

    /// <summary>Plan 1080: how much more than the named vessel held at the offer an expansion's resource row (units) or crew row (kerbals) asks; re-based at the accept like <see cref="AddedSeats"/>. Null for a contract saved before.</summary>
    [JsonProperty("asked", NullValueHandling = NullValueHandling.Ignore)]
    public double? Asked { get; set; }

    /// <summary>Plan 1080: a <see cref="ParameterKind.ResearchSubject"/> that is done when the science its results gain (<see cref="Gained"/>) reaches <see cref="Amount"/>, not by any one result. False for a contract saved before.</summary>
    [JsonProperty("measuresGain")]
    public bool MeasuresGain { get; set; }

    /// <summary>Plan 1080: the science the results of a gain-measuring research subject have gained so far (the ledger's value of each result, a transmission at its loss).</summary>
    [JsonProperty("gained")]
    public double Gained { get; set; }

    /// <summary>Plan 783: a <see cref="ParameterKind.ResearchSubject"/>'s science subject id (<c>experiment@BodySituationBiome</c>), the key a transmitted or recovered result is filed under.</summary>
    [JsonProperty("subject", NullValueHandling = NullValueHandling.Ignore)]
    public string? SubjectId { get; set; }

    /// <summary>Plan 783: the biome of a research subject, as the player reads it; null when the subject carries none.</summary>
    [JsonProperty("biome", NullValueHandling = NullValueHandling.Ignore)]
    public string? BiomeName { get; set; }

    /// <summary>Plan 790: the asteroid size class (0..8, A..I) a <see cref="ParameterKind.DeliverAsteroid"/> asks to hold, or a <see cref="ParameterKind.MapAsteroids"/> asks to find; null for any class (mapping only).</summary>
    [JsonProperty("rockClass", NullValueHandling = NullValueHandling.Ignore)]
    public int? RockClass { get; set; }

    /// <summary>Plan 1120 (the install's ARM solar ejection): the rock has to be on a solar escape trajectory (the vessel holding it escapes the star) rather than at <see cref="Body"/>'s orbit or ground.</summary>
    [JsonProperty("ejection", NullValueHandling = NullValueHandling.Ignore)]
    public bool? Ejection { get; set; }

    /// <summary>Plan 1120 (the install's Sentinel inclination variant): a <see cref="ParameterKind.MapAsteroids"/> counts only objects whose inclination is greater than this (degrees).</summary>
    [JsonProperty("minInclination", NullValueHandling = NullValueHandling.Ignore)]
    public double? MinInclination { get; set; }

    /// <summary>Plan 1120 (the install's Sentinel eccentricity variant): a <see cref="ParameterKind.MapAsteroids"/> counts only objects whose eccentricity is greater than this.</summary>
    [JsonProperty("minEccentricity", NullValueHandling = NullValueHandling.Ignore)]
    public double? MinEccentricity { get; set; }

    /// <summary>Plan 1120: the comet orbit type (<c>short</c>, <c>intermediate</c>, <c>long</c>, <c>interstellar</c>) a <see cref="ParameterKind.SampleComet"/> asks a sample of.</summary>
    [JsonProperty("cometType", NullValueHandling = NullValueHandling.Ignore)]
    public string? CometType { get; set; }

    /// <summary>Plan 1456: the name of the comet a <see cref="ParameterKind.SampleComet"/> asks a sample of (the install's text names it); null on a contract made before, which any comet of the type completes.</summary>
    [JsonProperty("cometName", NullValueHandling = NullValueHandling.Ignore)]
    public string? CometName { get; set; }

    /// <summary>Plan 789: the different experiments a <see cref="ParameterKind.ReturnScience"/> of <see cref="Count"/> results has seen at its place so far (a contract without a count takes any one result).</summary>
    [JsonProperty("results")]
    public List<string> Results { get; set; } = new();

    /// <summary>Plan 790: how many unknown objects the survey has found for a <see cref="ParameterKind.MapAsteroids"/> so far (its goal is <see cref="Count"/>).</summary>
    [JsonProperty("mapped")]
    public int Mapped { get; set; }

    /// <summary>The people a <see cref="ParameterKind.ReturnPeople"/> brings home, or who have to be aboard for a <see cref="ParameterKind.ReachSituation"/> of a tour.</summary>
    [JsonProperty("people")]
    public List<string> People { get; set; } = new();

    /// <summary>Vessels (and, for a test, activated parts as <c>vessel|part id</c>) that existed when the contract was accepted and so do not count; an entry is dropped when it is no longer seen.</summary>
    [JsonProperty("excluded")]
    public List<string> Excluded { get; set; } = new();

    /// <summary>A short live note for the tracker ("activated: no", "periapsis 71 km"); display only.</summary>
    [JsonProperty("detail", NullValueHandling = NullValueHandling.Ignore)]
    public string? Detail { get; set; }

    /// <summary>The vessel that met the parameter, when it was one (display only).</summary>
    [JsonProperty("metBy", NullValueHandling = NullValueHandling.Ignore)]
    public string? MetBy { get; set; }

    /// <summary>Plan 1399: the node path of a <see cref="ParameterKind.Configured"/> row in the contract's parameter tree (<c>0/2</c>); null for the typed kinds.</summary>
    [JsonProperty("path", NullValueHandling = NullValueHandling.Ignore)]
    public string? NodePath { get; set; }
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

    /// <summary>
    /// Plan 484: the short number the screens show ("#7"): given when the contract is made, saved, kept for its whole life and not given to another contract while this one is offered or active
    /// (<see cref="ContractBook.AllocateNumber"/>). Zero for a milestone and for a contract saved before the number existed and already finished.
    /// </summary>
    [JsonProperty("number")]
    public int Number { get; set; }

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

    /// <summary>Plan 588: the milestone key (<c>Launch</c>, <c>Space</c>, <c>Orbit:Home</c>, ...) an <see cref="ContractTypes.Explore"/> contract is for; null for every other contract.</summary>
    [JsonProperty("milestone", NullValueHandling = NullValueHandling.Ignore)]
    public string? Milestone { get; set; }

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

    /// <summary>Plan 609: the instance id of the part a part recovery stranded (the host removes it again if the contract does not finish); recovery and loss are matched by it.</summary>
    [JsonProperty("spawnedPart", NullValueHandling = NullValueHandling.Ignore)]
    public string? SpawnedPartId { get; set; }

    /// <summary>Plan 609: the name the stranded craft was given (a recovery of that vessel by name counts too).</summary>
    [JsonProperty("spawnedPartVessel", NullValueHandling = NullValueHandling.Ignore)]
    public string? SpawnedPartVessel { get; set; }

    /// <summary>Plan 426: the tourists a tour put in the roster (the host takes them out again when the contract ends).</summary>
    [JsonProperty("spawnedPeople")]
    public List<string> SpawnedPeople { get; set; } = new();

    /// <summary>Plan 1399: what a Contract Configurator contract keeps beyond the typed fields (its resolved values, the state of its parameter tree); null for every other contract.</summary>
    [JsonProperty("config", NullValueHandling = NullValueHandling.Ignore)]
    public Periapsis.Sim.Contracts.Config.ConfigContractData? Config { get; set; }

    [JsonIgnore]
    public bool IsMilestone => string.Equals(TypeName, ContractTypes.Progression, StringComparison.Ordinal);

    /// <summary>True while the contract is offered or accepted (its <see cref="Number"/> is in use).</summary>
    [JsonIgnore]
    public bool IsAlive => State is ContractState.Offered or ContractState.Active;

    /// <summary>"#7", or empty without a number.</summary>
    [JsonIgnore]
    public string NumberText => Number > 0 ? "#" + Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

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

    /// <summary>Plan 426: survey waypoints.</summary>
    public const string Survey = "Survey";

    /// <summary>Plan 426: a new orbital station.</summary>
    public const string Station = "Station";

    /// <summary>Plan 426: a new surface outpost.</summary>
    public const string Base = "Base";

    /// <summary>Plan 426: a tour for tourists.</summary>
    public const string Tour = "Tour";

    /// <summary>Plan 588: the progress chain (launch, reach space, orbit, the next body), offered one step at a time and never drawn by the generator.</summary>
    public const string Explore = "Explore";

    /// <summary>The types the generator offers (the others are read and counted but not offered yet; <c>docs/36</c> section 9).</summary>
    public static readonly string[] Generated = { Flag, Test, Satellite, Science, Recovery, Survey, Station, Base, Tour, FieldResearch, Arm, Sentinel, CometDetection, CometSample };

    /// <summary>Plan 1120: the install's comet survey type (<c>CometDetection</c>): find unknown comets with a survey telescope.</summary>
    public const string CometDetection = "CometDetection";

    /// <summary>Plan 1120: the install's comet sample type (<c>CometSample</c>): a person takes a sample of a comet, transmitted or recovered.</summary>
    public const string CometSample = "CometSample";

    /// <summary>Plan 790: the install's asteroid recovery type (<c>ARM</c>): capture an asteroid and bring it to a body.</summary>
    public const string Arm = "ARM";

    /// <summary>Plan 790: the install's survey type (<c>Sentinel</c>): find unknown objects with a survey telescope.</summary>
    public const string Sentinel = "Sentinel";

    /// <summary>
    /// Plan 783, our own design (not in the install): gather the science of experiments at a place the player has not collected from yet. Priced and limited like the science type, whose rewards and expiry
    /// it reads (the install has no block of its own).
    /// </summary>
    public const string FieldResearch = "FieldResearch";
}

/// <summary>What a station or an outpost can be asked to be able to do (plan 426; the install's three phrases: has an antenna, has a docking port, can generate power).</summary>
public static class ContractCapabilities
{
    public const string Antenna = "antenna";

    public const string DockingPort = "dock";

    public const string Power = "power";

    public static readonly string[] All = { Antenna, DockingPort, Power };

    /// <summary>
    /// Plan 783: a part with a motorized wheel (the install's mobile outpost: "the outpost must be on motorized wheels"). Not in <see cref="All"/>: no contract asks for it among its random capabilities; a mobile
    /// outpost adds it to its build line.
    /// </summary>
    public const string Motorized = "motorized";

    /// <summary>Plan 783: the vessel carries a captured asteroid (the install's asteroid-embedded station). Not in <see cref="All"/>, as <see cref="Motorized"/>.</summary>
    public const string Asteroid = "asteroid";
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

    /// <summary>Plan 1399: the data store of the Contract Configurator layer (<c>$name</c> values written by <c>Expression</c> behaviours), as JSON values.</summary>
    [JsonProperty("store")]
    public Dictionary<string, Newtonsoft.Json.Linq.JToken?> Store { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Plan 1399: the names a <c>VesselParameterGroup</c> <c>define</c>d, mapped to the vessel's key.</summary>
    [JsonProperty("defined")]
    public Dictionary<string, string> Defined { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Plan 1399: progress facts the stock milestones do not keep (<c>Escape:Kerbin</c>, <c>Spacewalk</c>, <c>SurfaceEVA:Mun</c>, <c>Docking</c>, <c>Rendezvous</c>, <c>ReturnFromOrbit:Mun</c>, <c>ReturnFromSurface:Mun</c>).</summary>
    [JsonProperty("progress")]
    public List<string> Progress { get; set; } = new();

    /// <summary>Plan 1399: what each vessel has done that a progress fact needs (<c>orbit:Mun</c>, <c>landed:Mun</c>), by the vessel's key.</summary>
    [JsonProperty("vesselHistory")]
    public Dictionary<string, List<string>> VesselHistory { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The short numbers go 1 to this, then round again (plan 484).</summary>
    public const int MaxShortNumber = 99;

    /// <summary>The next short number to try (plan 484); each contract takes the next one not used by a contract that is still offered or active, so a number is not used twice at once and not at once again.</summary>
    [JsonProperty("nextNumber")]
    public int NextNumber { get; set; } = 1;

    /// <summary>
    /// Plan 484: a short number for a new contract: counting up from <see cref="NextNumber"/> and round again after <see cref="MaxShortNumber"/>, skipping every number an offered or active contract holds. When all
    /// 99 are held the numbers continue above it (never shared).
    /// </summary>
    public int AllocateNumber()
    {
        var held = new HashSet<int>(Contracts.Where(c => c.IsAlive && c.Number > 0).Select(c => c.Number));
        var start = NextNumber is < 1 or > MaxShortNumber ? 1 : NextNumber;
        for (var i = 0; i < MaxShortNumber; i++)
        {
            var n = ((start - 1 + i) % MaxShortNumber) + 1;
            if (held.Contains(n))
                continue;
            NextNumber = (n % MaxShortNumber) + 1;
            return n;
        }
        var over = MaxShortNumber + 1;
        while (held.Contains(over))
            over++;
        return over;
    }

    /// <summary>Gives <paramref name="contract"/> a short number when it has none and is not a milestone.</summary>
    public void AssignNumber(Contract contract)
    {
        if (contract.Number <= 0 && !contract.IsMilestone)
            contract.Number = AllocateNumber();
    }

    /// <summary>Numbers every offered or active contract that has none (a game saved before plan 484).</summary>
    public void EnsureNumbers()
    {
        foreach (var c in Contracts.Where(c => c.IsAlive).ToList())
            AssignNumber(c);
    }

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
        NextNumber = other.NextNumber;
        Contracts = other.Contracts;
        Milestones = other.Milestones;
        CompletedTests = other.CompletedTests;
        Weights = other.Weights;
        Seed = other.Seed;
        Round = other.Round;
        NextGenerationUt = other.NextGenerationUt;
        Store = other.Store;
        Defined = other.Defined;
        Progress = other.Progress;
        VesselHistory = other.VesselHistory;
    }
}
