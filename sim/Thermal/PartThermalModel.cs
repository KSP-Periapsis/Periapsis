// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Thermal;

/// <summary>
/// One part's thermal inputs for a step of <see cref="PartThermalModel"/> (plan 070 §C).
/// </summary>
/// <param name="InstanceId">Part instance id, the key every per-part map uses.</param>
/// <param name="HeatCapacity">J/K: mass x specific heat x thermal mass modifier (<see cref="PartThermalModel.HeatCapacity"/>).</param>
/// <param name="LimitKelvin">Destroyed above this temperature.</param>
/// <param name="Emissivity">Radiative emissivity, 0..1.</param>
/// <param name="ExposedArea">m^2 of drag-cube face area facing the flow, after occlusion (windward cosine-weighted).</param>
/// <param name="TotalArea">m^2 of drag-cube face area in all six directions: the radiating area.</param>
/// <param name="HeatWatts">Internal heat added, W (engines: <see cref="PartThermalModel.EngineHeat"/>).</param>
/// <param name="AblatorKg">Ablator the part carries now, kg (plan 118). 0 with no ablator.</param>
/// <param name="Ablator">The part's ablation parameters, or null for a part that does not ablate.</param>
/// <param name="AblatorMaxKg">Ablator the part holds when full, kg: the loss rate scales with it, not with what remains.</param>
public readonly record struct PartThermalInput(
    string InstanceId,
    double HeatCapacity,
    double LimitKelvin,
    double Emissivity,
    double ExposedArea,
    double TotalArea,
    double HeatWatts,
    double AblatorKg = 0,
    AblatorSpec? Ablator = null,
    double AblatorMaxKg = 0);

/// <summary>
/// One shield's ablation parameters as <see cref="PartThermalModel"/> uses them (plan 118). Every use is [H]:
/// the keys are read from <c>ModuleAblator</c>, what they mean is designed.
/// </summary>
/// <param name="LossExp">Arrhenius exponent, K (negative): <c>rate = LossConst exp(LossExp / T)</c>.</param>
/// <param name="LossConst">Rate prefactor, 1/s.</param>
/// <param name="PyrolysisJPerKg">Heat carried away per kg of ablator lost, J/kg.</param>
/// <param name="ReentryConductivity">Factor on conduction to the neighbours while the shield ablates.</param>
/// <param name="ThresholdKelvin">Nothing is lost at or below this temperature.</param>
public readonly record struct AblatorSpec(
    double LossExp,
    double LossConst,
    double PyrolysisJPerKg,
    double ReentryConductivity,
    double ThresholdKelvin);

/// <summary>
/// Result of <see cref="PartThermalModel.StepAblating"/>: <see cref="PartThermalModel.Step"/>'s output plus the
/// ablator each part lost this step, kg (indexed like the parts).
/// </summary>
public readonly record struct ThermalStepResult(
    double[] Temperatures,
    IReadOnlyList<int> Overheated,
    double[] AblatorLostKg);

/// <summary>A conductive link between two parts (indices into the input list) and its conductance, W/K.</summary>
public readonly record struct ThermalLink(int A, int B, double ConductanceWattsPerKelvin);

/// <summary>
/// The flow around the vessel for one step: ambient temperature, the recovery temperature the flow
/// drives exposed surfaces toward, and the convective coefficient (W m^-2 K^-1).
/// </summary>
public readonly record struct ThermalFlow(double AmbientKelvin, double RecoveryKelvin, double ConvectiveCoefficient)
{
    /// <summary>No flow: vacuum at <paramref name="ambientKelvin"/>.</summary>
    public static ThermalFlow Vacuum(double ambientKelvin) => new(ambientKelvin, ambientKelvin, 0);
}

