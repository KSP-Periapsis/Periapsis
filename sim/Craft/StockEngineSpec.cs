// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Craft;

/// <summary>
/// One propellant entry from a PROPELLANT sub-node (name + ratio pair).
/// <paramref name="IgnoreForIsp"/> is the <c>ignoreForIsp</c> key (plan 091): <c>True</c> on the
/// <c>IntakeAir</c> propellant of 7 of 7 air-breathing engine modules in the install, absent elsewhere.
/// The key is <c>[C]</c>; what it means for fuel flow is <c>[P]</c> (plan 091).
/// </summary>
public readonly record struct PropellantEntry(string Name, double Ratio, bool IgnoreForIsp = false);

/// <summary>
/// Plan 1484: the rotor model of an engine whose rotor speed is its own state (<see cref="Periapsis.Data.Parts.Modules.EngineRotor"/>): the rotor speed share winds up by <paramref name="RisePerSecond"/> while the engine runs and down by
/// <paramref name="BrakePerSecond"/> + throttle * <paramref name="DrainPerSecond"/> otherwise, and the thrust is the throttle (times <paramref name="ThrottleCurve"/>) times that share. Null on a stock engine.
/// </summary>
public sealed record RpmSpoolSpec(double RisePerSecond, double BrakePerSecond, double DrainPerSecond, HermiteCurve? ThrottleCurve);

/// <summary>
/// Parsed stock engine specification from a ModuleEngines / ModuleEnginesFX block.
/// All values are data literals from the PART cfg (docs/18 §3–§5).
/// <para>
/// Plan 091 adds the jet keys, present on 7 of 7 air-breathing modules: <see cref="VelCurve"/> and
/// <see cref="AtmCurve"/> (null when the node is absent) and the <c>useVelCurve</c> / <c>useAtmCurve</c>
/// flags (<c>false</c> when absent). Key names and values are <c>[C]</c>; their x axes (Mach number, density
/// ratio) and how thrust uses them are <c>[H]</c>.
/// </para>
/// <para>
/// Plan 092 adds <see cref="EngineId"/> (<c>engineID</c>, null when absent), <see cref="AccelerationRate"/> and
/// <see cref="DecelerationRate"/> (<c>engineAccelerationSpeed</c> / <c>engineDecelerationSpeed</c>, null when
/// absent). Key names and values are <c>[C]</c> (18 / 7 of 60 engine modules); what the rates mean is <c>[H]</c>,
/// see the spool rules in docs/09.
/// </para>
/// <para>
/// Plan 191 adds <see cref="FlowMultCap"/> (<c>flowMultCap</c>, null when absent = no cap; 4 engine modules carry it).
/// The key is <c>[C]</c>; its use as a soft cap on the jet multiplier is <c>[P]</c> (see <c>JetThrust</c>).
/// </para>
/// </summary>
public sealed record StockEngineSpec(
    double MaxThrustKiloNewtons,
    double VacuumIspSeconds,
    double SeaLevelIspSeconds,
    string? ThrustVectorTransformName,
    IReadOnlyList<PropellantEntry> Propellants,
    string EngineType,
    HermiteCurve? VelCurve = null,
    HermiteCurve? AtmCurve = null,
    bool UseVelCurve = false,
    bool UseAtmCurve = false,
    string? EngineId = null,
    double? AccelerationRate = null,
    double? DecelerationRate = null,
    double? FlowMultCap = null,
    bool ThrottleLocked = false,
    bool AllowShutdown = true,
    double? EcRateAtFull = null,
    RpmSpoolSpec? Rpm = null)
{
    // Plan 1398: a module's setting tunes the engine (ModuleEngineTuning): the key says how much electric charge a second the engine draws at full flow, whatever the propellant ratios say.
    /// <summary>Max thrust in newtons.</summary>
    public double MaxThrustNewtons => MaxThrustKiloNewtons * 1000.0;

    /// <summary>
    /// Plan 2059: this engine with its maximum thrust multiplied by a DLL module's rescale factor (<c>CraftAssemblyPart.EngineThrustFactor</c>: TweakScale's
    /// exponent on <c>maxThrust</c>). The specific impulse and the propellant mix do not change, so the fuel flow follows the thrust. A factor of one returns this.
    /// </summary>
    public StockEngineSpec Rescaled(double thrustFactor) =>
        System.Math.Abs(thrustFactor - 1.0) < 1e-12 ? this : this with { MaxThrustKiloNewtons = MaxThrustKiloNewtons * thrustFactor };
}
