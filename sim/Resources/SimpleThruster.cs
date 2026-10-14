// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Resources;

/// <summary>
/// One propellant in a thruster's mix: name + mass fraction (fractions sum to 1).
/// </summary>
public readonly record struct PropellantMixEntry(string Name, double MassFraction);

/// <summary>
/// Rocket thruster using propellant mass flow (SI design constants — not stock).
/// <c>F = I_sp(p) · g0 · ṁ</c> with <c>g0 = 9.80665</c> m/s².
/// Supports a propellant mix (multiple resources drained in proportion) and pressure-dependent Isp.
/// Direction: fixed inertial unit vector, or prograde from current velocity.
/// </summary>
public sealed class SimpleThruster
{
    public const double StandardGravity = 9.80665;

    /// <summary>
    /// Single-propellant constructor (backward-compatible). Creates a one-entry mix.
    /// </summary>
    public SimpleThruster(
        string propellantName,
        double specificImpulseSeconds,
        double propellantMassFlowKgPerSec,
        Vec3? fixedInertialDirection = null,
        bool aimRadialOut = false)
    {
        if (string.IsNullOrWhiteSpace(propellantName))
            throw new ArgumentException("Propellant name required.", nameof(propellantName));
        if (specificImpulseSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(specificImpulseSeconds));
        if (propellantMassFlowKgPerSec <= 0)
            throw new ArgumentOutOfRangeException(nameof(propellantMassFlowKgPerSec));

        PropellantName = propellantName.Trim();
        PropellantMix = new[] { new PropellantMixEntry(PropellantName, 1.0) };
        SpecificImpulseSeconds = specificImpulseSeconds;
        VacuumIspSeconds = specificImpulseSeconds;
        SeaLevelIspSeconds = specificImpulseSeconds;
        PropellantMassFlowKgPerSec = propellantMassFlowKgPerSec;
        AimRadialOut = aimRadialOut;
        FixedInertialDirection = aimRadialOut ? null : fixedInertialDirection;
        if (fixedInertialDirection is Vec3 d && d.SqrMagnitude == 0 && !aimRadialOut)
            throw new ArgumentException("Fixed direction must be non-zero.", nameof(fixedInertialDirection));
    }

    /// <summary>
    /// Full constructor: propellant mix + pressure-dependent Isp via vacuum/sea-level endpoints.
    /// Mass flow is fixed; thrust = Isp(p) · g0 · ṁ.
    /// </summary>
    public SimpleThruster(
        IReadOnlyList<PropellantMixEntry> propellantMix,
        double specificImpulseSeconds,
        double propellantMassFlowKgPerSec,
        Vec3? fixedInertialDirection = null,
        bool aimRadialOut = false,
        double vacuumIspSeconds = 0,
        double seaLevelIspSeconds = 0)
    {
        if (propellantMix is null || propellantMix.Count == 0)
            throw new ArgumentException("Propellant mix must have at least one entry.", nameof(propellantMix));
        if (propellantMassFlowKgPerSec <= 0)
            throw new ArgumentOutOfRangeException(nameof(propellantMassFlowKgPerSec));

        foreach (var entry in propellantMix)
        {
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new ArgumentException("Propellant name required in mix.", nameof(propellantMix));
            if (entry.MassFraction <= 0)
                throw new ArgumentOutOfRangeException(nameof(propellantMix), "Mass fraction must be positive.");
        }

        PropellantMix = propellantMix;
        PropellantName = propellantMix[0].Name;
        SpecificImpulseSeconds = specificImpulseSeconds;
        PropellantMassFlowKgPerSec = propellantMassFlowKgPerSec;
        AimRadialOut = aimRadialOut;
        FixedInertialDirection = aimRadialOut ? null : fixedInertialDirection;
        if (fixedInertialDirection is Vec3 d && d.SqrMagnitude == 0 && !aimRadialOut)
            throw new ArgumentException("Fixed direction must be non-zero.", nameof(fixedInertialDirection));

        VacuumIspSeconds = vacuumIspSeconds > 0 ? vacuumIspSeconds : specificImpulseSeconds;
        SeaLevelIspSeconds = seaLevelIspSeconds > 0 ? seaLevelIspSeconds : VacuumIspSeconds;
    }

    /// <summary>
    /// Full constructor with an atmosphere curve (HermiteCurve keyed by pressure in atm).
    /// </summary>
    public SimpleThruster(
        IReadOnlyList<PropellantMixEntry> propellantMix,
        double specificImpulseSeconds,
        double propellantMassFlowKgPerSec,
        HermiteCurve atmosphereCurve,
        Vec3? fixedInertialDirection = null,
        bool aimRadialOut = false)
        : this(propellantMix, specificImpulseSeconds, propellantMassFlowKgPerSec,
               fixedInertialDirection, aimRadialOut)
    {
        AtmosphereCurve = atmosphereCurve;
    }

    /// <summary>The propellant mix (name + mass fraction, fractions sum to ~1).</summary>
    public IReadOnlyList<PropellantMixEntry> PropellantMix { get; }

    /// <summary>First propellant name (backward-compatible single-name access).</summary>
    public string PropellantName { get; }

    /// <summary>Vacuum Isp (s). Used when pressure = 0 or no atmosphere.</summary>
    public double VacuumIspSeconds { get; }

    /// <summary>Sea-level Isp (s). Used when pressure = 1 atm.</summary>
    public double SeaLevelIspSeconds { get; }

    /// <summary>
    /// Full atmosphere curve (keyed by pressure in atm), when available.
    /// When null, Isp is interpolated linearly between sea-level and vacuum endpoints.
    /// </summary>
    public HermiteCurve? AtmosphereCurve { get; }

