// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// What a jet's thrust curves are evaluated at (plan 091): the surface-relative Mach number and the <c>atmCurve</c>
/// input, the air density over <see cref="JetThrust.ReferenceDensityKgPerM3"/> (plan 191; not over the body's own
/// sea-level density).
/// </summary>
public readonly record struct JetConditions(double Mach, double DensityRatio);

/// <summary>
/// One air-breathing engine's contribution to a thruster (plan 091). <paramref name="VelCurve"/> and
/// <paramref name="AtmCurve"/> are null when the engine's <c>useVelCurve</c> / <c>useAtmCurve</c> flag is off.
/// </summary>
/// <param name="ThrustN">The engine's limited full-throttle thrust in newtons.</param>
/// <param name="FlowMultCap">The engine's <c>flowMultCap</c> (plan 191); null = no cap.</param>
/// <param name="FlamedOut">Plan 369: the engine is flamed out (<see cref="JetFlameout"/>); its scale is 0 whatever the air.</param>
public sealed record JetEngineTerm(
    double ThrustN, HermiteCurve? VelCurve, HermiteCurve? AtmCurve, double? FlowMultCap = null, bool FlamedOut = false);

/// <summary>
/// Jet thrust scaling (plan 091). The curve keys are <c>[C]</c> (read from the part files); that the
/// <c>velCurve</c> x axis is Mach number and the <c>atmCurve</c> x axis is density over 1.225 kg/m3 (plan 191 <c>[P]</c>), and that
/// the two simply multiply thrust, are <c>[H]</c>: the corpus gives keys and values, not the formula. Isolated here so
/// a later observation changes one function.
/// </summary>
public static class JetThrust
{
    /// <summary>Speed of sound (m/s) when the atmosphere sample carries no temperature. <c>[H]</c></summary>
    public const double DefaultSpeedOfSound = 340.0;

    /// <summary>
    /// The density (kg/m3) the <c>atmCurve</c> input is measured against (plan 191 <c>[P]</c>, OBS-2026-10-12 §1:
    /// the curve reads 0.8673 at input 0.8641 = density 1.0585 / 1.225).
    /// </summary>
    public const double ReferenceDensityKgPerM3 = 1.225;

    /// <summary>
    /// Soft cap, linear part (plan 191 <c>[P]</c>, OBS-2026-10-12 §1): the cap's multiplier <c>a</c> in
    /// <c>y = C + a·ln(1 + (x − C)/b)</c> is <c>CapLogScale · C</c>. A fit to the four capped rows measured at
    /// C = 2 (residuals ≤ 0.003), not a derived law; its scaling with C is a choice, only C = 2 was measured.
    /// </summary>
    public const double CapLogScale = 0.40;

    /// <summary>Soft cap, knee width: <c>b = CapKneeScale · C</c>. <c>[P]</c>, same fit as <see cref="CapLogScale"/>.</summary>
    public const double CapKneeScale = 0.775;

    private const double Gamma = 1.4;
    private const double GasConstant = 287.0;

    /// <summary>
    /// The thrust (and flow) multiplier of a thruster's jet engines at <paramref name="conditions"/>: the
    /// thrust-weighted mean of each engine's <c>velCurve(Mach) · atmCurve(ρ/ρ₀)</c>. Each is then soft-capped by its <c>flowMultCap</c> (<see cref="EngineScale"/>). A rocket in the same group has
    /// a term with no curves, so it counts as 1. Null terms (every rocket) give exactly 1. Curve inputs clamp to the curve's
    /// key range (<see cref="HermiteCurve.Evaluate(double)"/>). Zero density gives 0 for an engine with an
    /// <c>atmCurve</c>: a jet cannot thrust in vacuum.
    /// </summary>
    public static double Scale(IReadOnlyList<JetEngineTerm>? terms, JetConditions conditions)
    {
        if (terms is null || terms.Count == 0)
            return 1.0;

        var total = 0.0;
        var delivered = 0.0;
        foreach (var t in terms)
        {
            total += t.ThrustN;
            delivered += t.ThrustN * EngineScale(t, conditions);
        }

        return total > 0 ? delivered / total : 1.0;
    }

    /// <summary>
    /// One engine's multiplier: <c>x = velCurve · atmCurve</c>, then the <c>flowMultCap</c> soft cap (plan 191
    /// <c>[P]</c>, OBS-2026-10-12 §1): <c>y = x</c> for <c>x ≤ C</c>, else <c>C + a·ln(1 + (x − C)/b)</c> with
    /// <c>a = </c><see cref="CapLogScale"/><c>·C</c>, <c>b = </c><see cref="CapKneeScale"/><c>·C</c>. No cap = no change.
    /// </summary>
    public static double EngineScale(JetEngineTerm term, JetConditions conditions)
        => term.FlamedOut ? 0.0 : AirScale(term, conditions);

    /// <summary>
    /// What the air alone gives one engine (plan 369): the capped scale ignoring <see cref="JetEngineTerm.FlamedOut"/>. The flame-out
    /// rule (<see cref="JetFlameout.Next"/>) reads this, so a flamed-out engine can relight.
    /// </summary>
    public static double AirScale(JetEngineTerm term, JetConditions conditions)
        => SoftCap(UncappedScale(term, conditions), term.FlowMultCap);

