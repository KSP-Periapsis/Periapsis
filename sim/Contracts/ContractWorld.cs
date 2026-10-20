// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Contracts;

/// <summary>A part aboard a vessel: its instance id and its definition name.</summary>
public readonly record struct PartRef(string Id, string Name);

/// <summary>
/// What the engine sees of one vessel at one moment (plan 421): the session builds one per vessel every second and the engine evaluates the parameters against them. Altitudes are above sea level
/// and speeds are relative to the body's surface in or near the air and orbital in space (<c>[H]</c>, <c>docs/36</c> section 4.4). Orbit values are null when the vessel is landed or not on a bound orbit.
/// </summary>
public sealed record VesselObservation(
    string Name,
    string Body,
    ContractSituation Situation,
    double AltitudeMetres,
    double SpeedMetresPerSecond,
    double AirDensity,
    double? ApoapsisAltitude,
    double? PeriapsisAltitude,
    double? InclinationDegrees,
    bool IsPerson,
    IReadOnlyList<string> Crew,
    IReadOnlyList<PartRef> Parts,
    IReadOnlyList<PartRef> ActivatedParts);

/// <summary>What the generator needs to know of a body.</summary>
public sealed record ContractBodyInfo(
    string Name,
    bool IsHome,
    bool IsSun,
    bool HasAtmosphere,
    bool HasOxygen,
    double Radius,
    double AtmosphereTop,
    double SphereOfInfluence,
    double RewardFactor);

/// <summary>A part that a test contract can ask for.</summary>
public sealed record ContractTestPart(string PartName, string Title, TestSubjectModule Module);

/// <summary>A part that a satellite contract can ask the satellite to carry (the part is unlocked in this game).</summary>
public sealed record ContractPartOption(string PartName, string Title);

/// <summary>Everything the generator reads from the game (plan 421), built by the session when offers are made.</summary>
public sealed record ContractWorldInfo(
    IReadOnlyList<ContractBodyInfo> Bodies,
    IReadOnlyList<ContractTestPart> TestParts,
    Func<string, bool> PartUnlocked,
    Func<string, string> PartTitle,
    Func<int, string>? NewPersonName)
{
    /// <summary>True when the game can put a stranded person in space (it can name one).</summary>
    public bool CanSpawnRescue => NewPersonName is not null;

    public ContractBodyInfo? Home => Bodies.FirstOrDefault(b => b.IsHome);

    public ContractBodyInfo? Find(string name) => Bodies.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal));
}

/// <summary>What the engine asks of the game for a rescue (plan 421): put a stranded person in space, and take one away again.</summary>
public interface IContractHost
{
    /// <summary>Puts a person named <paramref name="person"/> in a circular orbit around <paramref name="body"/> at <paramref name="altitudeMetres"/>; false when it cannot.</summary>
    bool SpawnStranded(string person, string body, double altitudeMetres);

    /// <summary>Removes the stranded person's vessel (the rescue did not finish).</summary>
    void RemoveStranded(string person);
}

/// <summary>What happened to a contract, for messages and screens (plan 421).</summary>
public enum ContractNoticeKind
{
    Offered,

    Accepted,

    ParameterComplete,

    ParameterFailed,

    Completed,

    Failed,

    Cancelled,

    Declined,

    Withdrawn,

    DeadlineExpired,

    Milestone,
}

/// <summary>One thing that happened (plan 421): the contract, the parameter when one was involved, and what was paid or charged when anything was.</summary>
public sealed record ContractNotice(ContractNoticeKind Kind, Contract Contract, ContractParameter? Parameter, AppliedReward? Reward, string? Detail = null);
