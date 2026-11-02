// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Resources;

/// <summary>What one core radiator offers a core this step: the cooling it can give and how far above its target it reaches full cooling.</summary>
/// <param name="CapacityKw">The radiator's <c>maxEnergyTransfer</c> in kW, already shared with the other cores it serves.</param>
/// <param name="OvercoolFactor">The radiator's <c>overcoolFactor</c> (0.25).</param>
public readonly record struct RadiatorOffer(double CapacityKw, double OvercoolFactor);

/// <summary>
/// Plans 394 and 687: the core temperature of a drill, ore processor or RTG, its heat balance and its thermal efficiency (docs/25 §10 and §12).
/// <para>
/// What the install fixes <c>[C]</c>: every key and curve the functions below read (<see cref="CoreHeatSpec"/>, <see cref="CoreRadiatorSpec"/>, the
/// <c>TemperatureModifier</c>, <c>ThermalEfficiency</c> and <c>PassiveEnergy</c> curves), the displayed units (K, kW) and, for one part, the saved
/// energy (the core's temperature times the part's thermal mass). What it does not fix <c>[H]</c> is gathered in the constants of this class, and
/// nothing else in the sim carries a core number: the unit of the curves' heat values, the core's share of the part's heat capacity, the strength
/// of the core-to-part coupling. Reading a running drill's core temperature against time (Q-25-coreheat) replaces them.
/// </para>
/// <para>
/// The balance, in kW into the core: the heat a running module makes (<c>TemperatureModifier</c> at the core temperature, one per running module)
/// plus the passive heat (<c>PassiveEnergy</c> times <c>CoreEnergyMultiplier</c>) minus what flows to the part (<c>CoreToPartRatio</c> times
/// <see cref="CouplingKwPerKelvin"/> times the temperature difference) minus what radiators take. A radiator takes nothing at or below its
/// target and its full capacity beyond <c>overcoolFactor</c> times the goal above it; the target is the goal while a module runs and the part's
/// temperature while none does. All radiators together take at most the core's <c>MaxCoolant</c>.
/// </para>
/// </summary>
public static class CoreHeatModel
{
    /// <summary>
    /// Kilowatts per unit of a heat curve value or of a radiator's <c>maxEnergyTransfer</c> [H]. The two share one scale: a mini drill's modifier is 2500 at
    /// its goal and the smallest radiator transfers 2500, so reading both as watts balances them (2.5 kW), and kW is what the install's text shows.
    /// </summary>
    public const double KilowattsPerConfigUnit = 0.001;

    /// <summary>
    /// The share of the part's heat capacity that the core's own temperature moves against [H]. The part's whole capacity (mass times
    /// <c>standardSpecificHeatCapacity</c>) would take hours to warm at the install's heat values; 1 % warms a mini drill in about two minutes.
    /// The saved energy still uses the whole capacity (<see cref="SavedEnergyKj"/>), the one convention the install's saves support (docs/25 §12.5).
    /// </summary>
    public const double CoreShareOfPartCapacity = 0.01;

    /// <summary>The core-to-part conductance in kW per kelvin at a <c>CoreToPartRatio</c> of 1 [H].</summary>
    public const double CouplingKwPerKelvin = 0.01;

    /// <summary>The longest step the balance is integrated with, seconds (a longer span is cut into steps of at most <see cref="MaxSteps"/> parts).</summary>
    public const double MaxStepSeconds = 30.0;

    /// <summary>The most steps one call takes; a longer span (time warp) takes proportionally longer steps, which the implicit update tolerates.</summary>
    public const int MaxSteps = 400;

    /// <summary>A core within this many kelvin of its part's temperature, with nothing heating it, counts as settled (the session drops its state).</summary>
    public const double SettledKelvin = 0.5;

    private static readonly ConditionalWeakTable<IReadOnlyList<Keyframe>, HermiteCurve> Curves = new();

    private static double Evaluate(IReadOnlyList<Keyframe>? curve, double x)
    {
        if (curve is null || curve.Count == 0)
            return 0.0;
        return Curves.GetValue(curve, k => new HermiteCurve(k)).Evaluate(x);
    }

    /// <summary>The part's heat capacity in kJ per kelvin: its mass times <c>standardSpecificHeatCapacity</c> (800 kJ per tonne-kelvin, <c>Physics.cfg</c>).</summary>
    public static double PartHeatCapacityKjPerK(CoreHeatSpec spec) =>
        spec.MassTonnes * PartThermalModel.SpecificHeatJoulesPerKilogramKelvin;

    /// <summary>The heat capacity the core temperature moves against, in kJ per kelvin <c>[H]</c>.</summary>
    public static double CoreHeatCapacityKjPerK(CoreHeatSpec spec) => PartHeatCapacityKjPerK(spec) * CoreShareOfPartCapacity;

