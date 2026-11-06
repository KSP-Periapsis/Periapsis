// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One tank owned by a part (plan 072).
/// </summary>
public readonly record struct PartTankInfo(
    string ResourceName,
    double Amount,
    double MaxAmount)
{
    public double FillFraction => MaxAmount > 0 ? Amount / MaxAmount : 0;
}

/// <summary>
/// Engine figures for a part that is an engine (plan 072). Null thrust values mean the part is not
/// an engine or has no catalogue entry.
/// </summary>
public readonly record struct PartEngineInfo(
    double MaxThrustNewtons,
    double CurrentThrustNewtons,
    bool IsActive,
    bool IsFlamedOut,
    /// <summary>EC per second at full thrust for an engine that burns electric charge (plan 082); 0 otherwise.</summary>
    double ElectricChargePerSecondAtFullThrust = 0,
    /// <summary>The <c>engineID</c> of the running mode on a two-mode engine (plan 092); null on a single-mode engine.</summary>
    string? ModeEngineId = null,
    /// <summary>Plan 368: the thrust multiplier the air gives this air-breathing engine now (<c>velCurve · atmCurve</c>, capped); 1 for a rocket. <see cref="CurrentThrustNewtons"/> already includes it.</summary>
    double JetScale = 1.0,
    /// <summary>Plan 368: true for an engine whose thrust follows a jet curve.</summary>
    bool IsJet = false,
    /// <summary>Plan 369: the engine is flamed out because the air is too thin (<see cref="Periapsis.Sim.Resources.JetFlameout"/>), not because its propellant is gone.</summary>
    bool ThinAirFlameout = false,
    /// <summary>Plan 1514: the gimbal range in degrees as text; null when not read.</summary>
    string? GimbalText = null);

/// <summary>
/// Read-only snapshot of one part's state, built on demand for an open window (plan 072).
/// No per-frame cost when no window is open.
/// </summary>
public readonly record struct PartInfoSnapshot(
    int VesselIndex,
    string PartInstanceId,
    string DisplayName,
    string PartName,
    IReadOnlyList<PartTankInfo> Tanks,
    double? TemperatureKelvin,
    double? TemperatureLimitKelvin,
    IReadOnlyList<string> CrewNames,
    PartEngineInfo? Engine,
    ParachutePhase? ParachutePhase,
    bool IsDecoupler,
    bool IsDockingPort,
    bool IsDeployablePanel,
    bool IsLandingLeg,
    bool IsDeployableAntenna = false,
    bool IsDeployableRadiator = false);