/// <summary>
/// Per-part heating, cooling and conduction (plan 070 §C). <b>An engineering model, not a
/// reproduction:</b> only the part limits, emissivities, modifiers and the <c>Physics.cfg</c>
/// shock-temperature scalars are read from data (<c>docs/09</c> §2.7.1); the structure and every
/// constant here marked [H] are designed and tuned against plan 070's acceptance cases. The three
/// tuned scales are settable so the harness can sweep them in the Editor; nothing else writes them.
/// </summary>
/// <remarks>
/// <para>One temperature per part (a lumped skin). Per step, operator-split into substeps of at most
/// <see cref="MaxSubstepSeconds"/>:</para>
/// <list type="number">
///   <item><description><b>Conduction</b> over each link, solved as the exact implicit exchange
///   between two lumps, so the heat one part loses the other gains (sums to zero) and no step size
///   overshoots.</description></item>
///   <item><description><b>Convection</b> toward the flow's recovery temperature, implicit:
///   <c>T' = (C T + dt h A_exp T_rec + dt Q) / (C + dt h A_exp)</c>. A part is never driven past the
///   recovery temperature by the flow, at any step size.</description></item>
///   <item><description><b>Radiation</b> to ambient, <c>eps sigma A_tot (T^4 - T_amb^4)</c>, linearised
///   implicit (Newton step with the <c>4 eps sigma A T^3</c> derivative) and never carried past
///   ambient.</description></item>
/// </list>
/// </remarks>
public static class PartThermalModel
{
    /// <summary>Stefan-Boltzmann constant, W m^-2 K^-4 (physics).</summary>
    public const double StefanBoltzmann = 5.670374419e-8;

    /// <summary>
    /// Specific heat per kilogram of part mass, J kg^-1 K^-1. [H] — near aluminium's 900; scaled per
    /// part by <c>thermalMassModifier</c>.
    /// </summary>
    public const double SpecificHeatJoulesPerKilogramKelvin = 800.0;

    /// <summary>
    /// Convective coefficient scale: <c>h = scale x rho x v</c> (W m^-2 K^-1), a Stanton-number form
    /// whose heat flux then grows with <c>rho v^3</c>-like speed dependence through the recovery
    /// temperature. [H], tuned in plan 070's Outcome.
    /// </summary>
    public static double ConvectiveScale { get; set; } = 150.0;

    /// <summary>
    /// Mach band over which the recovery temperature blends from the low-speed stagnation value to
    /// the shock temperature. [H] on the use; the 2..5 band is named in <c>Physics.cfg</c>'s comments
    /// (<c>docs/09</c> §2.7 item 2, [C as config documentation]).
    /// </summary>
    public const double MachBandLow = 2.0;

    /// <inheritdoc cref="MachBandLow"/>
    public const double MachBandHigh = 5.0;

    /// <summary>
    /// Conductance per unit of mean <c>heatConductivity</c>, W/K. [H]: with the 0.12 default this is
    /// 240 W/K, a time constant of about a minute between two one-tonne parts.
    /// </summary>
    public static double ConductionScaleWattsPerKelvin { get; set; } = 2000.0;

    /// <summary>Heat per unit of an engine's <c>heatProduction</c> at full throttle, W. [H], tuned in plan 070's Outcome.</summary>
    public static double EngineHeatScaleWatts { get; set; } = 200.0;

    /// <summary>
    /// Ambient temperature outside an atmosphere, K. [H] — a sunlit-equilibrium stand-in; no solar or
    /// body radiation is modelled, so a space floor near 3 K would only make every orbit cold-soak.
    /// </summary>
    public const double SpaceAmbientKelvin = 280.0;

    /// <summary>Longest thermal substep, s. [H] — keeps the explicit parts of the split accurate at physics warp.</summary>
    public const double MaxSubstepSeconds = 0.05;

    /// <summary>Heat capacity of a part, J/K: mass x <see cref="SpecificHeatJoulesPerKilogramKelvin"/> x modifier.</summary>
    public static double HeatCapacity(double massKg, double thermalMassModifier) =>
        System.Math.Max(massKg, 1.0) * SpecificHeatJoulesPerKilogramKelvin * System.Math.Max(thermalMassModifier, 1e-3);

    /// <summary>Conductance between two linked parts, W/K, from their <c>heatConductivity</c> values.</summary>
    public static double Conductance(double conductivityA, double conductivityB) =>
        ConductionScaleWattsPerKelvin * 0.5 * (conductivityA + conductivityB);