    /// <summary>The cap formula on its own (plan 191). A null or non-positive cap returns <paramref name="x"/>.</summary>
    public static double SoftCap(double x, double? cap)
    {
        if (cap is not { } c || c <= 0 || x <= c)
            return x;
        return c + CapLogScale * c * System.Math.Log(1.0 + (x - c) / (CapKneeScale * c));
    }

    /// <summary>One engine's <c>velCurve · atmCurve</c> product before the flow cap (plan 191 readouts).</summary>
    public static double UncappedScale(JetEngineTerm term, JetConditions conditions)
    {
        var scale = 1.0;
        if (term.VelCurve is not null)
            scale *= term.VelCurve.Evaluate(conditions.Mach);
        if (term.AtmCurve is not null)
            scale *= conditions.DensityRatio > 0 ? term.AtmCurve.Evaluate(conditions.DensityRatio) : 0.0;
        return System.Math.Max(0.0, scale);
    }

    /// <summary>The thrust-weighted mean of the engines' uncapped products (plan 191 readouts); 1 without terms.</summary>
    public static double UncappedScale(IReadOnlyList<JetEngineTerm>? terms, JetConditions conditions)
    {
        if (terms is null || terms.Count == 0)
            return 1.0;
        double total = 0, delivered = 0;
        foreach (var t in terms)
        {
            total += t.ThrustN;
            delivered += t.ThrustN * UncappedScale(t, conditions);
        }
        return total > 0 ? delivered / total : 1.0;
    }

    /// <summary>
    /// The air a vessel moves through at a body-centred state: density (kg/m3), the density over <see cref="ReferenceDensityKgPerM3"/> (the
    /// <c>atmCurve</c> input, plan 191), surface-relative airspeed (m/s) and Mach. Airspeed is relative to the rotating surface. The speed of sound is <c>√(1.4 · 287 · T)</c> from the
    /// sample's temperature, else <see cref="DefaultSpeedOfSound"/>. No atmosphere gives all zeros.
    /// </summary>
    public static AirState AirAt(
        Vec3 position, Vec3 velocity, AtmosphereSource? atmosphere, double? rotationPeriodSeconds)
    {
        if (atmosphere is not { IsEmpty: false } atm)
            return new AirState(0, 0, 0, 0);

        var sample = atm.SampleAltitude(atm.Altitude(position.Magnitude));
        var density = System.Math.Max(0.0, sample.Density);
        var ratio = density / ReferenceDensityKgPerM3;

        var airspeed = (velocity - Frames.BodyFixedFrame.SurfaceVelocity(position, rotationPeriodSeconds)).Magnitude;
        var c = sample.Temperature is { } temperature && temperature > 0
            ? System.Math.Sqrt(Gamma * GasConstant * temperature)
            : DefaultSpeedOfSound;
        return new AirState(density, ratio, airspeed, airspeed / c);
    }

    /// <summary>Mach and <c>atmCurve</c> input at a body-centred state; see <see cref="AirAt"/>.</summary>
    public static JetConditions ConditionsAt(
        Vec3 position, Vec3 velocity, AtmosphereSource? atmosphere, double? rotationPeriodSeconds)
    {
        var air = AirAt(position, velocity, atmosphere, rotationPeriodSeconds);
        return new JetConditions(air.Mach, air.DensityRatio);
    }

    /// <summary>
    /// The thrust-weighted <c>velCurve</c> and <c>atmCurve</c> factors and their product (<see cref="Scale"/>) for
    /// a thruster's engines, for readouts. A curve an engine does not use counts as 1 for it.
    /// </summary>
    public static (double Vel, double Atm, double Scale) Breakdown(
        IReadOnlyList<JetEngineTerm>? terms, JetConditions conditions)
    {
        if (terms is null || terms.Count == 0)
            return (1.0, 1.0, 1.0);
        double total = 0, vel = 0, atm = 0;
        foreach (var t in terms)
        {
            total += t.ThrustN;
            vel += t.ThrustN * (t.VelCurve is null ? 1.0 : t.VelCurve.Evaluate(conditions.Mach));
            atm += t.ThrustN * (t.AtmCurve is null ? 1.0 : (conditions.DensityRatio > 0 ? t.AtmCurve.Evaluate(conditions.DensityRatio) : 0.0));
        }
        return total > 0 ? (vel / total, atm / total, Scale(terms, conditions)) : (1.0, 1.0, 1.0);
    }
}

/// <summary>Air at the vessel (plan 091): density kg/m3, density over 1.225 kg/m3 (plan 191), airspeed m/s, Mach.</summary>
public readonly record struct AirState(double Density, double DensityRatio, double Airspeed, double Mach);

/// <summary>
/// The jet thrust scale terms at one step (plan 091): the conditions and the thrust-weighted curve factors.
/// <c>UncappedScale</c> is the product before the flow cap (plan 191); it exceeds <c>Scale</c> when the cap binds.
/// </summary>
public readonly record struct JetReadout(
    bool IsJet, double Mach, double DensityRatio, double VelFactor, double AtmFactor, double Scale,
    double UncappedScale = 1.0);
