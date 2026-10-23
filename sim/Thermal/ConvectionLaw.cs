// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Thermal;

/// <summary>
/// The convective law of <c>Physics.cfg</c> (plan 578): a low-Mach form and a high-Mach form blended over a Mach band, a turbulent
/// multiplier on a pseudo-Reynolds number, and an area that goes from the wetted area to the cross-section across the transonic
/// band. The config states the exponents and scalars but not the conversion to watts; <see cref="DefaultUnitScale"/> is the one
/// constant fitted to a re-entry reading (<c>OBS-2026-10-23</c>), so every use of it is [P] at most.
/// </summary>
/// <remarks>
/// <para>Form: <c>h = UnitScale x ((1-w) x Base x Total x rho^de x (v/1000)^ve + w x MachFactor x rho^dm x (v/1000)^vm)</c>, W m^-2 K^-1,
/// with <c>w = clamp((M - start)/(end - start))^exponent</c>. The speed enters in km/s: in m/s the same fit gives a scale of
/// 1e-7 for the high form and 0.13 for the low one, in km/s both come to about 100 (the reading's vessel coefficient divided by the
/// form is 100.0 for Mach above 5.4 and 127 to 130 below Mach 1), which is why one scale serves both [P].</para>
/// </remarks>
public sealed record ConvectionLaw(
    double NewtonianBase = 8.14,
    double NewtonianTotal = 4.0,
    double NewtonianDensityExponent = 0.5,
    double NewtonianVelocityExponent = 1.0,
    double LerpStartMach = 2.0,
    double LerpEndMach = 5.0,
    double LerpExponent = 3.0,
    double MachFactor = 7.0,
    double MachDensityExponent = 0.5,
    double MachVelocityExponent = 3.0,
    double TurbulentStart = 100.0,
    double TurbulentEnd = 200.0,
    double TurbulentMult = 50.0,
    double FullAreaMin = ConvectionLaw.FittedFullAreaMin,
    double AreaLerpStartMach = 0.8,
    double AreaLerpEndMach = 1.5,
    double SkinInternalConductionFactor = 0.005,
    double ConductionFactor = 120.0,
    double UnitScale = ConvectionLaw.DefaultUnitScale)
{
    /// <summary>
    /// W m^-2 K^-1 per unit of the config's form with the speed in km/s. The single fitted constant of plan 578 [P], fitted to the
    /// reading's convective flux column (the pod's, 1,132 kW at its peak, 0.37 to 1.1 MW from 60 to 35 km). The reading's vessel
    /// coefficient over the high-Mach form is 100.2 (Mach 5.5 to 7.1, within 1 %), so the 8 % above that is the area: the flux over
    /// coefficient and temperature difference is 1.3 to 1.55 m^2 against the 1.21 m^2 the exposure gives for the same attitude.
    /// </summary>
    public const double DefaultUnitScale = 108.0;

    /// <summary>
    /// Stand-in for the part's drag coefficient in the facing, in the pseudo-Reynolds number (speed x density x Cd). [H]: the drag
    /// cube coefficient is not handed to the thermal step; the reading shows no turbulent boost up to speed x density of 125 at
    /// Mach 0.46, so the value is below 0.8; 0.5 is a typical blunt-part figure.
    /// </summary>
    public const double TurbulenceDragCoefficient = 0.5;

    /// <summary>
    /// Skin-to-internal conductance per unit of <c>SkinInternalConductionFactor x ConductionFactor x mult x heatConductivity x
    /// area</c>, W/K. Fitted to the same reading [P]: the pod's flux over its skin-to-internal temperature difference is 685 W/K
    /// (constant to 1 % from 330 K to 1,400 K of skin), the chute's 207 W/K (10 % under what this gives).
    /// </summary>
    public const double SkinInternalUnitScale = 2750.0;

    /// <summary>
    /// The weight of the wetted area kept above the transonic band. <c>Physics.cfg</c> says <c>fullConvectionAreaMin = 0.2</c>; with 0.2
    /// the pod's peak flux in the capsule run is 1.68 x the reading's (the area is 2.3 m^2 against the exposed 1.21), and the reading's
    /// own flux over its coefficient and temperature difference is 1.3 to 1.5 m^2 at Mach 5.5 to 7: the cross-section alone. So 0 is
    /// used and the key is not (plan 578, [P]).
    /// </summary>
    public const double FittedFullAreaMin = 0.0;

    /// <summary>The law with every key read from <c>Physics.cfg</c> (the shipped values are the defaults of the record).</summary>
    public static ConvectionLaw FromConfig(Periapsis.Data.Physics.PhysicsConfig cfg) => new(
        cfg.NewtonianConvectionFactorBase, cfg.NewtonianConvectionFactorTotal, cfg.NewtonianDensityExponent, cfg.NewtonianVelocityExponent,
        cfg.MachTempLerpStartMach, cfg.MachTempLerpEndMach, cfg.MachTempLerpExponent,
        cfg.MachConvectionFactor, cfg.MachConvectionDensityExponent, cfg.MachConvectionVelocityExponent,
        cfg.TurbulentConvectionStart, cfg.TurbulentConvectionEnd, cfg.TurbulentConvectionMult,
        FittedFullAreaMin, cfg.FullToCrossSectionLerpStart, cfg.FullToCrossSectionLerpEnd,
        cfg.SkinInternalConductionFactor, cfg.ConductionFactor);

    /// <summary>The convective coefficient of the flow, W m^-2 K^-1, before the turbulent multiplier and the area.</summary>
    public double Coefficient(double density, double speed, double mach)
    {
        if (density <= 0 || speed <= 0)
            return 0;
        var v = speed / 1000.0;
        var low = NewtonianBase * NewtonianTotal * System.Math.Pow(density, NewtonianDensityExponent) * System.Math.Pow(v, NewtonianVelocityExponent);
        var span = LerpEndMach - LerpStartMach;
        var fraction = span > 1e-9 ? System.Math.Clamp((mach - LerpStartMach) / span, 0, 1) : (mach >= LerpEndMach ? 1.0 : 0.0);
        var w = System.Math.Pow(fraction, System.Math.Max(LerpExponent, 1e-6));
        if (w <= 0)
            return UnitScale * low;
        var high = MachFactor * System.Math.Pow(density, MachDensityExponent) * System.Math.Pow(v, MachVelocityExponent);
        return UnitScale * ((1 - w) * low + w * high);
    }

    /// <summary>Multiplier on the coefficient from the pseudo-Reynolds number (speed x density x Cd): 1 below the start, the multiplier above the end.</summary>
    public double Turbulence(double speed, double density)
    {
        var re = System.Math.Max(speed, 0) * System.Math.Max(density, 0) * TurbulenceDragCoefficient;
        var span = TurbulentEnd - TurbulentStart;
        var t = span > 1e-9 ? System.Math.Clamp((re - TurbulentStart) / span, 0, 1) : (re >= TurbulentEnd ? 1.0 : 0.0);
        return 1 + t * (TurbulentMult - 1);
    }

    /// <summary>
    /// The area the convection acts on, m^2: the wetted (all-face) area below <see cref="AreaLerpStartMach"/>, the cross-section (the
    /// exposed area) at <see cref="AreaLerpEndMach"/> and above, keeping <see cref="FullAreaMin"/> of the wetted one.
    /// </summary>
    /// <remarks>A part with no exposed area (inside a closed bay or fairing) gets none; <paramref name="wetShare"/> scales the wetted part (a wake).</remarks>
    public double Area(double exposedArea, double totalArea, double mach, double wetShare = 1.0)
    {
        if (exposedArea <= 1e-12)
            return 0;
        var span = AreaLerpEndMach - AreaLerpStartMach;
        var f = span > 1e-9 ? System.Math.Clamp((mach - AreaLerpStartMach) / span, 0, 1) : (mach >= AreaLerpEndMach ? 1.0 : 0.0);
        var wFull = 1 + f * (FullAreaMin - 1);
        return wFull * System.Math.Max(totalArea, 0) * System.Math.Clamp(wetShare, 0, 1) + (1 - wFull) * System.Math.Max(exposedArea, 0);
    }

    /// <summary>Conductance between a part's skin and its interior, W/K.</summary>
    public double SkinInternalConductance(double conductivity, double conductionMult, double area) =>
        SkinInternalConductionFactor * ConductionFactor * System.Math.Max(conductionMult, 0) * System.Math.Max(conductivity, 0)
        * System.Math.Max(area, 0) * SkinInternalUnitScale;
}