    /// <summary>
    /// Switch for engine heat (plan 070 §C): false zeroes it, the fallback if ascent tuning cannot keep
    /// engines below their limits. Whichever way it is set is recorded in plan 070's Outcome.
    /// </summary>
    public const bool EngineHeatEnabled = true;

    /// <summary>Engine heat, W: <c>throttle x heatProduction x</c> <see cref="EngineHeatScaleWatts"/>.</summary>
    public static double EngineHeat(double heatProduction, double throttle) =>
        EngineHeatEnabled
            ? System.Math.Clamp(throttle, 0, 1) * System.Math.Max(heatProduction, 0) * EngineHeatScaleWatts
            : 0;

    /// <summary>
    /// Recovery temperature: the stagnation temperature <c>T_amb (1 + 0.2 M^2)</c> (ideal diatomic gas)
    /// at low mach, blended linearly over [<see cref="MachBandLow"/>, <see cref="MachBandHigh"/>] toward
    /// the shock temperature <c>scalar x v^exponent</c> (<c>Physics.cfg</c>). Never below the
    /// stagnation value.
    /// </summary>
    /// <remarks>
    /// Plan 130: the band and the shape of the blend come from <c>Physics.cfg</c> when the caller passes them
    /// (<c>newtonianMachTempLerpStartMach</c> 2, <c>…EndMach</c> 5, <c>…Exponent</c> 3: the lerp fraction is raised to
    /// that power, "slow start fast finish" per the key's comment, [C as config documentation]). The defaults (2, 5,
    /// linear) are plan 070's blend. With the shipped exponent the recovery temperature at Mach 3.3 drops from ~2,230 K
    /// to ~1,330 K, which is what burned a stock rocket's radial batteries on an ordinary ascent (plan 129). Above the
    /// band end nothing changes. The low-Mach side stays the stagnation temperature [H]; the config's own low-Mach
    /// shock temperature (<c>newtonianTemperatureFactor</c> × speed) is not adopted here.
    /// </remarks>
    public static double RecoveryTemperature(double ambientKelvin, double speed, double mach,
        double machTemperatureScalar, double machTemperatureVelocityExponent,
        double lerpStartMach = MachBandLow, double lerpEndMach = MachBandHigh, double lerpExponent = 1.0)
    {
        var stagnation = ambientKelvin * (1 + 0.2 * mach * mach);
        var shock = machTemperatureScalar * System.Math.Pow(System.Math.Max(speed, 0), machTemperatureVelocityExponent);
        var span = lerpEndMach - lerpStartMach;
        var fraction = span > 1e-9 ? System.Math.Clamp((mach - lerpStartMach) / span, 0, 1) : (mach >= lerpEndMach ? 1.0 : 0.0);
        var w = System.Math.Pow(fraction, System.Math.Max(lerpExponent, 1e-6));
        return System.Math.Max(stagnation, (1 - w) * stagnation + w * shock);
    }

    /// <summary>Convective coefficient, W m^-2 K^-1: <see cref="ConvectiveScale"/> x density x speed.</summary>
    public static double ConvectiveCoefficient(double density, double speed) =>
        ConvectiveScale * System.Math.Max(density, 0) * System.Math.Max(speed, 0);

    /// <summary>
    /// Advance every part's temperature by <paramref name="deltaTime"/>. <paramref name="temperatures"/>
    /// is indexed like <paramref name="parts"/> and is not modified. Returns the new temperatures and
    /// the indices of parts above their limit at the end of the step (exactly at the limit is not over).
    /// </summary>
    public static (double[] Temperatures, IReadOnlyList<int> Overheated) Step(
        IReadOnlyList<PartThermalInput> parts,
        IReadOnlyList<double> temperatures,
        IReadOnlyList<ThermalLink>? links,
        ThermalFlow flow,
        double deltaTime)
    {
        var r = StepAblating(parts, temperatures, links, flow, deltaTime);
        return (r.Temperatures, r.Overheated);
    }