    public double SpecificImpulseSeconds { get; }
    public double PropellantMassFlowKgPerSec { get; }

    /// <summary>
    /// Electric charge units drawn per kilogram of propellant mass burned (plan 082); 0 for an engine
    /// that needs none. A thruster that needs charge is not live while the vessel's pool holds none.
    /// </summary>
    public double ElectricChargePerKg { get; init; }

    /// <summary>
    /// Fraction of <see cref="PropellantMassFlowKgPerSec"/> that carries the Isp (plan 091 <c>[P]</c>): the mass flow
    /// of the propellants not marked <c>ignoreForIsp</c> over the whole mix flow. 1 for every rocket. For a jet, thrust
    /// is <c>Isp · g0 ·</c> this share of the flow; the rest is intake air drawn on top of it.
    /// </summary>
    public double IspMassFlowFraction { get; init; } = 1.0;

    /// <summary>
    /// Names of the propellants marked <c>ignoreForIsp</c> (plan 091); null for a rocket. Only used to derive
    /// <see cref="IspPropellantMix"/>.
    /// </summary>
    public IReadOnlyCollection<string>? IgnoredForIspNames { get; init; }

    /// <summary>
    /// The mix without the <c>ignoreForIsp</c> propellants, renormalised: what a Δv or burn-time estimate should
    /// drain, since intake air is gathered rather than carried. The same list as <see cref="PropellantMix"/> when
    /// nothing is ignored (every rocket), so rocket estimates are unchanged.
    /// </summary>
    public IReadOnlyList<PropellantMixEntry> IspPropellantMix
    {
        get
        {
            if (IgnoredForIspNames is not { Count: > 0 } ignored)
                return PropellantMix;
            var kept = new List<PropellantMixEntry>(PropellantMix.Count);
            var sum = 0.0;
            foreach (var e in PropellantMix)
            {
                if (ignored.Contains(e.Name))
                    continue;
                kept.Add(e);
                sum += e.MassFraction;
            }
            if (kept.Count == 0 || sum <= 0)
                return PropellantMix;
            for (var i = 0; i < kept.Count; i++)
                kept[i] = new PropellantMixEntry(kept[i].Name, kept[i].MassFraction / sum);
            return kept;
        }
    }

    /// <summary>Mass flow of the propellants that carry the Isp (kg/s at full throttle): <c>F / (Isp · g0)</c>.</summary>
    public double IspPropellantMassFlowKgPerSec => PropellantMassFlowKgPerSec * IspMassFlowFraction;

    /// <summary>
    /// Per-engine jet terms (plan 091 <c>[H]</c>); null for a rocket. When set, the delivered thrust and flow are the
    /// full-throttle figures times <see cref="JetThrust.Scale"/>.
    /// </summary>
    public IReadOnlyList<JetEngineTerm>? JetTerms { get; init; }

    /// <summary>When set, thrust along this direction (normalized). When null, use prograde at fire time (unless <see cref="AimRadialOut"/>).</summary>
    public Vec3? FixedInertialDirection { get; }

    /// <summary>
    /// When true, thrust along body-relative radial-out (<c>r̂</c>) — free-play surface loft / "up".
    /// </summary>
    public bool AimRadialOut { get; }

    /// <summary>
    /// Evaluate Isp at the given ambient pressure (atm). Uses the atmosphere curve when available,
    /// otherwise linear interpolation between sea-level (p=1) and vacuum (p=0) endpoints.
    /// </summary>
    public double IspAtPressure(double pressureAtm)
    {
        if (AtmosphereCurve is { } curve)
            return curve.Evaluate(pressureAtm);

        if (pressureAtm <= 0)
            return VacuumIspSeconds;
        if (pressureAtm >= 1.0)
            return SeaLevelIspSeconds;
        return VacuumIspSeconds + (SeaLevelIspSeconds - VacuumIspSeconds) * pressureAtm;
    }

    /// <summary>
    /// Thrust force (N) at the given ambient pressure (atm).
    /// <c>F = Isp(p) · g0 · ṁ</c>. Mass flow is fixed; thrust varies with pressure.
    /// </summary>
    public double ThrustForceNewtonsAtPressure(double pressureAtm)
        => IspAtPressure(pressureAtm) * StandardGravity * PropellantMassFlowKgPerSec * IspMassFlowFraction;

    /// <summary>Thrust force (N) at vacuum (p=0). Backward-compatible.</summary>
    public double ThrustForceNewtons => SpecificImpulseSeconds * StandardGravity * PropellantMassFlowKgPerSec * IspMassFlowFraction;

    /// <summary>
    /// Thrust unit vector. When <paramref name="directionOverride"/> is set, that direction
    /// (normalized) wins; otherwise prograde / radial-out / fixed-inertial as configured.
    /// </summary>
    public Vec3 ThrustDirection(StateVector relativeState, Vec3? directionOverride = null)
    {
        if (directionOverride is Vec3 overrideDir)
        {
            if (overrideDir.SqrMagnitude == 0)
                throw new ArgumentException("Thrust direction override must be non-zero.", nameof(directionOverride));
            return overrideDir.Normalized;
        }

        if (AimRadialOut)
        {
            if (relativeState.Position.SqrMagnitude == 0)
                throw new InvalidOperationException("Radial-out thruster requires non-zero position.");
            return relativeState.Position.Normalized;
        }

        if (FixedInertialDirection is Vec3 fixedDir)
            return fixedDir.Normalized;

        var v = relativeState.Velocity;
        if (v.SqrMagnitude == 0)
            throw new InvalidOperationException("Prograde thruster requires non-zero velocity.");
        return v.Normalized;
    }
}