    /// <summary>The <c>CoreThermalEnergy</c> a save holds for a core at <paramref name="coreKelvin"/>: the temperature times the part's heat capacity (docs/25 §12.5).</summary>
    public static double SavedEnergyKj(CoreHeatSpec spec, double coreKelvin) => coreKelvin * PartHeatCapacityKjPerK(spec);

    /// <summary>The core temperature a saved <c>CoreThermalEnergy</c> stands for.</summary>
    public static double KelvinOfSavedEnergy(CoreHeatSpec spec, double energyKj) => energyKj / PartHeatCapacityKjPerK(spec);

    /// <summary>
    /// The heat the running modules of a part make at a core temperature, kW. <paramref name="runningModules"/> is the sum of the running modules' loads: 1 for a
    /// converter, and the engineer multiplier m for a drill (plan 1385 [P], wiki: "heat production also scales up with the engineer bonus multiplier").
    /// </summary>
    public static double ModuleHeatKw(CoreHeatSpec spec, double coreKelvin, double runningModules) =>
        runningModules <= 0 ? 0.0 : runningModules * System.Math.Max(Evaluate(spec.TemperatureModifier, coreKelvin), 0.0) * KilowattsPerConfigUnit;

    /// <summary>The passive heat of a core (the RTG's decay heat), kW.</summary>
    public static double PassiveHeatKw(CoreHeatSpec spec, double coreKelvin) =>
        System.Math.Max(Evaluate(spec.PassiveEnergy, coreKelvin), 0.0) * spec.CoreEnergyMultiplier * KilowattsPerConfigUnit;

    /// <summary>The heat flowing from the core into its part at these temperatures, kW (negative when the part is the hotter).</summary>
    public static double FlowToPartKw(CoreHeatSpec spec, double coreKelvin, double partKelvin) =>
        spec.CoreToPartRatio * CouplingKwPerKelvin * (coreKelvin - partKelvin);

    /// <summary>
    /// What the radiators take from a core, kW: each offer's capacity times how far the core stands above its target (the goal while a module runs,
    /// the part's temperature otherwise) as a fraction of <c>overcoolFactor</c> times the goal, the sum limited by the core's <c>MaxCoolant</c>.
    /// </summary>
    public static double RadiatorCoolingKw(CoreHeatSpec spec, double coreKelvin, double partKelvin, bool running, IReadOnlyList<RadiatorOffer>? offers)
    {
        if (offers is null || offers.Count == 0)
            return 0.0;
        var target = running ? spec.GoalKelvin : partKelvin;
        var total = 0.0;
        foreach (var offer in offers)
        {
            var band = System.Math.Max(offer.OvercoolFactor * spec.GoalKelvin, 1.0);
            total += offer.CapacityKw * System.Math.Clamp((coreKelvin - target) / band, 0.0, 1.0);
        }
        return System.Math.Min(total, spec.MaxCoolantKw);
    }

    /// <summary>The net heat into the core, kW.</summary>
    public static double NetKw(CoreHeatSpec spec, double coreKelvin, double partKelvin, double runningModules, IReadOnlyList<RadiatorOffer>? offers) =>
        ModuleHeatKw(spec, coreKelvin, runningModules) + PassiveHeatKw(spec, coreKelvin)
        - FlowToPartKw(spec, coreKelvin, partKelvin)
        - RadiatorCoolingKw(spec, coreKelvin, partKelvin, runningModules > 0, offers);

    /// <summary>
    /// The core's temperature after <paramref name="deltaTime"/> seconds. Each step is semi-implicit (the net heat divided by one minus its slope times the
    /// step over the capacity), so a long warp step cannot overshoot, and the result stays at or above 0 K.
    /// </summary>
    public static double Step(
        CoreHeatSpec spec, double coreKelvin, double partKelvin, double runningModules, IReadOnlyList<RadiatorOffer>? offers, double deltaTime)
    {
        if (deltaTime <= 0)
            return coreKelvin;
        var capacity = System.Math.Max(CoreHeatCapacityKjPerK(spec), 1e-6);
        var steps = System.Math.Clamp((int)System.Math.Ceiling(deltaTime / MaxStepSeconds), 1, MaxSteps);
        var h = deltaTime / steps;
        var t = coreKelvin;
        for (var i = 0; i < steps; i++)
        {
            var f = NetKw(spec, t, partKelvin, runningModules, offers);
            var slope = NetKw(spec, t + 1.0, partKelvin, runningModules, offers) - f;
            var denominator = 1.0 - slope * h / capacity;
            if (denominator < 0.2)
                denominator = 1.0;
            t = System.Math.Max(t + f * h / capacity / denominator, 0.0);
        }
        return t;
    }

    /// <summary>
    /// The thermal efficiency at a core temperature: the module's curve clamped to 0..1, or 1 when the module names no curve (a fuel cell).
    /// </summary>
    public static double Efficiency(IReadOnlyList<Keyframe>? curve, double coreKelvin)
    {
        if (curve is null || curve.Count == 0)
            return 1.0;
        return System.Math.Clamp(Evaluate(curve, coreKelvin), 0.0, 1.0);
    }
}