    /// <summary>
    /// <see cref="Step"/> with ablation (plan 118): parts carrying an <see cref="AblatorSpec"/> and ablator
    /// lose it inside each substep, which cools them and (while they ablate) insulates their links. Parts
    /// without one behave exactly as in <see cref="Step"/>.
    /// </summary>
    public static ThermalStepResult StepAblating(
        IReadOnlyList<PartThermalInput> parts,
        IReadOnlyList<double> temperatures,
        IReadOnlyList<ThermalLink>? links,
        ThermalFlow flow,
        double deltaTime)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(temperatures);
        if (temperatures.Count != parts.Count)
            throw new ArgumentException("One temperature per part.", nameof(temperatures));
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));

        var t = new double[parts.Count];
        var ablator = new double[parts.Count];
        var lost = new double[parts.Count];
        var over = new List<int>();
        for (var i = 0; i < t.Length; i++)
            t[i] = temperatures[i];
        StepInPlace(parts, links, flow, deltaTime, t, ablator, lost, over);
        return new ThermalStepResult(t, over, lost);
    }

    /// <summary>
    /// <see cref="StepAblating"/> on buffers the caller owns (plan 500: a flight step makes no arrays). <paramref name="t"/> holds the
    /// temperatures on entry and the new ones on return; <paramref name="ablator"/> and <paramref name="lost"/> are zero on entry
    /// (the call fills the first from the parts and the second with what each lost); <paramref name="over"/> is cleared and gets the
    /// indices above their limit. All four are as long as <paramref name="parts"/>. The arithmetic is <see cref="StepAblating"/>'s,
    /// statement for statement, so the two agree to the bit.
    /// </summary>
    public static void StepInPlace(
        IReadOnlyList<PartThermalInput> parts,
        IReadOnlyList<ThermalLink>? links,
        ThermalFlow flow,
        double deltaTime,
        double[] t,
        double[] ablator,
        double[] lost,
        List<int> over)
    {
        var anyAblator = false;
        for (var i = 0; i < t.Length; i++)
        {
            if (parts[i].Ablator is not null)
            {
                ablator[i] = System.Math.Max(parts[i].AblatorKg, 0);
                anyAblator = true;
            }
        }

        if (deltaTime > 0)
        {
            var substeps = (int)System.Math.Ceiling(deltaTime / MaxSubstepSeconds - 1e-9);
            var h = deltaTime / substeps;
            for (var s = 0; s < substeps; s++)
            {
                if (links is not null)
                    Conduct(parts, t, links, h, anyAblator ? ablator : null);
                for (var i = 0; i < t.Length; i++)
                    t[i] = ConvectAndRadiate(parts[i], t[i], flow, h);
                if (anyAblator)
                {
                    for (var i = 0; i < t.Length; i++)
                    {
                        if (parts[i].Ablator is { } spec && ablator[i] > 0)
                        {
                            var dm = Ablate(spec, parts[i].HeatCapacity, ref t[i], ablator[i], parts[i].AblatorMaxKg, h);
                            ablator[i] -= dm;
                            lost[i] += dm;
                        }
                    }
                }
            }
        }

        over.Clear();
        for (var i = 0; i < t.Length; i++)
            if (t[i] > parts[i].LimitKelvin)
                over.Add(i);
    }

    /// <summary>
    /// Fraction of its full ablator mass a shield loses per second at <paramref name="kelvin"/> (plan 118, [H]):
    /// <c>LossConst exp(LossExp / T)</c> above the threshold, 0 at or below it.
    /// </summary>
    public static double AblationRatePerSecond(AblatorSpec spec, double kelvin) =>
        kelvin > spec.ThresholdKelvin && kelvin > 0 ? spec.LossConst * System.Math.Exp(spec.LossExp / kelvin) : 0;

    /// <summary>
    /// One substep of ablation (plan 118, [H]): loses <c>min(m, rate m_max h)</c> kg, removes
    /// <c>PyrolysisJPerKg x</c> that from the part's heat, and returns the kg lost. The loss is capped so the
    /// cooling never takes the part below the threshold (it stops where it would stop ablating), which keeps
    /// the heat removed equal to <c>PyrolysisJPerKg x kg lost</c> at any step size.
    /// </summary>
    private static double Ablate(AblatorSpec spec, double heatCapacity, ref double t, double ablatorKg, double maxKg, double h)
    {
        var rate = AblationRatePerSecond(spec, t);
        if (rate <= 0 || spec.PyrolysisJPerKg <= 0)
            return 0;
        // Zeroth order in what remains: a constant mass rate at this temperature, so a hot shield runs dry.
        var dm = System.Math.Min(ablatorKg, rate * System.Math.Max(maxKg, ablatorKg) * h);
        var maxDm = (t - spec.ThresholdKelvin) * heatCapacity / spec.PyrolysisJPerKg;
        dm = System.Math.Min(dm, System.Math.Max(maxDm, 0));
        t -= spec.PyrolysisJPerKg * dm / heatCapacity;
        return dm;
    }

    /// <summary>
    /// Factor on a link's conductance from one end's ablator (plan 118, [H]): a shield insulates while it still
    /// has ablator and is hot enough to ablate. The smaller factor of a link's two ends applies.
    /// </summary>
    private static double Insulation(PartThermalInput p, double ablatorKg, double kelvin) =>
        p.Ablator is { } spec && ablatorKg > 0 && kelvin > spec.ThresholdKelvin
            ? System.Math.Clamp(spec.ReentryConductivity, 0, 1)
            : 1.0;

    /// <summary>Conduction only, one substep: exact two-lump implicit exchange per link, in place.</summary>
    private static void Conduct(IReadOnlyList<PartThermalInput> parts, double[] t, IReadOnlyList<ThermalLink> links, double h,
        double[]? ablator)
    {
        for (var li = 0; li < links.Count; li++)
        {
            var link = links[li];
            if (link.A == link.B || link.ConductanceWattsPerKelvin <= 0)
                continue;
            var ca = parts[link.A].HeatCapacity;
            var cb = parts[link.B].HeatCapacity;
            var g = link.ConductanceWattsPerKelvin * h;
            if (ablator is not null)
                g *= System.Math.Min(Insulation(parts[link.A], ablator[link.A], t[link.A]),
                    Insulation(parts[link.B], ablator[link.B], t[link.B]));
            var q = g * (t[link.A] - t[link.B]) / (1 + g * (1 / ca + 1 / cb));
            t[link.A] -= q / ca;
            t[link.B] += q / cb;
        }
    }

    private static double ConvectAndRadiate(PartThermalInput p, double t, ThermalFlow flow, double h)
    {
        var c = p.HeatCapacity;
        var hA = flow.ConvectiveCoefficient * System.Math.Max(p.ExposedArea, 0);
        t = (c * t + h * hA * flow.RecoveryKelvin + h * p.HeatWatts) / (c + h * hA);

        var ambient = flow.AmbientKelvin;
        var k = p.Emissivity * StefanBoltzmann * System.Math.Max(p.TotalArea, 0);
        if (k > 0)
        {
            var t2 = t * t;
            var a2 = ambient * ambient;
            var rate = k * (t2 * t2 - a2 * a2);
            var next = t - h * rate / (c + h * 4 * k * t2 * t);
            // Radiation alone never carries a part past ambient.
            t = t > ambient ? System.Math.Max(next, ambient) : System.Math.Min(next, ambient);
        }
        return t;
    }

    /// <summary>
    /// On-rails relaxation (plan 070 §F): exponential approach to ambient at <paramref name="ratePerSecond"/>
    /// (<c>analyticLerpRateSkin</c>, [H] on the use), never destroying anything: the result is held
    /// strictly below <paramref name="limitKelvin"/>.
    /// </summary>
    public static double RelaxOnRails(double kelvin, double ambientKelvin, double deltaTime, double ratePerSecond, double limitKelvin)
    {
        var relaxed = ambientKelvin + (kelvin - ambientKelvin) * System.Math.Exp(-System.Math.Max(ratePerSecond, 0) * System.Math.Max(deltaTime, 0));
        return System.Math.Min(relaxed, RailsCeiling(limitKelvin));
    }

    /// <summary>The highest temperature a part may hold on rails: 1 % below its limit. [H]</summary>
    public static double RailsCeiling(double limitKelvin) => limitKelvin * 0.99;
}
